using Society.Application.Ledger;
using Society.Application.Profiles;
using Society.Domain.Receipts;

namespace Society.Application.Receipts;

public sealed record ReceiptFields(DateOnly? Date, decimal? Amount, string? Description, string? Counterparty,
    string? Reference, decimal Confidence);
public sealed record ReceiptSummary(Guid Id, string FileName, ReceiptStatus Status, decimal? Confidence, Guid? DraftId);
public sealed record ReceiptDetail(ReceiptSummary Summary, ReceiptFields? Fields, string? Error);
public sealed record StageReceipt(Guid TenantId, string FileName, string ContentType, byte[] Content, string UploadedBy);
public sealed record GetReceipt(Guid TenantId, Guid ReceiptId);
public sealed record ReceiptFile(string FileName, string ContentType, byte[] Content);
public sealed record PreviewReceipt(Guid TenantId, Guid ReceiptId);
public sealed record ListReceipts(Guid TenantId);
public sealed record CreateReceiptDraft(Guid TenantId, Guid ReceiptId, CreateTransactionDraft Details);
public sealed record ReceiptWork(Guid TenantId, Guid ReceiptId, string FileName, string ContentType, byte[] Content);

public interface IReceiptStore
{
    // Store file privately and enqueue an outbox event in the same transaction.
    Task<Guid> StageAsync(StageReceipt command, CancellationToken ct);
    Task<ReceiptDetail?> GetAsync(Guid tenantId, Guid receiptId, string subject, bool isTenantAdmin, CancellationToken ct);
    Task<ReceiptFile?> GetFileAsync(Guid tenantId, Guid receiptId, string subject, bool isTenantAdmin, CancellationToken ct);
    Task<IReadOnlyList<ReceiptSummary>> ListAsync(Guid tenantId, string subject, bool isTenantAdmin, CancellationToken ct);
    // Lock/check receipt and link the draft atomically with the ledger write.
    Task<ReceiptDetail?> GetForUpdateAsync(Guid tenantId, Guid receiptId, string subject, bool isTenantAdmin, CancellationToken ct);
    Task LinkDraftAsync(Guid tenantId, Guid receiptId, Guid draftId, CancellationToken ct);
    // Called within the ledger posting transaction. No-op for unrelated drafts.
    Task MarkPostedAsync(Guid tenantId, Guid draftId, CancellationToken ct);
}

public interface IReceiptWorkerStore
{
    Task<ReceiptWork?> GetWorkAsync(Guid tenantId, Guid receiptId, CancellationToken ct);
    // Persist extraction and processed message id atomically; duplicate deliveries do nothing.
    Task CompleteAsync(Guid tenantId, Guid receiptId, Guid messageId, ReceiptFields? fields, string? error, CancellationToken ct);
}

internal static class ReceiptAccess
{
    internal static async Task<TenantPermission> RequireAsync(ITenantAccessVerifier access, Guid tenantId, string authorization, bool write, CancellationToken ct)
    {
        var permission = await access.VerifyAsync(tenantId, authorization, ct);
        if (tenantId == Guid.Empty || permission is null || (write && !permission.IsTenantAdmin && !string.Equals(permission.AccessLevel, "write", StringComparison.OrdinalIgnoreCase)))
            throw new LedgerAccessException();
        return permission;
    }
}

public sealed class StageReceiptHandler(ITenantAccessVerifier access, IReceiptStore store)
{
    public async Task<Guid> HandleAsync(StageReceipt command, string authorization, CancellationToken ct)
    {
        await ReceiptAccess.RequireAsync(access, command.TenantId, authorization, true, ct);
        if (string.IsNullOrWhiteSpace(command.FileName) || command.FileName.Length > 255 || string.IsNullOrWhiteSpace(command.UploadedBy) || command.Content is null || command.Content.Length == 0)
            throw new ReceiptRuleException("A nonempty receipt file is required.");
        return await store.StageAsync(command, ct);
    }
}

public sealed class GetReceiptHandler(ITenantAccessVerifier access, IReceiptStore store)
{
    public async Task<ReceiptDetail?> HandleAsync(GetReceipt query, string authorization, string subject, CancellationToken ct)
    {
        var permission = await ReceiptAccess.RequireAsync(access, query.TenantId, authorization, false, ct);
        if (string.IsNullOrWhiteSpace(subject)) throw new LedgerAccessException();
        return await store.GetAsync(query.TenantId, query.ReceiptId, subject, permission.IsTenantAdmin, ct);
    }
}

public sealed class ListReceiptsHandler(ITenantAccessVerifier access, IReceiptStore store)
{
    public async Task<IReadOnlyList<ReceiptSummary>> HandleAsync(ListReceipts query, string authorization, string subject, CancellationToken ct)
    {
        var permission = await ReceiptAccess.RequireAsync(access, query.TenantId, authorization, false, ct);
        if (string.IsNullOrWhiteSpace(subject)) throw new LedgerAccessException();
        return await store.ListAsync(query.TenantId, subject, permission.IsTenantAdmin, ct);
    }
}

public sealed class CreateReceiptDraftHandler(ITenantAccessVerifier access, IReceiptStore receipts,
    ITransactionStore transactions, IUnitOfWork work)
{
    public async Task<Guid?> HandleAsync(CreateReceiptDraft command, string authorization, string subject, CancellationToken ct)
    {
        var permission = await ReceiptAccess.RequireAsync(access, command.TenantId, authorization, true, ct);
        if (string.IsNullOrWhiteSpace(subject)) throw new LedgerAccessException();
        if (command.Details.TenantId != command.TenantId) throw new LedgerAccessException();
        return await work.ExecuteAsync<Guid?>(async token =>
        {
            var receipt = await receipts.GetForUpdateAsync(command.TenantId, command.ReceiptId, subject, permission.IsTenantAdmin, token);
            if (receipt is null) return null;
            var summary = receipt.Summary;
            if (summary.DraftId.HasValue) return summary.DraftId;
            if (summary.Status != ReceiptStatus.ReviewRequired) throw new ReceiptRuleException("Receipt must be reviewed before creating a draft.");
            var draft = await DraftBuilder.BuildAsync(transactions, command.Details, token);
            await transactions.AddDraftAsync(draft, token);
            await receipts.LinkDraftAsync(command.TenantId, command.ReceiptId, draft.Id, token);
            return draft.Id;
        }, _ => true, ct);
    }
}

public interface IReceiptExtractor
{
    Task<ReceiptFields> ExtractAsync(ReceiptWork work, CancellationToken ct);
}

public static class ReceiptExtractionPolicy
{
    public static ReceiptFields Validate(ReceiptFields fields)
    {
        if (fields is null || fields.Confidence is < 0 or > 1 || fields.Amount is <= 0
            || fields.Description?.Length > 1000 || fields.Counterparty?.Length > 255 || fields.Reference?.Length > 255)
            throw new ReceiptRuleException("Extracted receipt fields are invalid.");
        return fields;
    }
}





public sealed class PreviewReceiptHandler(ITenantAccessVerifier access, IReceiptStore store)
{
    public async Task<ReceiptFile?> HandleAsync(PreviewReceipt query, string authorization, string subject, CancellationToken ct)
    {
        var permission = await ReceiptAccess.RequireAsync(access, query.TenantId, authorization, false, ct);
        if (string.IsNullOrWhiteSpace(subject)) throw new LedgerAccessException();
        return await store.GetFileAsync(query.TenantId, query.ReceiptId, subject, permission.IsTenantAdmin, ct);
    }
}
