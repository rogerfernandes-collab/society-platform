using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Society.Application.Reporting;

namespace Society.Reporting.Api;

public static class ReportExports
{
    private static IEnumerable<(string Label, decimal Current, decimal? Previous)> Totals(FinancialReport report) =>
        report.Kind == FinancialReportKind.IncomeExpense
            ? new[] { ("Income", report.CurrentIncome, report.PreviousIncome),
                ("Expense", report.CurrentExpense, report.PreviousExpense),
                ("Surplus / Deficit", report.CurrentSurplus, report.PreviousSurplus) }
            : new[] { ("Assets", report.CurrentAssets, report.PreviousAssets),
                ("Liabilities", report.CurrentLiabilities, report.PreviousLiabilities),
                ("Equity", report.CurrentEquity, report.PreviousEquity) };

    private static string Amount(decimal? value) =>
        value?.ToString("0.####", CultureInfo.InvariantCulture) ?? "-";

    private static IEnumerable<string> Wrap(string line)
    {
        // Conservative width for Helvetica at 10pt. Long unbroken names are split too.
        const int width = 72;
        while (line.Length > width)
        {
            var split = line.LastIndexOf(' ', width, width);
            if (split <= 0) split = width;
            yield return line[..split];
            line = line[split..].TrimStart();
        }
        yield return line;
    }

    private static string[] Lines(FinancialReport report) =>
        new[] { $"{report.Kind} | {report.FiscalYearStart:yyyy-MM-dd} to {report.AsOf:yyyy-MM-dd}",
            $"Previous year: {report.PreviousYear}", "Account | Current | Previous | Variance" }
        .Concat(report.Rows.Select(r => $"{r.Code} {r.Name} | {r.Current.ToString("0.####", CultureInfo.InvariantCulture)} | {r.Previous?.ToString("0.####", CultureInfo.InvariantCulture) ?? "-"} | {r.Variance?.ToString("0.####", CultureInfo.InvariantCulture) ?? "-"}"))
        .Concat(Totals(report).Select(t => $"{t.Label} | {Amount(t.Current)} | {Amount(t.Previous)} | {Amount(t.Previous.HasValue ? t.Current - t.Previous : null)}"))
        .Concat(new[] { "Trustee 1: __________  Trustee 2: __________  Trustee 3: __________",
            "CA signature: __________  Membership No.: __________  UDIN: __________" }).ToArray();

    public static byte[] Pdf(FinancialReport report)
    {
        var lines = Lines(report);
        // The built-in PDF font supports ASCII only. Excel retains Unicode names.
        if (lines.Any(line => line.Any(c => c < 32 || c > 126)))
            lines = new[] { "PDF uses ASCII. Download Excel for full Unicode account names." }.Concat(lines).ToArray();
        var pages = lines.SelectMany(Wrap).Chunk(45).ToArray();
        var objects = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>", "",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>" };
        var ids = new List<int>();
        foreach (var page in pages)
        {
            int id = objects.Count + 1;
            ids.Add(id);
            string Escape(string s) => new string(s.Select(c => c >= 32 && c <= 126 ? c : '?').ToArray())
                .Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
            var stream = "BT /F1 10 Tf 40 800 Td 16 TL\n" + string.Join("\n", page.Select(l => $"({Escape(l)}) Tj T*")) + "\nET";
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents {id + 1} 0 R >>");
            objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(stream)} >>\nstream\n{stream}\nendstream");
        }
        objects[1] = $"<< /Type /Pages /Count {ids.Count} /Kids [{string.Join(" ", ids.Select(i => $"{i} 0 R"))}] >>";
        using var output = new MemoryStream();
        void Write(string s) { var bytes = Encoding.ASCII.GetBytes(s); output.Write(bytes); }
        Write("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Position);
            Write($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = output.Position;
        Write($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1)) Write($"{offset:D10} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF");
        return output.ToArray();
    }

    public static byte[] Excel(FinancialReport report)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            void Part(string name, string content)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
            Part("[Content_Types].xml", """<?xml version="1.0"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""");
            Part("_rels/.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Part("xl/workbook.xml", """<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Report" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Part("xl/_rels/workbook.xml.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""");
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XElement Cell(string value) => new(ns + "c", new XAttribute("t", "inlineStr"), new XElement(ns + "is", new XElement(ns + "t", value)));
            var rows = new List<XElement> {
                new(ns + "row", Cell($"{report.Kind} {report.FiscalYearStart:yyyy-MM-dd} to {report.AsOf:yyyy-MM-dd}")),
                new(ns + "row", Cell($"Previous year: {report.PreviousYear}")),
                new(ns + "row", Cell("Code"), Cell("Account"), Cell("Current"), Cell("Previous"), Cell("Variance"))
            };
            XElement Number(decimal? n) => n.HasValue ? new(ns + "c", new XElement(ns + "v", n.Value.ToString(CultureInfo.InvariantCulture))) : Cell("-");
            rows.AddRange(report.Rows.Select(r => new XElement(ns + "row", Cell(r.Code), Cell(r.Name), Number(r.Current), Number(r.Previous), Number(r.Variance))));
            rows.AddRange(Totals(report).Select(t => new XElement(ns + "row", Cell(""), Cell(t.Label),
                Number(t.Current), Number(t.Previous), Number(t.Previous.HasValue ? t.Current - t.Previous : null))));
            rows.AddRange(Lines(report).TakeLast(2).Select(l => new XElement(ns + "row", Cell(l))));
            Part("xl/worksheets/sheet1.xml", new XElement(ns + "worksheet", new XElement(ns + "sheetData", rows)).ToString(SaveOptions.DisableFormatting));
        }
        return output.ToArray();
    }
}
