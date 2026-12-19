namespace Society.Domain.Receipts;

public enum ReceiptStatus { Staged, Processing, ReviewRequired, DraftCreated, Posted, Failed }
public sealed class ReceiptRuleException(string message) : Exception(message);

public sealed class ReceiptDocument
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public ReceiptStatus Status { get; private set; }
    public decimal? Confidence { get; private set; }
    public Guid? DraftId { get; private set; }
    private ReceiptDocument() { }

    public static ReceiptDocument Create(Guid tenantId)
    {
        if (tenantId == Guid.Empty) throw new ReceiptRuleException("Tenant is required.");
        return new() { Id = Guid.NewGuid(), TenantId = tenantId, Status = ReceiptStatus.Staged };
    }

    public static ReceiptDocument Restore(Guid id, Guid tenantId, ReceiptStatus status, decimal? confidence, Guid? draftId)
    {
        if (id == Guid.Empty || tenantId == Guid.Empty || !Enum.IsDefined(status)
            || confidence is < 0 or > 1 || (status is ReceiptStatus.DraftCreated or ReceiptStatus.Posted && (!draftId.HasValue || draftId == Guid.Empty))
            || (status is not (ReceiptStatus.DraftCreated or ReceiptStatus.Posted) && draftId.HasValue))
            throw new ReceiptRuleException("Invalid persisted receipt.");
        return new() { Id = id, TenantId = tenantId, Status = status, Confidence = confidence, DraftId = draftId };
    }

    public void Start()
    {
        if (Status != ReceiptStatus.Staged) throw new ReceiptRuleException("Only staged receipts can start.");
        Status = ReceiptStatus.Processing;
    }

    public void Extracted(decimal confidence)
    {
        if (Status != ReceiptStatus.Processing || confidence is < 0 or > 1)
            throw new ReceiptRuleException("Extraction requires a confidence between zero and one.");
        Confidence = confidence;
        Status = ReceiptStatus.ReviewRequired;
    }

    public void Fail()
    {
        if (Status != ReceiptStatus.Processing) throw new ReceiptRuleException("Only processing receipts can fail.");
        Status = ReceiptStatus.Failed;
    }

    // Even high-confidence extraction requires explicit user review.
    public void LinkDraft(Guid draftId)
    {
        if (Status != ReceiptStatus.ReviewRequired || draftId == Guid.Empty)
            throw new ReceiptRuleException("A reviewed receipt and draft are required.");
        DraftId = draftId;
        Status = ReceiptStatus.DraftCreated;
    }

    public void MarkPosted(Guid draftId)
    {
        if (Status != ReceiptStatus.DraftCreated || draftId == Guid.Empty || DraftId != draftId)
            throw new ReceiptRuleException("Only the linked draft can mark a receipt as posted.");
        Status = ReceiptStatus.Posted;
    }
}
