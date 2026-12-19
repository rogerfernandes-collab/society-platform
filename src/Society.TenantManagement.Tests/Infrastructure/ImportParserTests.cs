using System.Text;
using Society.Application.Imports;
using Xunit;

namespace Society.TenantManagement.Tests.Infrastructure;

public sealed class ImportParserTests
{
    [Fact]
    public void Parse_CorrectedErrorExport_AcceptsTrailingDiagnosticColumn()
    {
        var csv = $"date,type,amount,description,settlementAccountId,destinationAccountId,allocations,error\r\n2026-05-01,Income,25,Donation,{Guid.NewGuid()},,,Corrected";
        var result = ImportFileParser.Parse("corrected.csv", Encoding.UTF8.GetBytes(csv));
        Assert.Null(result.FatalError);
        Assert.NotNull(Assert.Single(result.Rows).Input);
    }
    [Fact]
    public void Parse_MixedCsv_PreservesValidAndInvalidRows()
    {
        var csv = $"date,type,amount,description,settlementAccountId,destinationAccountId,allocations\n2026-05-01,Income,25,Donation,{Guid.NewGuid()},,\ninvalid,Income,25,Invalid,{Guid.NewGuid()},,";
        var result = ImportFileParser.Parse("transactions.csv", Encoding.UTF8.GetBytes(csv));
        Assert.Null(result.FatalError);
        Assert.NotNull(result.Rows[0].Input);
        Assert.NotNull(result.Rows[1].Error);
    }

    [Fact]
    public void Parse_InvalidWorkbook_ReturnsFatalError()
    {
        var result = ImportFileParser.Parse("invalid.xlsx", [1, 2, 3]);
        Assert.NotNull(result.FatalError);
        Assert.Empty(result.Rows);
    }

    [Fact]
    public void Parse_OversizedFile_ReturnsFatalError()
    {
        var result = ImportFileParser.Parse("large.csv", new byte[ImportFileParser.MaxBytes + 1]);
        Assert.NotNull(result.FatalError);
    }
}
