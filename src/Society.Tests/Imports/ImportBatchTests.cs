using Society.Domain.Imports;
using Xunit;

namespace Society.Tests.Imports;

public sealed class ImportBatchTests
{
    [Fact]
    public void Stage_DuplicateRows_RejectsBatch()
    {
        var rows = new[] { ImportRow.Stage(1), ImportRow.Stage(1) };
        Assert.Throws<ImportRuleException>(() => ImportBatch.Stage(Guid.NewGuid(), rows));
    }

    [Fact]
    public void Complete_ResolvedMixedRows_ReportsErrors()
    {
        var row = ImportRow.Stage(1);
        var batch = ImportBatch.Stage(Guid.NewGuid(), [row, ImportRow.Stage(2, "Invalid amount")]);
        batch.Validate(batch.Rows);
        Assert.Equal(ImportBatchStatus.ValidatedWithErrors, batch.Status);
        batch.Confirm();
        Assert.Throws<ImportRuleException>(() => batch.Complete());
        row.MarkImported(Guid.NewGuid());
        batch.Complete();
        Assert.Equal(ImportBatchStatus.Completed, batch.Status);
        Assert.Throws<ImportRuleException>(() => row.MarkImported(Guid.NewGuid()));
    }
}
