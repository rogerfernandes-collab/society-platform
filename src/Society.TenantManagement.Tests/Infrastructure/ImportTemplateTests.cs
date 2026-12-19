using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Society.Application.ChartOfAccounts;
using Society.Application.Imports;
using Society.Infrastructure.Imports;
using Xunit;

namespace Society.TenantManagement.Tests.Infrastructure;

public sealed class ImportTemplateTests
{
    [Fact]
    public void Create_TenantAccounts_ProducesImportCompatibleWorkbook()
    {
        var bank = Guid.NewGuid();
        var income = Guid.NewGuid();
        var hidden = Guid.NewGuid();
        AccountView Account(Guid id, string code, string type, string classification, bool active = true) =>
            new(id, code, code, type, classification, classification, true, active, false, false, 1, "D");
        var bytes = ImportTemplateWorkbook.Create([
            Account(bank, "1210", "asset", "bank"), Account(income, "4110", "income", "donations"),
            Account(hidden, "9999", "asset", "bank", false)]);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        using var stream = new MemoryStream();
        stream.Write(bytes);
        stream.Position = 0;
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, true))
        {
            XDocument Read(string path)
            {
                using var entry = zip.GetEntry(path)!.Open();
                return XDocument.Load(entry);
            }
            var sheet = Read("xl/worksheets/sheet1.xml");
            Assert.Equal(ImportFileParser.Columns, sheet.Descendants(ns + "t").Select(t => t.Value));
            var lookup = Read("xl/worksheets/sheet2.xml").ToString();
            Assert.Contains(bank.ToString(), lookup);
            Assert.Contains(income.ToString(), lookup);
            Assert.DoesNotContain(hidden.ToString(), lookup);
            Assert.NotNull(zip.GetEntry("xl/worksheets/sheet3.xml"));

            var values = new[] { "2026-05-01", "Income", "25", "Donation", bank.ToString(), "",
                $"[{{\"accountId\":\"{income}\",\"amount\":25}}]" };
            sheet.Root!.Element(ns + "sheetData")!.Add(new XElement(ns + "row", new XAttribute("r", 2),
                values.Select((v, i) => new XElement(ns + "c", new XAttribute("r", $"{(char)('A' + i)}2"),
                    new XAttribute("t", "inlineStr"), new XElement(ns + "is", new XElement(ns + "t", v))))));
            zip.GetEntry("xl/worksheets/sheet1.xml")!.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open(), new UTF8Encoding(false));
            writer.Write(sheet.ToString(SaveOptions.DisableFormatting));
        }
        var parsed = ImportFileParser.Parse("filled.xlsx", stream.ToArray());
        Assert.Null(parsed.FatalError);
        Assert.Equal(income, Assert.Single(Assert.Single(parsed.Rows).Input!.Allocations).AccountId);
    }
}
