using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Society.Application.Reporting;
using Society.Reporting.Api;
using Xunit;

namespace Society.Tests.Reporting;

public sealed class ReportExportTests
{
    [Fact]
    public void Export_Statement_ProducesPdfAndReadableWorkbook()
    {
        var report = FinancialReportCalculator.Calculate(
            new(Guid.NewGuid(), FinancialReportKind.IncomeExpense, new(2025, 4, 1), new(2026, 3, 31)),
            new(ComparisonAvailability.Available, [new(Guid.NewGuid(), "4110", "Donation", ReportAccountClass.Income, 0, 100, 0, 80)]));
        var pdf = ReportExports.Pdf(report);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf));
        Assert.Contains("%%EOF", Encoding.ASCII.GetString(pdf));
        using var zip = new ZipArchive(new MemoryStream(ReportExports.Excel(report)));
        using var sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var xml = XDocument.Load(sheet).ToString();
        Assert.Contains("Donation", xml);
        Assert.Contains("100", xml);
        Assert.Contains("80", xml);
    }
}
