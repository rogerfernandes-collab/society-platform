using Society.Domain.Imports;
using Society.Domain.Ledger;

namespace Society.Application.Imports;

// The transport adapter parses CSV/XLSX into these values. Parsing errors are retained
// alongside the source row number so valid rows can still be confirmed.
public sealed record ImportTransactionInput(DateOnly Date, TransactionKind Kind, decimal Amount,
    string? Description, Guid SettlementAccountId, Guid? DestinationAccountId,
    IReadOnlyList<ImportAllocation> Allocations);
public sealed record ImportAllocation(Guid AccountId, decimal Amount);
public sealed record StagedImportRow(int RowNumber, ImportTransactionInput? Input, string? Error, IReadOnlyList<string>? SourceCells = null);
public sealed record ImportRowResult(int RowNumber, ImportRowStatus Status, string? Error, Guid? TransactionId,
    [property: System.Text.Json.Serialization.JsonIgnore] IReadOnlyList<string>? SourceCells = null);
public sealed record ImportControlTotals(decimal Income, decimal Expense, decimal Debits, decimal Credits);
public sealed record ImportBatchResult(Guid Id, ImportBatchStatus Status, IReadOnlyList<ImportRowResult> Rows,
    string? Error = null, ImportControlTotals? DeclaredTotals = null, ImportControlTotals? ComputedTotals = null,
    bool? ControlsMatch = null);
public sealed record ImportBatchSummary(Guid Id, string FileName, ImportBatchStatus Status);
public sealed record ListImports(Guid TenantId);
public sealed record GetImport(Guid TenantId, Guid BatchId);
public sealed record ConfirmImport(Guid TenantId, Guid BatchId);

// Store must scope all operations to tenant. Stage persists batch/rows and an outbox
// notification atomically. Confirm atomically creates drafts for valid rows, using a
// unique (tenant_id, batch_id, row_number) key to make retries safe.
public interface IImportStore
{
    Task<IReadOnlyList<ImportBatchSummary>> ListAsync(Guid tenantId, CancellationToken ct);
    Task<ImportBatchResult?> GetAsync(Guid tenantId, Guid batchId, CancellationToken ct);
    Task<ImportBatchResult?> ConfirmAsync(Guid tenantId, Guid batchId, CancellationToken ct);
}

public sealed class ListImportsHandler(Profiles.ITenantAccessVerifier access, IImportStore store)
{
    public async Task<IReadOnlyList<ImportBatchSummary>> HandleAsync(ListImports query, string authorization, CancellationToken ct)
    {
        var permission = await access.VerifyAsync(query.TenantId, authorization, ct);
        if (query.TenantId == Guid.Empty || permission is null) throw new Ledger.LedgerAccessException();
        return await store.ListAsync(query.TenantId, ct);
    }
}
public sealed class GetImportHandler(Profiles.ITenantAccessVerifier access, IImportStore store)
{
    public async Task<ImportBatchResult?> HandleAsync(GetImport query, string authorization, CancellationToken ct)
    {
        var permission = await access.VerifyAsync(query.TenantId, authorization, ct);
        if (query.TenantId == Guid.Empty || permission is null) throw new Ledger.LedgerAccessException();
        return await store.GetAsync(query.TenantId, query.BatchId, ct);
    }
}

public sealed class ConfirmImportHandler(Profiles.ITenantAccessVerifier access, IImportStore store)
{
    public async Task<ImportBatchResult?> HandleAsync(ConfirmImport command, string authorization, CancellationToken ct)
    {
        await ImportAuthorization.RequireWriteAsync(access, command.TenantId, authorization, ct);
        return await store.ConfirmAsync(command.TenantId, command.BatchId, ct);
    }
}

internal static class ImportAuthorization
{
    internal static async Task RequireWriteAsync(Profiles.ITenantAccessVerifier access, Guid tenantId, string authorization, CancellationToken ct)
    {
        var permission = await access.VerifyAsync(tenantId, authorization, ct);
        if (tenantId == Guid.Empty || !string.Equals(permission?.AccessLevel, "write", StringComparison.OrdinalIgnoreCase))
            throw new Ledger.LedgerAccessException();
    }
}

public sealed record StageImportFile(Guid TenantId, string FileName, string ContentType, byte[] Content,
    ImportControlTotals? DeclaredTotals = null);
public sealed record ImportWorkItem(Guid TenantId, Guid BatchId, string FileName, string ContentType, byte[] Content);
public sealed record ImportStagingResult(IReadOnlyList<StagedImportRow> Rows, string? FatalError);

// Worker persistence must commit the parsed rows, status and processed-message inbox
// in one transaction. Repeated message IDs must have no additional effects.
public interface IImportFileStore
{
    Task<Guid> StageFileAsync(StageImportFile command, CancellationToken ct);
    Task<ImportWorkItem?> GetWorkAsync(Guid tenantId, Guid batchId, CancellationToken ct);
    Task CompleteWorkAsync(Guid tenantId, Guid batchId, Guid messageId, ImportStagingResult result, CancellationToken ct);
}

public sealed class StageImportFileHandler(Profiles.ITenantAccessVerifier access, IImportFileStore store)
{
    public async Task<Guid> HandleAsync(StageImportFile command, string authorization, CancellationToken ct)
    {
        await ImportAuthorization.RequireWriteAsync(access, command.TenantId, authorization, ct);
        if (string.IsNullOrWhiteSpace(command.FileName) || command.FileName.Length > 255
            || command.Content is null || command.Content.Length == 0)
            throw new ImportRuleException("A valid nonempty file is required.");
        return await store.StageFileAsync(command, ct);
    }
}
