namespace Society.Domain.Imports;

public enum ImportBatchStatus { Staged, Validated, ValidatedWithErrors, Confirmed, Completed, Failed }
public enum ImportRowStatus { Ready, Invalid, Imported }

public sealed class ImportRuleException(string message) : Exception(message);

public sealed class ImportRow
{
    public int RowNumber { get; private set; }
    public ImportRowStatus Status { get; private set; }
    public string? Error { get; private set; }
    public Guid? TransactionId { get; private set; }

    private ImportRow() { }

    public static ImportRow Stage(int rowNumber, string? error = null)
    {
        if (rowNumber < 1 || error?.Length > 1000) throw new ImportRuleException("Invalid import row.");
        return new() { RowNumber = rowNumber, Status = string.IsNullOrWhiteSpace(error) ? ImportRowStatus.Ready : ImportRowStatus.Invalid, Error = error };
    }

    public static ImportRow Restore(int rowNumber, ImportRowStatus status, string? error, Guid? transactionId)
    {
        if (rowNumber < 1 || !Enum.IsDefined(status) || error?.Length > 1000
            || (status == ImportRowStatus.Imported && (!transactionId.HasValue || transactionId == Guid.Empty))
            || (status != ImportRowStatus.Imported && transactionId.HasValue)
            || (status == ImportRowStatus.Invalid && string.IsNullOrWhiteSpace(error)))
            throw new ImportRuleException("Invalid persisted row.");
        return new() { RowNumber = rowNumber, Status = status, Error = error, TransactionId = transactionId };
    }

    public void MarkImported(Guid transactionId)
    {
        if (Status != ImportRowStatus.Ready || transactionId == Guid.Empty)
            throw new ImportRuleException("Only a ready row can be imported.");
        TransactionId = transactionId;
        Status = ImportRowStatus.Imported;
    }

    public void Reject(string error)
    {
        if (Status != ImportRowStatus.Ready || string.IsNullOrWhiteSpace(error) || error.Length > 1000)
            throw new ImportRuleException("Only a ready row can be rejected with an error.");
        Error = error;
        Status = ImportRowStatus.Invalid;
    }
}

public sealed class ImportBatch
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public ImportBatchStatus Status { get; private set; }
    public IReadOnlyList<ImportRow> Rows { get; private set; } = [];
    private ImportBatch() { }

    public static ImportBatch Stage(Guid tenantId, IReadOnlyList<ImportRow> rows)
    {
        if (tenantId == Guid.Empty || rows is null || rows.Count is < 1 or > 10000
            || rows.Any(r => r is null) || rows.Select(r => r.RowNumber).Distinct().Count() != rows.Count)
            throw new ImportRuleException("A tenant and distinct import rows are required.");
        return new() { Id = Guid.NewGuid(), TenantId = tenantId, Status = ImportBatchStatus.Staged,
            Rows = Array.AsReadOnly(rows.ToArray()) };
    }

    public static ImportBatch Restore(Guid id, Guid tenantId, ImportBatchStatus status, IReadOnlyList<ImportRow> rows)
    {
        if (id == Guid.Empty || tenantId == Guid.Empty || !Enum.IsDefined(status) || rows is null
            || rows.Any(r => r is null) || rows.Select(r => r.RowNumber).Distinct().Count() != rows.Count)
            throw new ImportRuleException("Invalid persisted batch.");
        return new() { Id = id, TenantId = tenantId, Status = status, Rows = Array.AsReadOnly(rows.ToArray()) };
    }

    public void Validate(IReadOnlyList<ImportRow> rows)
    {
        if (Status != ImportBatchStatus.Staged || rows is null || rows.Count == 0
            || rows.Any(r => r is null || r.Status == ImportRowStatus.Imported)
            || rows.Select(r => r.RowNumber).Distinct().Count() != rows.Count)
            throw new ImportRuleException("Only staged batches can be validated with distinct rows.");
        Rows = Array.AsReadOnly(rows.ToArray());
        Status = rows.Any(r => r.Status == ImportRowStatus.Invalid)
            ? ImportBatchStatus.ValidatedWithErrors : ImportBatchStatus.Validated;
    }

    public void Confirm()
    {
        if (Status is not (ImportBatchStatus.Validated or ImportBatchStatus.ValidatedWithErrors)
            || !Rows.Any(r => r.Status == ImportRowStatus.Ready))
            throw new ImportRuleException("A validated batch with ready rows is required.");
        Status = ImportBatchStatus.Confirmed;
    }

    public void Complete()
    {
        if (Status != ImportBatchStatus.Confirmed || Rows.Any(r => r.Status == ImportRowStatus.Ready))
            throw new ImportRuleException("All confirmed rows must be resolved before completion.");
        Status = ImportBatchStatus.Completed;
    }

    public void Fail()
    {
        if (Status != ImportBatchStatus.Staged) throw new ImportRuleException("Only staged batches can fail validation.");
        Status = ImportBatchStatus.Failed;
    }
}
