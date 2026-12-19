using System.Text.Json;
using Npgsql;
using Society.Application.Receipts;
using Society.Domain.Receipts;
using Society.Infrastructure.Persistence;

namespace Society.Infrastructure.Receipts;

public sealed class PostgresReceiptStore(PostgresUnitOfWork work) : IReceiptStore, IReceiptWorkerStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private async Task<PostgresUnitOfWork.Lease> Open(Guid tenant,CancellationToken ct)
    {
        var l=await work.OpenAsync(ct);
        try {
            await using var cmd=new NpgsqlCommand("SELECT set_config('app.tenant_id',@tenant,true)",l.Connection,l.Transaction);
            cmd.Parameters.AddWithValue("tenant",tenant.ToString()); await cmd.ExecuteNonQueryAsync(ct); return l;
        } catch { await l.DisposeAsync(); throw; }
    }
    private static NpgsqlCommand Cmd(PostgresUnitOfWork.Lease l,string sql,Guid tenant,Guid id)
    {
        var cmd=new NpgsqlCommand(sql,l.Connection,l.Transaction);
        cmd.Parameters.AddWithValue("tenant",tenant); cmd.Parameters.AddWithValue("id",id); return cmd;
    }
    public async Task<Guid> StageAsync(StageReceipt command,CancellationToken ct)
    {
        var ext=Path.GetExtension(command.FileName).ToLowerInvariant();
        bool valid=ext switch {
            ".pdf" => command.Content.AsSpan().StartsWith("%PDF-"u8),
            ".png" => command.Content.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10}),
            ".jpg" or ".jpeg" => command.Content.Length>=3 && command.Content[0]==255 && command.Content[1]==216 && command.Content[2]==255,
            _ => false
        };
        if (!valid || command.Content.Length>2*1024*1024) throw new ReceiptRuleException("Upload a PDF, PNG or JPEG up to 2 MB.");
        var id=ReceiptDocument.Create(command.TenantId).Id;
        await using var l=await Open(command.TenantId,ct);
        await using (var cmd=Cmd(l,"INSERT INTO receipt_documents(tenant_id,receipt_id,uploader,file_name,content_type,content,status) VALUES(@tenant,@id,@owner,@name,@type,@content,'Staged')",command.TenantId,id))
        {
            cmd.Parameters.AddWithValue("owner",command.UploadedBy);
            cmd.Parameters.AddWithValue("name",Path.GetFileName(command.FileName));
            cmd.Parameters.AddWithValue("type",ext==".pdf"?"application/pdf":ext==".png"?"image/png":"image/jpeg");
            cmd.Parameters.AddWithValue("content",command.Content); await cmd.ExecuteNonQueryAsync(ct);
        }
        await using (var cmd=Cmd(l,"INSERT INTO receipt_outbox(tenant_id,receipt_id,message_id) VALUES(@tenant,@id,@message)",command.TenantId,id))
        { cmd.Parameters.AddWithValue("message",Guid.NewGuid()); await cmd.ExecuteNonQueryAsync(ct); }
        await l.CommitAsync(ct); return id;
    }
    private static ReceiptDetail Detail(NpgsqlDataReader r)
    {
        var summary=new ReceiptSummary(r.GetGuid(0),r.GetString(1),Enum.Parse<ReceiptStatus>(r.GetString(2)),
            r.IsDBNull(3)?null:r.GetDecimal(3),r.IsDBNull(4)?null:r.GetGuid(4));
        return new(summary,r.IsDBNull(5)?null:JsonSerializer.Deserialize<ReceiptFields>(r.GetString(5),Json),r.IsDBNull(6)?null:r.GetString(6));
    }
    private async Task<ReceiptDetail?> Read(Guid tenant,Guid id,string subject,bool admin,bool locked,CancellationToken ct)
    {
        await using var l=await Open(tenant,ct);
        await using var cmd=Cmd(l,"SELECT receipt_id,file_name,status,(fields->>'confidence')::numeric,draft_id,fields,error FROM receipt_documents WHERE tenant_id=@tenant AND receipt_id=@id AND (@admin OR uploader=@owner)"+(locked?" FOR UPDATE":""),tenant,id);
        cmd.Parameters.AddWithValue("owner",subject); cmd.Parameters.AddWithValue("admin",admin);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)?Detail(r):null;
    }
    public Task<ReceiptDetail?> GetAsync(Guid tenant,Guid id,string subject,bool admin,CancellationToken ct)=>Read(tenant,id,subject,admin,false,ct);
    public async Task<ReceiptFile?> GetFileAsync(Guid tenant,Guid id,string subject,bool admin,CancellationToken ct)
    {
        await using var l=await Open(tenant,ct);
        await using var cmd=Cmd(l,"SELECT file_name,content_type,content FROM receipt_documents WHERE tenant_id=@tenant AND receipt_id=@id AND (@admin OR uploader=@owner)",tenant,id);
        cmd.Parameters.AddWithValue("owner",subject); cmd.Parameters.AddWithValue("admin",admin);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)?new(r.GetString(0),r.GetString(1),(byte[])r[2]):null;
    }
    public Task<ReceiptDetail?> GetForUpdateAsync(Guid tenant,Guid id,string subject,bool admin,CancellationToken ct)=>Read(tenant,id,subject,admin,true,ct);

    private static async Task<ReceiptDocument?> LoadAggregate(PostgresUnitOfWork.Lease l,Guid tenant,Guid id,CancellationToken ct)
    {
        await using var cmd=Cmd(l,"SELECT status,(fields->>'confidence')::numeric,draft_id FROM receipt_documents WHERE tenant_id=@tenant AND receipt_id=@id FOR UPDATE",tenant,id);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReceiptDocument.Restore(id,tenant,Enum.Parse<ReceiptStatus>(r.GetString(0)),
            r.IsDBNull(1)?null:r.GetDecimal(1),r.IsDBNull(2)?null:r.GetGuid(2)) : null;
    }
    public async Task<IReadOnlyList<ReceiptSummary>> ListAsync(Guid tenant,string subject,bool admin,CancellationToken ct)
    {
        await using var l=await Open(tenant,ct);
        await using var cmd=Cmd(l,"SELECT receipt_id,file_name,status,(fields->>'confidence')::numeric,draft_id,fields,error FROM receipt_documents WHERE tenant_id=@tenant AND (@admin OR uploader=@owner) ORDER BY created_at DESC LIMIT 100",tenant,Guid.Empty);
        cmd.Parameters.AddWithValue("owner",subject); cmd.Parameters.AddWithValue("admin",admin);
        var rows=new List<ReceiptSummary>();
        await using var r=await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) rows.Add(Detail(r).Summary);
        return rows;
    }
    public async Task LinkDraftAsync(Guid tenant,Guid id,Guid draft,CancellationToken ct)
    {
        await using var l=await Open(tenant,ct);
        var receipt=await LoadAggregate(l,tenant,id,ct) ?? throw new ReceiptRuleException("Receipt is unavailable.");
        receipt.LinkDraft(draft);
        await using var cmd=Cmd(l,"UPDATE receipt_documents SET status='DraftCreated',draft_id=@draft WHERE tenant_id=@tenant AND receipt_id=@id AND status='ReviewRequired'",tenant,id);
        cmd.Parameters.AddWithValue("draft",draft);
        if(await cmd.ExecuteNonQueryAsync(ct)!=1) throw new ReceiptRuleException("Receipt is not ready.");
        await l.CommitAsync(ct);
    }
    public async Task MarkPostedAsync(Guid tenant,Guid draft,CancellationToken ct)
    {
        await using var l=await Open(tenant,ct);
        Guid? id;
        await using (var find=Cmd(l,"SELECT receipt_id FROM receipt_documents WHERE tenant_id=@tenant AND draft_id=@id AND status='DraftCreated' FOR UPDATE",tenant,draft))
            id=await find.ExecuteScalarAsync(ct) as Guid?;
        if(id is null) return;
        var receipt=await LoadAggregate(l,tenant,id.Value,ct) ?? throw new ReceiptRuleException("Receipt is unavailable.");
        receipt.MarkPosted(draft);
        await using var cmd=Cmd(l,"UPDATE receipt_documents SET status='Posted' WHERE tenant_id=@tenant AND draft_id=@id AND status='DraftCreated'",tenant,draft);
        await cmd.ExecuteNonQueryAsync(ct); await l.CommitAsync(ct);
    }
    public async Task<ReceiptWork?> GetWorkAsync(Guid tenant,Guid id,CancellationToken ct)
    {
        await using var l=await Open(tenant,ct);
        await using var cmd=Cmd(l,"SELECT file_name,content_type,content FROM receipt_documents WHERE tenant_id=@tenant AND receipt_id=@id",tenant,id);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)?new(tenant,id,r.GetString(0),r.GetString(1),(byte[])r[2]):null;
    }
    public async Task<ReceiptWork?> GetBoundWorkAsync(Guid tenant,Guid id,Guid message,CancellationToken ct)
    {
        await using var l=await Open(tenant,ct);
        await using var cmd=Cmd(l,"""
            SELECT d.file_name,d.content_type,d.content FROM receipt_documents d
            JOIN receipt_outbox o ON o.tenant_id=d.tenant_id AND o.receipt_id=d.receipt_id
            WHERE d.tenant_id=@tenant AND d.receipt_id=@id AND o.message_id=@message
            """,tenant,id);
        cmd.Parameters.AddWithValue("message",message);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)?new(tenant,id,r.GetString(0),r.GetString(1),(byte[])r[2]):null;
    }
    public async Task CompleteAsync(Guid tenant,Guid id,Guid message,ReceiptFields? fields,string? error,CancellationToken ct)
    {
        if (fields is not null) ReceiptExtractionPolicy.Validate(fields);
        await using var l=await Open(tenant,ct);
        await using (var verify=Cmd(l,"SELECT 1 FROM receipt_outbox WHERE tenant_id=@tenant AND receipt_id=@id AND message_id=@message",tenant,id))
        { verify.Parameters.AddWithValue("message",message); if(await verify.ExecuteScalarAsync(ct) is null) throw new ReceiptRuleException("Unknown message."); }
        await using (var inbox=Cmd(l,"INSERT INTO receipt_inbox(tenant_id,message_id) VALUES(@tenant,@id) ON CONFLICT DO NOTHING",tenant,message))
        { if(await inbox.ExecuteNonQueryAsync(ct)==0) { await l.CommitAsync(ct); return; } }
        var receipt=await LoadAggregate(l,tenant,id,ct) ?? throw new ReceiptRuleException("Receipt is unavailable.");
        receipt.Start();
        if(fields is null) receipt.Fail(); else receipt.Extracted(fields.Confidence);
        await using (var cmd=Cmd(l,"UPDATE receipt_documents SET status=@status,fields=@fields,error=@error WHERE tenant_id=@tenant AND receipt_id=@id AND status='Staged'",tenant,id))
        {
            cmd.Parameters.AddWithValue("status",receipt.Status.ToString());
            cmd.Parameters.AddWithValue("fields",NpgsqlTypes.NpgsqlDbType.Jsonb,fields is null?DBNull.Value:JsonSerializer.Serialize(fields,Json));
            cmd.Parameters.AddWithValue("error",(object?)error??DBNull.Value);
            if(await cmd.ExecuteNonQueryAsync(ct)!=1) throw new ReceiptRuleException("Receipt is not staged.");
        }
        await l.CommitAsync(ct);
    }
}
