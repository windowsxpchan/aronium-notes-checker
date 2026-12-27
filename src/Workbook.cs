// Highlights rows in an .xlsx by editing the XML inside it. Only the fill of the
// matched rows changes; every other part of the workbook is copied byte for byte.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace SoldDeviceMarker
{
    public enum MarkResult { NotFound, Ambiguous, AlreadySold, Marked }

    public class Workbook
    {
        private static readonly Regex IdHeader = new Regex(@"\bimei|\bserial|\bs\s*/?\s*n\b", RegexOptions.IgnoreCase);
        private const int HeaderRows = 20;
        private const int MaxHighlightColumns = 64;

        private readonly Dictionary<string, XDocument> _changed = new Dictionary<string, XDocument>();
        private ZipArchive _zip;
        private List<string> _shared;
        private XDocument _styles;
        private string _stylesPath;
        private readonly HashSet<string> _soldColors;
        private readonly HashSet<int> _soldFills = new HashSet<int>();

        private class Cell { public XElement El; public int Col; public string Text; }
        private class Row { public XElement El; public List<Cell> Cells = new List<Cell>(); }

        private Workbook(IEnumerable<string> soldColors) { _soldColors = new HashSet<string>(soldColors.Select(Rgb)); }

        private static string Rgb(string color) { return "FF" + color.TrimStart('#').ToUpperInvariant(); }

        /// <summary>
        /// Highlights the row of each identifier. Throws IOException, leaving the file
        /// untouched, if the workbook is open elsewhere.
        /// </summary>
        /// <param name="ids">Each identifier to mark, with the colour to use.</param>
        /// <param name="soldColors">Rows already in one of these colours count as sold.</param>
        public static Dictionary<string, MarkResult> Mark(string path, IDictionary<Identifier, string> ids, IEnumerable<string> soldColors, Action<string> backup)
        {
            using (LockOutOtherTills(path)) return MarkLocked(path, ids, soldColors, backup);
        }

        // Held from reading to saving, so tills sharing a spreadsheet can't undo each
        // other's highlights. Windows removes the file even if Aronium crashes.
        public static FileStream LockOutOtherTills(string path)
        {
            string file = Path.Combine(Path.GetDirectoryName(path), "~" + Path.GetFileName(path) + ".lock");
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                }
                catch (Exception ex)
                {
                    // Access denied also means "being deleted by the previous holder".
                    if (attempt == 50 || !(IsInUse(ex) || ex is UnauthorizedAccessException)) throw;
                }
                System.Threading.Thread.Sleep(100);
            }
        }

        public static bool IsInUse(Exception ex)
        {
            int code = ex.HResult & 0xFFFF;
            return ex is IOException && (code == 32 || code == 33);
        }

        private static Dictionary<string, MarkResult> MarkLocked(string path, IDictionary<Identifier, string> ids, IEnumerable<string> soldColors, Action<string> backup)
        {
            byte[] original;
            // Exclusive open: fails here if Excel has the workbook open.
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                original = new byte[fs.Length];
                int read = 0, n;
                while (read < original.Length && (n = fs.Read(original, read, original.Length - read)) > 0) read += n;
            }
            DateTime stamp = File.GetLastWriteTimeUtc(path);

            var book = new Workbook(soldColors.Concat(ids.Values));
            byte[] updated;
            var results = book.Apply(original, ids, out updated);
            if (updated == null) return results;

            if (backup != null) backup(path);
            string temp = Path.Combine(Path.GetDirectoryName(path), "~" + Guid.NewGuid().ToString("N") + ".tmp");
            bool keepTemp = false;
            try
            {
                File.WriteAllBytes(temp, updated);
                if (File.GetLastWriteTimeUtc(path) != stamp)
                    throw new IOException("The spreadsheet was changed while it was being updated.");
                try
                {
                    File.Replace(temp, path, null, true);
                }
                catch (Exception ex)
                {
                    // Some servers and NAS boxes don't support swapping files.
                    if (IsInUse(ex) || !(ex is IOException || ex is UnauthorizedAccessException || ex is PlatformNotSupportedException)) throw;
                    keepTemp = true; // a complete copy, in case the connection drops now
                    if (File.Exists(path)) Overwrite(path, updated); else File.Move(temp, path);
                    keepTemp = false;
                }
            }
            finally
            {
                if (!keepTemp && File.Exists(temp)) File.Delete(temp);
            }
            return results;
        }

        private static void Overwrite(string path, byte[] content)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                fs.Write(content, 0, content.Length);
                fs.SetLength(content.Length);
                fs.Flush(true);
            }
        }

        private Dictionary<string, MarkResult> Apply(byte[] original, IDictionary<Identifier, string> ids, out byte[] updated)
        {
            var results = new Dictionary<string, MarkResult>();
            foreach (var id in ids.Keys) results[id.Value] = MarkResult.NotFound;
            updated = null;

            using (_zip = new ZipArchive(new MemoryStream(original), ZipArchiveMode.Read))
            {
                XDocument rels = Load("xl/_rels/workbook.xml.rels");
                if (rels == null) throw new InvalidDataException("Not a standard .xlsx workbook.");
                _stylesPath = Targets(rels, "/styles").FirstOrDefault();
                _styles = _stylesPath == null ? null : Load(_stylesPath);
                if (_styles == null) throw new InvalidDataException("The workbook has no style sheet.");
                LoadSharedStrings(Targets(rels, "/sharedStrings").FirstOrDefault());
                FindSoldFills();

                List<string> sheets = Targets(rels, "/worksheet").ToList();
                HashSet<string> soldSheets = SoldSheets(rels);
                foreach (string sheet in sheets.Where(s => !soldSheets.Contains(s)))
                    MarkSheet(sheet, ids, results);
                foreach (string sheet in sheets.Where(soldSheets.Contains))
                    FindSold(sheet, results);

                if (_changed.Count > 0) updated = Save();
            }
            return results;
        }

        // Sheets named e.g. "SOLD" list past sales. A device sold, bought back and sold again
        // is on one of those too, and that old row belongs to whoever sold it then.
        private HashSet<string> SoldSheets(XDocument rels)
        {
            XDocument book = Load("xl/workbook.xml");
            XElement list = book == null ? null : Child(book.Root, "sheets");
            var sold = new HashSet<string>();
            if (list == null) return sold;
            foreach (XElement sheet in list.Elements())
            {
                if (!Regex.IsMatch((string)sheet.Attribute("name") ?? "", @"\bsold\b", RegexOptions.IgnoreCase)) continue;
                string id = sheet.Attributes().Where(a => a.Name.LocalName == "id").Select(a => a.Value).FirstOrDefault();
                sold.UnionWith(Targets(rels, "/worksheet", id));
            }
            return sold.Count < list.Elements().Count() ? sold : new HashSet<string>();
        }

        private void FindSold(string path, Dictionary<string, MarkResult> results)
        {
            XDocument doc = Load(path);
            XElement data = doc == null ? null : Child(doc.Root, "sheetData");
            if (data == null) return;
            foreach (Row row in ReadRows(data))
                foreach (Cell c in row.Cells)
                    foreach (Identifier id in Identifiers.Find(c.Text))
                        if (results.ContainsKey(id.Value) && results[id.Value] == MarkResult.NotFound)
                            results[id.Value] = MarkResult.AlreadySold;
        }

        private void MarkSheet(string path, IDictionary<Identifier, string> ids, Dictionary<string, MarkResult> results)
        {
            XDocument doc = Load(path);
            if (doc == null) return;
            XElement data = Child(doc.Root, "sheetData");
            if (data == null) return;

            List<Row> rows = ReadRows(data);
            var idColumns = new HashSet<int>();
            foreach (Row row in rows.Take(HeaderRows))
                foreach (Cell c in row.Cells)
                    if (c.Text.Length <= 40 && IdHeader.IsMatch(c.Text) && !Identifiers.Find(c.Text).Any(i => i.Kind != IdKind.WeakSerial))
                        idColumns.Add(c.Col);

            var inIdColumns = new Dictionary<string, List<Row>>();
            var anywhere = new Dictionary<string, List<Row>>();
            int first = int.MaxValue, last = 0;
            foreach (Row row in rows)
                foreach (Cell c in row.Cells)
                {
                    if (c.Text.Length == 0) continue;
                    first = Math.Min(first, c.Col);
                    last = Math.Max(last, c.Col);
                    foreach (Identifier id in Identifiers.Find(c.Text))
                    {
                        Index(anywhere, id.Value, row);
                        if (idColumns.Contains(c.Col)) Index(inIdColumns, id.Value, row);
                    }
                }
            last = Math.Min(last, first + MaxHighlightColumns - 1);

            bool dirty = false;
            foreach (Identifier id in ids.Keys)
            {
                List<Row> hits;
                if (!inIdColumns.TryGetValue(id.Value, out hits))
                {
                    // An IMEI is unmistakable in any column. A serial could be a SKU or a
                    // model name, so labelled columns win where the sheet has them.
                    bool searchAll = id.Kind == IdKind.Imei || (id.Kind == IdKind.Serial && idColumns.Count == 0);
                    if (!searchAll || !anywhere.TryGetValue(id.Value, out hits)) continue;
                }

                List<Row> unsold = hits.Where(r => !IsSold(r)).ToList();
                MarkResult result;
                if (unsold.Count == 0) result = MarkResult.AlreadySold;
                else if (unsold.Count > 1) result = MarkResult.Ambiguous;
                else
                {
                    Highlight(unsold[0], first, last, doc, FillFor(ids[id]));
                    dirty = true;
                    result = MarkResult.Marked;
                }
                if (result > results[id.Value]) results[id.Value] = result;
            }

            if (dirty)
            {
                _changed[path] = doc;
                _changed[_stylesPath] = _styles;
            }
        }

        private static void Index(Dictionary<string, List<Row>> map, string id, Row row)
        {
            List<Row> list;
            if (!map.TryGetValue(id, out list)) map[id] = list = new List<Row>();
            if (!list.Contains(row)) list.Add(row);
        }

        private bool IsSold(Row row)
        {
            var filled = row.Cells.Where(c => c.Text.Length > 0).ToList();
            List<XElement> xfs = Child(_styles.Root, "cellXfs").Elements().ToList();
            return filled.Count > 0 && filled.All(c => _soldFills.Contains(Int(xfs[Int(c.El.Attribute("s"))].Attribute("fillId"))));
        }

        private void Highlight(Row row, int first, int last, XDocument doc, int fill)
        {
            XNamespace ns = row.El.Name.Namespace;
            string rowNumber = (string)row.El.Attribute("r");
            int rowStyle = Int(row.El.Attribute("s"));
            var byCol = row.Cells.ToDictionary(c => c.Col);
            XElement previous = null;
            foreach (Cell c in row.Cells) if (c.Col < first) previous = c.El;

            for (int col = first; col <= last; col++)
            {
                Cell cell;
                if (!byCol.TryGetValue(col, out cell))
                {
                    int style = rowStyle != 0 ? rowStyle : ColumnStyle(doc, col);
                    var el = new XElement(ns + "c", new XAttribute("r", ColumnName(col) + rowNumber), new XAttribute("s", style));
                    if (previous == null) row.El.AddFirst(el); else previous.AddAfterSelf(el);
                    cell = new Cell { El = el, Col = col, Text = "" };
                    row.Cells.Add(cell);
                }
                cell.El.SetAttributeValue("s", FilledStyle(Int(cell.El.Attribute("s")), fill));
                previous = cell.El;
            }
            row.Cells.Sort((a, b) => a.Col.CompareTo(b.Col));
            row.El.SetAttributeValue("spans", null); // optional hint, may no longer be right
        }

        private static int ColumnStyle(XDocument doc, int col)
        {
            XElement cols = Child(doc.Root, "cols");
            if (cols == null) return 0;
            XElement def = cols.Elements().FirstOrDefault(c => Int(c.Attribute("min")) <= col && col <= Int(c.Attribute("max")));
            return def == null ? 0 : Int(def.Attribute("style"));
        }

        // --- styles -------------------------------------------------------------

        private void FindSoldFills()
        {
            XElement fills = Child(_styles.Root, "fills");
            if (fills == null || Child(_styles.Root, "cellXfs") == null)
                throw new InvalidDataException("The workbook's style sheet is incomplete.");
            int index = 0;
            foreach (XElement fill in fills.Elements())
            {
                if (_soldColors.Contains(SolidColor(fill))) _soldFills.Add(index);
                index++;
            }
        }

        private static string SolidColor(XElement fill)
        {
            XElement p = Child(fill, "patternFill");
            XElement fg = p == null || (string)p.Attribute("patternType") != "solid" ? null : Child(p, "fgColor");
            return fg == null ? "" : ((string)fg.Attribute("rgb") ?? "").ToUpperInvariant();
        }

        private int FillFor(string color)
        {
            string rgb = Rgb(color);
            XElement fills = Child(_styles.Root, "fills");
            XNamespace ns = fills.Name.Namespace;
            List<XElement> all = fills.Elements().ToList();
            int existing = all.FindIndex(f => SolidColor(f) == rgb);
            if (existing >= 0) return existing;

            fills.Add(new XElement(ns + "fill", new XElement(ns + "patternFill", new XAttribute("patternType", "solid"),
                new XElement(ns + "fgColor", new XAttribute("rgb", rgb)), new XElement(ns + "bgColor", new XAttribute("indexed", "64")))));
            fills.SetAttributeValue("count", all.Count + 1);
            _soldFills.Add(all.Count);
            return all.Count;
        }
        // Same style as before (number format, borders, font) with only the fill changed.
        private int FilledStyle(int style, int fill)
        {
            XElement xfs = Child(_styles.Root, "cellXfs");
            List<XElement> all = xfs.Elements().ToList();
            var copy = new XElement(all[style]);
            copy.SetAttributeValue("fillId", fill);
            copy.SetAttributeValue("applyFill", "1");
            int existing = all.FindIndex(x => XNode.DeepEquals(x, copy));
            if (existing >= 0) return existing;
            xfs.Add(copy);
            xfs.SetAttributeValue("count", all.Count + 1);
            return all.Count;
        }

        // --- reading ------------------------------------------------------------

        private List<Row> ReadRows(XElement data)
        {
            var rows = new List<Row>();
            int rowNumber = 0;
            foreach (XElement r in data.Elements().Where(e => e.Name.LocalName == "row"))
            {
                rowNumber = r.Attribute("r") == null ? rowNumber + 1 : Int(r.Attribute("r"));
                r.SetAttributeValue("r", rowNumber);
                var row = new Row { El = r };
                int col = 0;
                foreach (XElement c in r.Elements().Where(e => e.Name.LocalName == "c"))
                {
                    string reference = (string)c.Attribute("r");
                    col = reference == null ? col + 1 : ColumnNumber(reference);
                    row.Cells.Add(new Cell { El = c, Col = col, Text = CellText(c) });
                }
                rows.Add(row);
            }
            return rows;
        }

        private string CellText(XElement c)
        {
            string type = (string)c.Attribute("t") ?? "n";
            if (type == "inlineStr") return RichText(Child(c, "is"));
            XElement v = Child(c, "v");
            if (v == null) return "";
            int index;
            if (type == "s")
                return int.TryParse(v.Value, out index) && index >= 0 && index < _shared.Count ? _shared[index] : "";
            double number;
            // Long numbers are stored like 3.56789012345678E+14.
            if (type == "n" && double.TryParse(v.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                && Math.Abs(number) < 1e17 && number == Math.Floor(number))
                return ((decimal)number).ToString("0", CultureInfo.InvariantCulture);
            return v.Value;
        }

        private void LoadSharedStrings(string path)
        {
            XDocument doc = path == null ? null : Load(path);
            _shared = doc == null ? new List<string>()
                : doc.Root.Elements().Where(e => e.Name.LocalName == "si").Select(RichText).ToList();
        }

        private static string RichText(XElement el)
        {
            if (el == null) return "";
            return string.Concat(el.Descendants()
                .Where(t => t.Name.LocalName == "t" && t.Parent.Name.LocalName != "rPh").Select(t => t.Value));
        }

        // --- package ------------------------------------------------------------

        private static IEnumerable<string> Targets(XDocument rels, string typeSuffix, string id = null)
        {
            return rels.Root.Elements()
                .Where(r => ((string)r.Attribute("Type") ?? "").EndsWith(typeSuffix, StringComparison.Ordinal))
                .Where(r => id == null || (string)r.Attribute("Id") == id)
                .Select(r => (string)r.Attribute("Target"))
                .Select(t => t.StartsWith("/") ? t.Substring(1) : "xl/" + t).ToList();
        }

        private XDocument Load(string path)
        {
            ZipArchiveEntry entry = _zip.GetEntry(path);
            if (entry == null) return null;
            using (Stream s = entry.Open())
            using (XmlReader r = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
                return XDocument.Load(r, LoadOptions.PreserveWhitespace);
        }

        private byte[] Save()
        {
            var output = new MemoryStream();
            using (var target = new ZipArchive(output, ZipArchiveMode.Create, true))
                foreach (ZipArchiveEntry entry in _zip.Entries)
                {
                    ZipArchiveEntry copy = target.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                    using (Stream to = copy.Open())
                    {
                        XDocument doc;
                        if (_changed.TryGetValue(entry.FullName, out doc))
                        {
                            var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false, NewLineHandling = NewLineHandling.Entitize };
                            using (XmlWriter w = XmlWriter.Create(to, settings)) doc.Save(w);
                        }
                        else
                            using (Stream from = entry.Open()) from.CopyTo(to);
                    }
                }
            return output.ToArray();
        }

        private static XElement Child(XElement parent, string name)
        {
            return parent.Elements().FirstOrDefault(e => e.Name.LocalName == name);
        }

        private static int Int(XAttribute a)
        {
            return a == null ? 0 : int.Parse(a.Value, CultureInfo.InvariantCulture);
        }

        private static int ColumnNumber(string reference)
        {
            int n = 0;
            foreach (char ch in reference)
            {
                if (ch < 'A' || ch > 'Z') break;
                n = n * 26 + (ch - 'A' + 1);
            }
            return n;
        }

        private static string ColumnName(int n)
        {
            string s = "";
            for (; n > 0; n = (n - 1) / 26) s = (char)('A' + (n - 1) % 26) + s;
            return s;
        }
    }
}
