using Society.Domain.Receipts;
using Society.Application.Receipts;
using Xunit;

namespace Society.Tests.Receipts;

public sealed class ReceiptDocumentTests
{
    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    public void Extracted_InvalidConfidence_Rejects(double confidence)
    {
        var receipt = ReceiptDocument.Create(Guid.NewGuid()); receipt.Start();
        Assert.Throws<ReceiptRuleException>(() => receipt.Extracted((decimal)confidence));
        Assert.Equal(ReceiptStatus.Processing, receipt.Status);
    }

    [Fact]
    public void Lifecycle_ReviewedAndLinkedDraft_RequiresMatchingPost()
    {
        var receipt = ReceiptDocument.Create(Guid.NewGuid()); receipt.Start(); receipt.Extracted(1);
        Assert.Equal(ReceiptStatus.ReviewRequired, receipt.Status);
        var draft = Guid.NewGuid(); receipt.LinkDraft(draft);
        Assert.Throws<ReceiptRuleException>(() => receipt.MarkPosted(Guid.NewGuid()));
        receipt.MarkPosted(draft);
        Assert.Equal(ReceiptStatus.Posted, receipt.Status);
        Assert.Throws<ReceiptRuleException>(() => receipt.LinkDraft(Guid.NewGuid()));
    }

    [Fact]
    public void Validate_NonpositiveAmount_Rejects()
    {
        Assert.Throws<ReceiptRuleException>(() => ReceiptExtractionPolicy.Validate(new(null, 0, null, null, null, 0.5m)));
    }
}
