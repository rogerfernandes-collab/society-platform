using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;

using Society.Domain.Ledger;

namespace Society.Application.Imports;

public static class ImportFileParser
{
    public const int MaxBytes = 2 * 1024 * 1024;
    private static readonly string[] Headers = ["date","type","amount","description","settlementAccountId","destinationAccountId","allocations"];
    public static IReadOnlyList<string> Columns => Array.AsReadOnly(Headers);
    public static ImportStagingResult Parse(string name, byte[] bytes)
    {
        if (bytes.Length > MaxBytes) return new([], "File exceeds 2 MB.");
        try
        {
            var rows = name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? Csv(bytes)
                : name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) ? Excel(bytes)
                : throw new FormatException();
            if (rows.Count < 2 || rows.Count > 10001 ||
                !(rows[0].SequenceEqual(Headers, StringComparer.OrdinalIgnoreCase) ||
                  (rows[0].Length == 8 && rows[0][7].Equals("error",StringComparison.OrdinalIgnoreCase)
                   && rows[0].Take(7).SequenceEqual(Headers,StringComparer.OrdinalIgnoreCase))))
                return new([], "Invalid header or row count.");
            var result = new List<StagedImportRow>();
            bool exported = rows[0].Length == 8;
            for (int i = 1; i < rows.Count; i++)
            {
                var row = rows[i].Take(7).Select(v=>exported ? UnescapeExport(v) : v).ToArray();
                if (row.Where((_,index)=>index != 6).Any(v=>v.Length > 4096) ||
                    (row.Length > 6 && row[6].Length > 131072))
                    return new([], "Source cell exceeds the supported length.");
                try
                {
                    if (row.Length != 7 || !DateOnly.TryParseExact(row[0], "yyyy-MM-dd", out var date)
                        || !Enum.TryParse<TransactionKind>(row[1], true, out var kind) || !Enum.IsDefined(kind)
                        || !decimal.TryParse(row[2], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var amount)
                        || amount <= 0 || !Guid.TryParse(row[4], out var settlement))
                        throw new FormatException();
                    Guid? destination = string.IsNullOrWhiteSpace(row[5]) ? null : Guid.Parse(row[5]);
                    var allocations = string.IsNullOrWhiteSpace(row[6]) ? [] :
                        JsonSerializer.Deserialize<ImportAllocation[]>(row[6], new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
                    if (allocations.Length > 1000 || allocations.Any(a => a is null)) throw new FormatException();
                    result.Add(new(i + 1, new(date, kind, amount, row[3], settlement, destination, allocations), null, row));
                }
                catch (Exception e) when (e is FormatException or JsonException or OverflowException)
                { result.Add(new(i + 1, null, "Invalid date, type, amount, account ID or allocations.", row)); }
            }
            return new(result, null);
        }
        catch (Exception e) when (e is FormatException or IOException or XmlException or InvalidDataException or MalformedLineException
            or IndexOutOfRangeException or ArgumentOutOfRangeException or OverflowException)
        { return new([], "Invalid or unsupported file."); }
    }
    private static string UnescapeExport(string value) =>
        value.Length > 1 && value[0] == '\'' &&
        ("'\t\r\n".Contains(value[1]) || "=+-@".Contains(value[1..].TrimStart().FirstOrDefault())) ? value[1..] : value;
    private static List<string[]> Csv(byte[] bytes)
    {
        using var parser = new TextFieldParser(new MemoryStream(bytes), Encoding.UTF8, true);
        parser.TextFieldType = FieldType.Delimited;
        parser.SetDelimiters(",");
        parser.HasFieldsEnclosedInQuotes = true;
        parser.TrimWhiteSpace = false;
        var rows = new List<string[]>();
        while (!parser.EndOfData && rows.Count <= 10001) rows.Add(parser.ReadFields() ?? []);
        return rows;
    }
    private static List<string[]> Excel(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes));
        if (zip.Entries.Count > 100 || zip.Entries.Sum(e => e.Length) > 16 * 1024 * 1024) throw new FormatException();
        XDocument Read(string path)
        {
            var entry = zip.GetEntry(path) ?? throw new FormatException();
            using var stream = entry.Open();
            using var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 16 * 1024 * 1024 });
            return XDocument.Load(xml);
        }
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var shared = zip.GetEntry("xl/sharedStrings.xml") is null ? [] :
            Read("xl/sharedStrings.xml").Descendants(ns + "si").Select(si => string.Concat(si.Descendants(ns + "t").Select(t => t.Value))).ToArray();
        var rows = new List<string[]>();
        foreach (var row in Read("xl/worksheets/sheet1.xml").Descendants(ns + "row").Take(10002))
        {
            var cells = Enumerable.Repeat("", 8).ToArray();
            foreach (var cell in row.Elements(ns + "c"))
            {
                var reference = (string?)cell.Attribute("r") ?? "";
                if (reference.Length < 2 || reference[0] < 'A' || reference[0] > 'H' || char.IsLetter(reference[1])) throw new FormatException();
                if (cell.Element(ns + "f") is not null) throw new FormatException();
                var val = cell.Element(ns + "v")?.Value ?? string.Concat(cell.Descendants(ns + "t").Select(t => t.Value));
                if ((string?)cell.Attribute("t") == "s")
                {
                    if (!int.TryParse(val, out var index) || index < 0 || index >= shared.Length) throw new FormatException();
                    val = shared[index];
                }
                cells[reference[0] - 'A'] = val;
            }
            rows.Add(cells);
        }
        if (rows.All(r=>r[7] == "")) return rows.Select(r=>r.Take(7).ToArray()).ToList();
        return rows;
    }
}
