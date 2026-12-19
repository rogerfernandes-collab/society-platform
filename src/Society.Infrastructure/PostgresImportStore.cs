using System.Text.Json;
using Npgsql;
using Society.Application.Imports;
using Society.Application.Ledger;
using Society.Domain.Imports;
using Society.Infrastructure.Persistence;

namespace Society.Infrastructure.Imports;

public sealed class PostgresImportStore(PostgresUnitOfWork work, ITransactionStore transactions) : IImportFileStore, IImportStore
{
    public async Task<IReadOnlyList<ImportBatchSummary>> ListAsync(Guid tenant, CancellationToken ct)
    {
        await using var l = await Open(tenant, ct);
        await using var cmd = Command(l, "SELECT batch_id,file_name,status FROM import_batches WHERE tenant_id=@tenant ORDER BY created_at DESC LIMIT 100", tenant, Guid.Empty);
        var result = new List<ImportBatchSummary>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) result.Add(new(r.GetGuid(0),r.GetString(1),Enum.Parse<ImportBatchStatus>(r.GetString(2))));
        return result;
    }
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private async Task<PostgresUnitOfWork.Lease> Open(Guid tenant, CancellationToken ct)
    {
        var lease = await work.OpenAsync(ct);
        try
        {
            await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id',@tenant,true)", lease.Connection, lease.Transaction);
            cmd.Parameters.AddWithValue("tenant", tenant.ToString());
            await cmd.ExecuteNonQueryAsync(ct);
            return lease;
        }
        catch { await lease.DisposeAsync(); throw; }
    }
    private static NpgsqlCommand Command(PostgresUnitOfWork.Lease l, string sql, Guid tenant, Guid batch)
    {
        var c = new NpgsqlCommand(sql, l.Connection, l.Transaction);
        c.Parameters.AddWithValue("tenant", tenant); c.Parameters.AddWithValue("batch", batch);
        return c;
    }
    private static CreateTransactionDraft CommandFor(Guid tenant, ImportTransactionInput input) =>
        new(tenant,input.Date,input.Kind,input.Amount,input.Description,input.SettlementAccountId,
            input.DestinationAccountId,input.Allocations.Select(a=>new AllocationInput(a.AccountId,a.Amount)).ToArray());

    private Task<DraftSetup?> LoadSetup(Guid tenant, IEnumerable<ImportTransactionInput> inputs, CancellationToken ct)
    {
        var ids = inputs.SelectMany(i => i.Allocations.Select(a => a.AccountId)
            .Append(i.SettlementAccountId).Concat(i.DestinationAccountId is Guid d ? new[] { d } : Array.Empty<Guid>()))
            .Distinct().ToArray();
        return transactions.GetDraftSetupAsync(tenant, ids, ct);
    }
    public async Task<Guid> StageFileAsync(StageImportFile command, CancellationToken ct)
    {
        if (command.DeclaredTotals is { } totals &&
            (totals.Income < 0 || totals.Expense < 0 || totals.Debits < 0 || totals.Credits < 0))
            throw new ImportRuleException("Control totals must be nonnegative.");
        if (command.Content.Length > ImportFileParser.MaxBytes || !(command.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
            || command.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))) throw new ImportRuleException("Upload a CSV or XLSX file up to 2 MB.");
        var id = Guid.NewGuid();
        await using var l = await Open(command.TenantId, ct);
        await using (var cmd = Command(l, "INSERT INTO import_batches(tenant_id,batch_id,file_name,content_type,content,declared_totals) VALUES(@tenant,@batch,@name,@type,@content,@totals)", command.TenantId, id))
        {
            cmd.Parameters.AddWithValue("name", Path.GetFileName(command.FileName));
            cmd.Parameters.AddWithValue("type", command.ContentType);
            cmd.Parameters.AddWithValue("content", command.Content);
            cmd.Parameters.AddWithValue("totals",NpgsqlTypes.NpgsqlDbType.Jsonb,
                command.DeclaredTotals is null ? DBNull.Value : JsonSerializer.Serialize(command.DeclaredTotals,Json));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await using (var cmd = Command(l, "INSERT INTO import_outbox(tenant_id,message_id,batch_id) VALUES(@tenant,@message,@batch)", command.TenantId, id))
        { cmd.Parameters.AddWithValue("message", Guid.NewGuid()); await cmd.ExecuteNonQueryAsync(ct); }
        await l.CommitAsync(ct);
        return id;
    }
    public async Task<ImportWorkItem?> GetWorkAsync(Guid tenant, Guid batch, CancellationToken ct)
    {
        await using var l = await Open(tenant, ct);
        await using var cmd = Command(l, "SELECT file_name,content_type,content FROM import_batches WHERE tenant_id=@tenant AND batch_id=@batch", tenant, batch);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(tenant,batch,r.GetString(0),r.GetString(1),(byte[])r[2]) : null;
    }
    public async Task CompleteWorkAsync(Guid tenant, Guid batch, Guid message, ImportStagingResult result, CancellationToken ct)
    {
        await using var l = await Open(tenant, ct);
        await using (var verify = Command(l, "SELECT 1 FROM import_outbox WHERE tenant_id=@tenant AND batch_id=@batch AND message_id=@message", tenant, batch))
        {
            verify.Parameters.AddWithValue("message", message);
            if (await verify.ExecuteScalarAsync(ct) is null) throw new ImportRuleException("Unknown import notification.");
        }
        await using (var cmd = Command(l, "INSERT INTO import_inbox(tenant_id,message_id) VALUES(@tenant,@message) ON CONFLICT DO NOTHING", tenant, batch))
        {
            cmd.Parameters.AddWithValue("message", message);
            if (await cmd.ExecuteNonQueryAsync(ct) == 0) { await l.CommitAsync(ct); return; }
        }
        await using (var cmd = Command(l, "SELECT status FROM import_batches WHERE tenant_id=@tenant AND batch_id=@batch FOR UPDATE", tenant, batch))
            if ((string?)await cmd.ExecuteScalarAsync(ct) != "Staged") throw new ImportRuleException("Batch is not staged.");
        decimal income=0, expense=0, debit=0, credit=0;
        var setup = await LoadSetup(tenant,result.Rows.Where(r=>r.Error is null && r.Input is not null)
            .Select(r=>r.Input!),ct);
        var domainRows = new List<ImportRow>();
        foreach (var row in result.Rows)
        {
            var error = row.Error;
            if (error is null && row.Input is { } input)
            {
                try
                {
                    if (setup is null) throw new Society.Domain.Ledger.LedgerRuleException("Tenant accounting setup is unavailable.");
                    DraftBuilder.BuildFromSetup(CommandFor(tenant,input),setup);
                }
                catch (Society.Domain.Ledger.LedgerRuleException ex) { error = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message; }
                if (error is null)
                {
                    if (input.Kind == Society.Domain.Ledger.TransactionKind.Income) income += input.Amount;
                    if (input.Kind == Society.Domain.Ledger.TransactionKind.Expense) expense += input.Amount;
                    debit += input.Amount; credit += input.Amount;
                }
            }
            domainRows.Add(ImportRow.Stage(row.RowNumber,error));
            await using var cmd = Command(l, "INSERT INTO import_rows(tenant_id,batch_id,row_number,input,source_cells,status,error) VALUES(@tenant,@batch,@row,@input::jsonb,@source,@status,@error)", tenant, batch);
            cmd.Parameters.AddWithValue("row",row.RowNumber);
            cmd.Parameters.AddWithValue("input",NpgsqlTypes.NpgsqlDbType.Jsonb,(object?)JsonSerializer.Serialize(row.Input,Json) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("source",NpgsqlTypes.NpgsqlDbType.Jsonb,
                row.SourceCells is null ? DBNull.Value : JsonSerializer.Serialize(row.SourceCells,Json));
            cmd.Parameters.AddWithValue("status",error is null ? "Ready" : "Invalid");
            cmd.Parameters.AddWithValue("error",(object?)error ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        var aggregate = ImportBatch.Restore(batch,tenant,ImportBatchStatus.Staged,[]);
        if (result.FatalError is not null) aggregate.Fail();
        else aggregate.Validate(domainRows);
        await using (var cmd = Command(l, "UPDATE import_batches SET status=@status,error=@error,computed_totals=@totals WHERE tenant_id=@tenant AND batch_id=@batch",tenant,batch))
        {
            cmd.Parameters.AddWithValue("totals",NpgsqlTypes.NpgsqlDbType.Jsonb,JsonSerializer.Serialize(new ImportControlTotals(income,expense,debit,credit),Json));
            cmd.Parameters.AddWithValue("error",(object?)result.FatalError ?? DBNull.Value);
            cmd.Parameters.AddWithValue("status",aggregate.Status.ToString());
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await l.CommitAsync(ct);
    }
    public async Task<ImportBatchResult?> GetAsync(Guid tenant, Guid batch, CancellationToken ct)
    {
        await using var l = await Open(tenant, ct);
        return await Read(l, tenant, batch, ct);
    }
    private static async Task<ImportBatchResult?> Read(PostgresUnitOfWork.Lease l, Guid tenant, Guid batch, CancellationToken ct)
    {
        string? status;
        string? error;
        ImportControlTotals? declared, computed;
        await using (var cmd = Command(l,"SELECT status,error,declared_totals,computed_totals FROM import_batches WHERE tenant_id=@tenant AND batch_id=@batch",tenant,batch))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct)) return null;
            status = reader.GetString(0);
            error = reader.IsDBNull(1) ? null : reader.GetString(1);
            declared = reader.IsDBNull(2) ? null : JsonSerializer.Deserialize<ImportControlTotals>(reader.GetString(2),Json);
            computed = reader.IsDBNull(3) ? null : JsonSerializer.Deserialize<ImportControlTotals>(reader.GetString(3),Json);
        }
        if (status is null) return null;
        var rows = new List<ImportRowResult>();
        await using (var cmd = Command(l,"SELECT row_number,status,error,transaction_id,source_cells FROM import_rows WHERE tenant_id=@tenant AND batch_id=@batch ORDER BY row_number",tenant,batch))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) rows.Add(new(r.GetInt32(0),Enum.Parse<ImportRowStatus>(r.GetString(1)),r.IsDBNull(2)?null:r.GetString(2),r.IsDBNull(3)?null:r.GetGuid(3),
                r.IsDBNull(4)?null:JsonSerializer.Deserialize<string[]>(r.GetString(4),Json)));
        return new(batch,Enum.Parse<ImportBatchStatus>(status),rows,error,declared,computed,
            declared is null || computed is null ? null : declared == computed);
    }
    public Task<ImportBatchResult?> ConfirmAsync(Guid tenant, Guid batch, CancellationToken ct) =>
        work.ExecuteAsync(async token =>
        {
            await using var l = await Open(tenant, token);
            string? status;
            await using (var cmd = Command(l,"SELECT status FROM import_batches WHERE tenant_id=@tenant AND batch_id=@batch FOR UPDATE",tenant,batch))
                status = (string?)await cmd.ExecuteScalarAsync(token);
            if (status is null) return null;
            if (status is "Staged" or "Failed") throw new ImportRuleException("Batch is not ready for confirmation.");
            if (status == "Completed") return await Read(l,tenant,batch,token);
            var preview = await Read(l,tenant,batch,token);
            if (preview?.ControlsMatch == false) throw new ImportRuleException("Declared control totals do not match the validated rows.");
            if (preview is not null && !preview.Rows.Any(r=>r.Status is ImportRowStatus.Ready or ImportRowStatus.Imported))
                throw new ImportRuleException("No valid rows to confirm.");
            var aggregate = ImportBatch.Restore(batch,tenant,Enum.Parse<ImportBatchStatus>(status),
                preview!.Rows.Select(r=>ImportRow.Restore(r.RowNumber,r.Status,r.Error,r.TransactionId)).ToArray());
            aggregate.Confirm();
            var domainRows = aggregate.Rows.ToDictionary(r=>r.RowNumber);
            var rows = new List<(int Number, ImportTransactionInput Input)>();
            await using (var cmd = Command(l,"SELECT row_number,input FROM import_rows WHERE tenant_id=@tenant AND batch_id=@batch AND status='Ready' ORDER BY row_number",tenant,batch))
            await using (var r = await cmd.ExecuteReaderAsync(token))
                while (await r.ReadAsync(token)) rows.Add((r.GetInt32(0),JsonSerializer.Deserialize<ImportTransactionInput>(r.GetString(1),Json)!));
            var setup = await LoadSetup(tenant,rows.Select(r=>r.Input),token);
            foreach (var (number,input) in rows)
            {
                try
                {
                    if (setup is null) throw new Society.Domain.Ledger.LedgerRuleException("Tenant accounting setup is unavailable.");
                    var draft = DraftBuilder.BuildFromSetup(CommandFor(tenant,input),setup);
                    await transactions.AddDraftAsync(draft,token);
                    domainRows[number].MarkImported(draft.Id);
                    await using var update = Command(l,"UPDATE import_rows SET status='Imported',transaction_id=@id WHERE tenant_id=@tenant AND batch_id=@batch AND row_number=@row",tenant,batch);
                    update.Parameters.AddWithValue("id",draft.Id); update.Parameters.AddWithValue("row",number);
                    await update.ExecuteNonQueryAsync(token);
                }
                catch (Exception e) when (e is Society.Domain.Ledger.LedgerRuleException)
                {
                    domainRows[number].Reject(e.Message.Length>1000?e.Message[..1000]:e.Message);
                    await using var update = Command(l,"UPDATE import_rows SET status='Invalid',error=@error WHERE tenant_id=@tenant AND batch_id=@batch AND row_number=@row",tenant,batch);
                    update.Parameters.AddWithValue("error",e.Message.Length>1000?e.Message[..1000]:e.Message); update.Parameters.AddWithValue("row",number);
                    await update.ExecuteNonQueryAsync(token);
                }
            }
            aggregate.Complete();
            await using (var update = Command(l,"UPDATE import_batches SET status=@status WHERE tenant_id=@tenant AND batch_id=@batch",tenant,batch))
            {
                update.Parameters.AddWithValue("status",aggregate.Status.ToString());
                await update.ExecuteNonQueryAsync(token);
            }
            return await Read(l,tenant,batch,token);
        }, _ => true, ct);
}
