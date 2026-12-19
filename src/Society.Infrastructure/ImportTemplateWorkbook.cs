using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Society.Application.ChartOfAccounts;
using Society.Application.Imports;

namespace Society.Infrastructure.Imports;

public static class ImportTemplateWorkbook
{
    public static byte[] Create(IReadOnlyList<AccountView> accounts)
    {
        XNamespace sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace package = "http://schemas.openxmlformats.org/package/2006/relationships";
        XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
        static string Clean(string value) => new(value.Where(c => c >= ' ' || c is '\t' or '\n' or '\r').ToArray());
        XElement Row(IEnumerable<string> values, bool header = false) => new(sheet + "row", values.Select(value =>
            new XElement(sheet + "c", new XAttribute("t", "inlineStr"),
                header ? new XAttribute("s", "2") : null,
                new XElement(sheet + "is", new XElement(sheet + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), Clean(value))))));
        XElement Worksheet(IEnumerable<XElement> rows, params double[] widths)
        {
            var numbered = rows.ToArray();
            for (int i = 0; i < numbered.Length; i++)
            {
                numbered[i].SetAttributeValue("r", i + 1);
                int column = 0;
                foreach (var cell in numbered[i].Elements(sheet + "c"))
                    cell.SetAttributeValue("r", $"{(char)('A' + column++)}{i + 1}");
            }
            return new(sheet + "worksheet",
                widths.Length == 0 ? null : new XElement(sheet + "cols", widths.Select((width, index) =>
                    new XElement(sheet + "col", new XAttribute("min", index + 1), new XAttribute("max", index + 1),
                        new XAttribute("style", 1), new XAttribute("width", width), new XAttribute("customWidth", 1)))),
                new XElement(sheet + "sheetData", numbered));
        }
        var transactionSheet = Worksheet([Row(ImportFileParser.Columns, true)], 16, 16, 16, 36, 40, 40, 60);
        var accountRows = new List<XElement> { Row(["accountId", "code", "name", "type", "classification"], true) };
        accountRows.AddRange(accounts.Where(a => a.IsActive && a.IsPostable && !a.IsDeleted)
            .OrderBy(a => a.Code, StringComparer.Ordinal)
            .Select(a => Row([a.AccountId.ToString(), a.Code, a.Name, a.AccountType, a.Classification])));
        var instructions = Worksheet(new[]
        {
            Row(["Import instructions"], true),
            Row(["Enter transactions on the Transactions sheet, starting on row 2. Keep the header names unchanged."]),
            Row(["Use YYYY-MM-DD dates, Income, Expense or Transfer, and a positive amount."]),
            Row(["Copy tenant account UUIDs from the Accounts sheet. Settlement and destination must be cash or bank accounts."]),
            Row(["For income and expense, enter allocations as JSON, for example [{\"accountId\":\"ACCOUNT-UUID\",\"amount\":100}]."]),
            Row(["For transfers, enter a destination account UUID and leave allocations empty."]),
            Row(["Save as .xlsx or CSV from the Transactions sheet. Maximum 2 MB and 10,000 rows."]),
            Row(["Only the first worksheet is imported. Validate and confirm the batch before posting drafts."])
        }, 115);
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            void Part(string path, XElement xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                writer.Write(xml.ToString(SaveOptions.DisableFormatting));
            }
            Part("[Content_Types].xml", new XElement(types + "Types",
                new XElement(types + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                new XElement(types + "Override", new XAttribute("PartName", "/xl/workbook.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                new XElement(types + "Override", new XAttribute("PartName", "/xl/styles.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml")),
                Enumerable.Range(1, 3).Select(i => new XElement(types + "Override", new XAttribute("PartName", $"/xl/worksheets/sheet{i}.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")))));
            Part("_rels/.rels", new XElement(package + "Relationships", new XElement(package + "Relationship",
                new XAttribute("Id", "rId1"), new XAttribute("Type", rel.NamespaceName + "/officeDocument"), new XAttribute("Target", "xl/workbook.xml"))));
            Part("xl/workbook.xml", new XElement(sheet + "workbook", new XAttribute(XNamespace.Xmlns + "r", rel),
                new XElement(sheet + "sheets", new[] { "Transactions", "Accounts", "Instructions" }.Select((name, index) =>
                    new XElement(sheet + "sheet", new XAttribute("name", name), new XAttribute("sheetId", index + 1), new XAttribute(rel + "id", $"rId{index + 1}"))))));
            Part("xl/_rels/workbook.xml.rels", new XElement(package + "Relationships",
                Enumerable.Range(1, 3).Select(i => new XElement(package + "Relationship", new XAttribute("Id", $"rId{i}"),
                    new XAttribute("Type", rel.NamespaceName + "/worksheet"), new XAttribute("Target", $"worksheets/sheet{i}.xml"))),
                new XElement(package + "Relationship", new XAttribute("Id", "rId4"), new XAttribute("Type", rel.NamespaceName + "/styles"), new XAttribute("Target", "styles.xml"))));
            Part("xl/styles.xml", new XElement(sheet + "styleSheet",
                new XElement(sheet + "fonts", new XAttribute("count", 2), new XElement(sheet + "font"), new XElement(sheet + "font", new XElement(sheet + "b"))),
                new XElement(sheet + "fills", new XAttribute("count", 2), new XElement(sheet + "fill", new XElement(sheet + "patternFill", new XAttribute("patternType", "none"))),
                    new XElement(sheet + "fill", new XElement(sheet + "patternFill", new XAttribute("patternType", "gray125")))),
                new XElement(sheet + "borders", new XAttribute("count", 1), new XElement(sheet + "border")),
                new XElement(sheet + "cellStyleXfs", new XAttribute("count", 1), new XElement(sheet + "xf", new XAttribute("numFmtId", 0), new XAttribute("fontId", 0), new XAttribute("fillId", 0), new XAttribute("borderId", 0))),
                new XElement(sheet + "cellXfs", new XAttribute("count", 3),
                    new XElement(sheet + "xf", new XAttribute("numFmtId", 0), new XAttribute("xfId", 0)),
                    new XElement(sheet + "xf", new XAttribute("numFmtId", 49), new XAttribute("applyNumberFormat", 1), new XAttribute("xfId", 0)),
                    new XElement(sheet + "xf", new XAttribute("numFmtId", 49), new XAttribute("fontId", 1), new XAttribute("applyFont", 1), new XAttribute("xfId", 0))),
                new XElement(sheet + "cellStyles", new XAttribute("count", 1), new XElement(sheet + "cellStyle", new XAttribute("name", "Normal"), new XAttribute("xfId", 0), new XAttribute("builtinId", 0)))));
            Part("xl/worksheets/sheet1.xml", transactionSheet);
            Part("xl/worksheets/sheet2.xml", Worksheet(accountRows, 40, 15, 36, 18, 30));
            Part("xl/worksheets/sheet3.xml", instructions);
        }
        return output.ToArray();
    }
}
