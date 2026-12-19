using System.Net.Http.Json;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Society.Application.Imports;

using Microsoft.AspNetCore.SignalR;

namespace Society.Import.Api;

public sealed class ImportConsumer(IConfiguration config, IHttpClientFactory clients,
    IHubContext<ImportHub> hub, ILogger<ImportConsumer> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var uri=config["RabbitMQ:Uri"];
        if (string.IsNullOrWhiteSpace(uri)) return;
        var queue=config["RabbitMQ:ImportQueue"] ?? "society.import";
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var connection=await new ConnectionFactory { Uri=new Uri(uri) }.CreateConnectionAsync(ct);
                await using var channel=await connection.CreateChannelAsync(cancellationToken:ct);
                await channel.QueueDeclareAsync(queue+".dlq",true,false,false,cancellationToken:ct);
                await channel.QueueDeclareAsync(queue,true,false,false,
                    new Dictionary<string,object?> { ["x-dead-letter-exchange"]="", ["x-dead-letter-routing-key"]=queue+".dlq" },cancellationToken:ct);
                await channel.BasicQosAsync(0,1,false,ct);
                var stopped=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                channel.ChannelShutdownAsync+=(_,_)=>{stopped.TrySetResult();return Task.CompletedTask;};
                var consumer=new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync+=async (_,delivery)=>
                {
                    try
                    {
                        WorkMessage? message;
                        try { message=JsonSerializer.Deserialize<WorkMessage>(delivery.Body.Span,new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
                        catch (JsonException) { message=null; }
                        if (message is null || message.TenantId==Guid.Empty || message.BatchId==Guid.Empty || message.MessageId==Guid.Empty)
                        { await channel.BasicRejectAsync(delivery.DeliveryTag,false,ct); return; }
                        bool fatal=false;
                        for (int attempt=0;;attempt++)
                        {
                            try { fatal=await Process(message,ct); break; }
                            catch (Exception) when (!ct.IsCancellationRequested && attempt<3)
                            { await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2,attempt)),ct); }
                            catch (Exception) when (!ct.IsCancellationRequested)
                            { await channel.BasicRejectAsync(delivery.DeliveryTag,false,ct); return; }
                        }
                        // Reject after durable failure so RabbitMQ routes poison to the DLQ.
                        if (fatal) await channel.BasicRejectAsync(delivery.DeliveryTag,false,ct);
                        else await channel.BasicAckAsync(delivery.DeliveryTag,false,ct);
                        try { await hub.Clients.Group($"{message.TenantId}:{message.BatchId}").SendAsync("BatchChanged",message.BatchId,ct); }
                        catch (Exception) { log.LogWarning("Import progress notification failed."); }
                    }
                    catch (Exception) { stopped.TrySetResult(); }
                };
                await channel.BasicConsumeAsync(queue,false,consumer,ct);
                await stopped.Task.WaitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception) { log.LogWarning("Import consumer disconnected."); }
            if (!ct.IsCancellationRequested) await Task.Delay(TimeSpan.FromSeconds(5),ct);
        }
    }

    private async Task<bool> Process(WorkMessage message,CancellationToken ct)
    {
        var tokenUrl=config["ImportWorker:TokenUrl"] ?? throw new InvalidOperationException();
        var clientId=config["ImportWorker:ClientId"] ?? throw new InvalidOperationException();
        var secret=config["ImportWorker:ClientSecret"] ?? throw new InvalidOperationException();
        using var identity=clients.CreateClient("identity");
        using var tokenResponse=await identity.PostAsync(tokenUrl,new FormUrlEncodedContent(new Dictionary<string,string> {
            ["grant_type"]="client_credentials",["client_id"]=clientId,["client_secret"]=secret }),ct);
        tokenResponse.EnsureSuccessStatusCode();
        var token=await tokenResponse.Content.ReadFromJsonAsync<Token>(ct) ?? throw new InvalidOperationException();
        using var accounting=clients.CreateClient("accounting");
        accounting.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token.AccessToken);
        var path=$"internal/import/{message.TenantId}/{message.BatchId}/{message.MessageId}";
        var work=await accounting.GetFromJsonAsync<ImportWorkItem>(path,ct) ?? throw new InvalidOperationException();
        var result=ImportFileParser.Parse(work.FileName,work.Content);
        using var response=await accounting.PostAsJsonAsync(path+"/complete",result,ct);
        response.EnsureSuccessStatusCode();
        return result.FatalError is not null;
    }
    private sealed record WorkMessage(Guid TenantId,Guid BatchId,Guid MessageId);
    private sealed record Token([property:System.Text.Json.Serialization.JsonPropertyName("access_token")] string AccessToken);
}
