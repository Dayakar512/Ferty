using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
namespace FertErp.Application;

/// <summary>A small .xlsx writer and reader (first row is the header) so no third-party package is needed.</summary>
public static class Xlsx
{
    private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const long MaxPartBytes = 20_000_000;

    public static byte[] Write(IReadOnlyList<(string Name, IReadOnlyList<string> Columns, IReadOnlyList<object?[]> Rows)> sheets)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Add(string path, string xml)
            {
                using var w = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                w.Write(xml);
            }
            var overrides = new StringBuilder();
            var rels = new StringBuilder();
            var list = new StringBuilder();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < sheets.Count; i++)
            {
                var n = i + 1;
                var name = new string(sheets[i].Name.Where(c => !"[]:*?/\\".Contains(c)).Take(28).ToArray());
                if (name.Length == 0 || !used.Add(name)) { name = $"Sheet{n}"; used.Add(name); }
                overrides.Append($"<Override PartName=\"/xl/worksheets/sheet{n}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
                rels.Append($"<Relationship Id=\"rId{n}\" Type=\"{R.NamespaceName}/worksheet\" Target=\"worksheets/sheet{n}.xml\"/>");
                list.Append($"<sheet name=\"{System.Security.SecurityElement.Escape(name)}\" sheetId=\"{n}\" r:id=\"rId{n}\"/>");
                var data = new XElement(S + "sheetData", Row(sheets[i].Columns.Cast<object?>()));
                foreach (var row in sheets[i].Rows) data.Add(Row(row));
                Add($"xl/worksheets/sheet{n}.xml", new XElement(S + "worksheet", data).ToString(SaveOptions.DisableFormatting));
            }
            Add("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" + overrides + "</Types>");
            Add("_rels/.rels", $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{R.NamespaceName}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add("xl/workbook.xml", $"<workbook xmlns=\"{S.NamespaceName}\" xmlns:r=\"{R.NamespaceName}\"><sheets>{list}</sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + rels + "</Relationships>");
        }
        return ms.ToArray();
    }

    // Text is written as an inline string, so a value starting with "=" can never run as a formula.
    private static XElement Row(IEnumerable<object?> values) => new(S + "row", values.Select(v => v switch
    {
        decimal or int or long or double =>
            new XElement(S + "c", new XElement(S + "v", Convert.ToString(v, CultureInfo.InvariantCulture))),
        _ => new XElement(S + "c", new XAttribute("t", "inlineStr"), new XElement(S + "is",
            new XElement(S + "t", Clean(v switch { DateOnly d => d.ToString("yyyy-MM-dd"), null => "", _ => v.ToString()! }))))
    }));
    private static string Clean(string s) => new(s.Where(c => c is '\t' or '\n' or '\r' || c >= ' ').ToArray());

    /// <summary>Reads each sheet as rows keyed by header text. Dates stored as numbers are returned as the raw number.</summary>
    public static Dictionary<string, List<Dictionary<string, string>>> Read(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, true);
        XDocument? Part(string path)
        {
            var e = zip.GetEntry(path);
            if (e is null) return null;
            Guard.That(e.Length <= MaxPartBytes, "The workbook is too large.");
            using var s = e.Open();
            return XDocument.Load(s);
        }
        var shared = Part("xl/sharedStrings.xml")?.Root!.Elements(S + "si")
            .Select(si => string.Concat(si.Descendants(S + "t").Select(t => t.Value))).ToList() ?? new();
        var wb = Part("xl/workbook.xml") ?? throw new RuleException("This is not an .xlsx workbook.");
        var targets = Part("xl/_rels/workbook.xml.rels")!.Root!.Elements()
            .ToDictionary(e => (string)e.Attribute("Id")!, e => (string)e.Attribute("Target")!);
        var result = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in wb.Descendants(S + "sheet"))
        {
            var target = targets[(string)sheet.Attribute(R + "id")!].TrimStart('/');
            var doc = Part(target.StartsWith("xl/") ? target : "xl/" + target)!;
            var rows = doc.Descendants(S + "row").Select(r => Cells(r, shared)).ToList();
            var table = new List<Dictionary<string, string>>();
            if (rows.Count > 0)
                foreach (var cells in rows.Skip(1).Where(c => c.Values.Any(v => v.Length > 0)))
                    table.Add(rows[0].Where(h => h.Value.Length > 0).GroupBy(h => h.Value.Trim(), StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => cells.GetValueOrDefault(g.First().Key, "").Trim(), StringComparer.OrdinalIgnoreCase));
            result[(string)sheet.Attribute("name")!] = table;
        }
        return result;
    }

    private static Dictionary<int, string> Cells(XElement row, List<string> shared)
    {
        var cells = new Dictionary<int, string>();
        var next = 0;
        foreach (var c in row.Elements(S + "c"))
        {
            var reference = (string?)c.Attribute("r");
            var index = reference is null ? next : reference.TakeWhile(char.IsLetter).Aggregate(0, (a, ch) => a * 26 + (ch - 'A' + 1)) - 1;
            next = index + 1;
            var type = (string?)c.Attribute("t");
            var v = c.Element(S + "v")?.Value ?? "";
            cells[index] = type switch
            {
                "s" => shared[int.Parse(v)],
                "inlineStr" => string.Concat(c.Descendants(S + "t").Select(t => t.Value)),
                _ => v
            };
        }
        return cells;
    }
}
