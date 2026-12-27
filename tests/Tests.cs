using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;
using SoldDeviceMarker;

static class Tests
{
    const string AroniumDir = @"C:\Program Files\Aronium";
    const string A = "356789012345679", B = "490154203237518", C = "352099001761481", D = "353456789012348", Missing = "111111111111119";
    static int _failed;
    static string _dir;

    [STAThread]
    static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e)
        {
            string f = Path.Combine(AroniumDir, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(f) ? Assembly.LoadFrom(f) : null;
        };
        _dir = Path.Combine(args.Length > 0 ? args[0] : Path.GetTempPath(), "SoldDeviceTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        try { Extraction(); Marking(); Sharing(); EndToEnd(); Colors(); Window(); SettingsFile(); Database(); Setup(); Updates(); }
        finally { SqliteCleanup(); Directory.Delete(_dir, true); }
        Console.WriteLine(_failed == 0 ? "All tests passed." : _failed + " FAILED");
        return _failed == 0 ? 0 : 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void SqliteCleanup() { SQLiteConnection.ClearAllPools(); }

    static void Check(string name, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + name); if (!ok) _failed++; }
    static string Ids(string text) { return string.Join(",", Identifiers.Find(text).Where(i => i.Kind != IdKind.WeakSerial).Select(i => i.Value)); }

    static void Extraction()
    {
        Check("plain IMEI", Ids("IMEI:" + A + " 12m warranty") == A);
        Check("spaced IMEI", Ids("49 015420 323751 8") == B);
        Check("IMEI after phone number", Ids("07700900123 " + B).Split(',').Contains(B));
        Check("16 digits is not an IMEI", Ids("1" + A) == "");
        Check("serial, lower case", Ids("s/n f2lxk1abcd12") == "F2LXK1ABCD12");
        Check("10-character serial", Ids("Serial J4K7M2N9QX.") == "J4K7M2N9QX");
        Check("scanned serial with S prefix", Ids("SJ4K7M2N9QX").Split(',').Contains("J4K7M2N9QX"));
        Check("Samsung serials", Ids("Tab A9 wifi s/n r8yx00abcde") == "R8YX00ABCDE" && Ids("SN:R83X200AB9T.") == "R83X200AB9T" && Ids("R52G9188ABC\nRFAX2070ABC") == "R52G9188ABC,RFAX2070ABC");
        Check("Samsung model names ignored", Ids("Samsung Galaxy Tab A9 SM-X110 64GB graphite SM-X110NZAAEUB") == "");
        Check("phone number and model ignored", Ids("Call 07700900123 iPhone13Pro 128GB black") == "");
        Check("price decimals are not an IMEI", Ids("989.999999999998 339.99999999999998") == "" && Ids("IMEI." + A) == A);
        Check("two devices", Ids(A + "\n" + B) == A + "," + B);
    }

    // Row 1 headers, then: A as text, B as a number, C on two rows, a serial and D.
    static string MakeBook(string name)
    {
        string path = Path.Combine(_dir, name);
        const string m = "xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"";
        const string rt = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var shared = new[] { "Model", "IMEI", "Serial No", "Price", "iPhone 13", A, "F2LXK1ABCD12", "49-ish", C, "SKU1234ABCD", "J4K7M2N9QX" };
        var parts = new Dictionary<string, string>
        {
            { "[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/></Types>" },
            { "_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"" + rt + "/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>" },
            { "xl/workbook.xml", "<workbook " + m + " xmlns:r=\"" + rt + "\"><sheets><sheet name=\"Stock\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>" },
            { "xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"" + rt + "/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"" + rt + "/styles\" Target=\"styles.xml\"/><Relationship Id=\"rId3\" Type=\"" + rt + "/sharedStrings\" Target=\"/xl/sharedStrings.xml\"/></Relationships>" },
            { "xl/styles.xml", "<styleSheet " + m + "><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"0.00\"/></numFmts><fonts count=\"1\"><font><sz val=\"11\"/></font></fonts><fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills><borders count=\"1\"><border/></borders><cellXfs count=\"2\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/><xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" applyNumberFormat=\"1\"/></cellXfs></styleSheet>" },
            { "xl/sharedStrings.xml", "<sst " + m + ">" + string.Concat(shared.Select(s => "<si><t>" + s + "</t></si>")) + "</sst>" },
            { "xl/worksheets/sheet1.xml", "<worksheet " + m + "><sheetData>" +
                "<row r=\"1\" spans=\"1:4\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c><c r=\"C1\" t=\"s\"><v>2</v></c><c r=\"D1\" t=\"s\"><v>3</v></c></row>" +
                "<row r=\"2\" spans=\"1:4\"><c r=\"A2\" t=\"s\"><v>4</v></c><c r=\"B2\" t=\"s\"><v>5</v></c><c r=\"D2\" s=\"1\"><v>299.5</v></c></row>" +
                "<row r=\"3\"><c r=\"A3\" t=\"s\"><v>9</v></c><c r=\"B3\"><v>4.90154203237518E+14</v></c></row>" +
                "<row r=\"4\"><c r=\"B4\" t=\"s\"><v>8</v></c></row><row r=\"5\"><c r=\"B5\" t=\"s\"><v>8</v></c></row>" +
                "<row r=\"6\"><c r=\"C6\" t=\"s\"><v>6</v></c></row>" +
                "<row r=\"7\"><c r=\"B7\" t=\"inlineStr\"><is><r><t>35 345678 </t></r><r><t>901234 8</t></r></is></c></row>" +
                "</sheetData><mergeCells count=\"1\"><mergeCell ref=\"F1:G1\"/></mergeCells></worksheet>" },
            { "xl/custom.bin", "left alone" }
        };
        using (var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create))
            foreach (var p in parts)
                using (var w = new StreamWriter(zip.CreateEntry(p.Key).Open(), new UTF8Encoding(false))) w.Write(p.Value);
        return path;
    }

    static string Part(string path, string name)
    {
        using (var zip = ZipFile.OpenRead(path))
        using (var r = new StreamReader(zip.GetEntry(name).Open())) return r.ReadToEnd();
    }

    // Highlighted rows as "2:ABCD" (row, then the filled columns).
    static string Sold(string path, string color)
    {
        var styles = XDocument.Parse(Part(path, "xl/styles.xml")).Root;
        Func<string, List<XElement>> list = n => styles.Elements().First(e => e.Name.LocalName == n).Elements().ToList();
        var fills = list("fills"); var xfs = list("cellXfs");
        var rows = new List<string>();
        foreach (var row in XDocument.Parse(Part(path, "xl/worksheets/sheet1.xml")).Descendants().Where(e => e.Name.LocalName == "row"))
        {
            string cols = string.Concat(row.Elements()
                .Where(c => fills[(int)xfs[(int?)c.Attribute("s") ?? 0].Attribute("fillId")].ToString().Contains("FF" + color))
                .Select(c => ((string)c.Attribute("r")).Substring(0, 1)));
            if (cols != "") rows.Add((string)row.Attribute("r") + ":" + cols);
        }
        return string.Join(" ", rows);
    }

    static MarkResult Mark(string path, string text)
    {
        return Workbook.Mark(path, Identifiers.Find(text).ToDictionary(i => i, i => "FF9999"), new string[0], null).Values.Max();
    }

    static void Marking()
    {
        string p = MakeBook("mark.xlsx");
        Check("text IMEI marked", Mark(p, A) == MarkResult.Marked && Sold(p, "FF9999") == "2:ABCD");
        Check("already sold is a no-op", Mark(p, A) == MarkResult.AlreadySold && Sold(p, "FF9999") == "2:ABCD");
        Check("numeric IMEI marked", Mark(p, B) == MarkResult.Marked && Sold(p, "FF9999") == "2:ABCD 3:ABCD");
        Check("duplicate rows left alone", Mark(p, C) == MarkResult.Ambiguous && Sold(p, "FF9999") == "2:ABCD 3:ABCD");
        Check("SKU outside the serial column ignored", Mark(p, "SKU1234ABCD") == MarkResult.NotFound);
        Check("serial marked", Mark(p, "s/n f2lxk1abcd12") == MarkResult.Marked);
        Check("rich inline text IMEI marked", Mark(p, D) == MarkResult.Marked && Sold(p, "FF9999") == "2:ABCD 3:ABCD 6:ABCD 7:ABCD");
        Check("missing IMEI", Mark(p, Missing) == MarkResult.NotFound);
        Check("other parts and values kept", Part(p, "xl/custom.bin") == "left alone" && Part(p, "xl/worksheets/sheet1.xml").Contains("299.5")
            && Part(p, "xl/worksheets/sheet1.xml").Contains("mergeCell ref=\"F1:G1\""));
        var xfs = XDocument.Parse(Part(p, "xl/styles.xml")).Descendants().Where(e => e.Name.LocalName == "xf").ToList();
        Check("number format kept, styles reused", xfs.Count == 4 && xfs.Count(x => (string)x.Attribute("numFmtId") == "164") == 2);

        // A second sheet of past sales, holding A (back in stock) and Missing (not in stock).
        string two = MakeBook("two.xlsx");
        using (var zip = ZipFile.Open(two, ZipArchiveMode.Update))
        {
            Action<string, string, string> edit = (name, from, to) =>
            {
                string text; using (var r = new StreamReader(zip.GetEntry(name).Open())) text = r.ReadToEnd();
                zip.GetEntry(name).Delete();
                using (var o = new StreamWriter(zip.CreateEntry(name).Open())) o.Write(text.Replace(from, to));
            };
            edit("xl/workbook.xml", "</sheets>", "<sheet name=\"SOLD\" sheetId=\"2\" r:id=\"rId9\"/></sheets>");
            edit("xl/_rels/workbook.xml.rels", "</Relationships>", "<Relationship Id=\"rId9\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet2.xml\"/></Relationships>");
            using (var o = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet2.xml").Open()))
                o.Write("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\"><v>" + A + "</v></c></row><row r=\"2\"><c r=\"A2\"><v>" + Missing + "</v></c></row></sheetData></worksheet>");
        }
        string past = Part(two, "xl/worksheets/sheet2.xml");
        Check("SOLD sheet left alone", Mark(two, A) == MarkResult.Marked && Sold(two, "FF9999") == "2:ABCD" && Part(two, "xl/worksheets/sheet2.xml") == past);
        Check("only on the SOLD sheet counts as sold", Mark(two, Missing) == MarkResult.AlreadySold);
        Check("no temp files left", Directory.GetFiles(_dir, "*.tmp").Length == 0);
    }

    static void Sharing()
    {
        // Two tills saving to one spreadsheet at the same moment.
        bool kept = true;
        for (int i = 0; i < 15; i++)
        {
            string p = MakeBook("shared" + i + ".xlsx");
            System.Threading.Tasks.Parallel.Invoke(() => Mark(p, A), () => Mark(p, B), () => Mark(p, D));
            kept &= Sold(p, "FF9999") == "2:ABCD 3:ABCD 7:ABCD";
        }
        Check("simultaneous saves all kept", kept);

        // A server that lets the file be written but not swapped.
        string n = MakeBook("noswap.xlsx");
        var me = System.Security.Principal.WindowsIdentity.GetCurrent().User;
        var deny = new System.Security.AccessControl.FileSystemAccessRule(me, System.Security.AccessControl.FileSystemRights.Delete, System.Security.AccessControl.AccessControlType.Deny);
        var dirDeny = new System.Security.AccessControl.FileSystemAccessRule(me, System.Security.AccessControl.FileSystemRights.DeleteSubdirectoriesAndFiles, System.Security.AccessControl.AccessControlType.Deny);
        var acl = File.GetAccessControl(n); acl.AddAccessRule(deny); File.SetAccessControl(n, acl);
        var dirAcl = Directory.GetAccessControl(_dir); dirAcl.AddAccessRule(dirDeny); Directory.SetAccessControl(_dir, dirAcl);
        try
        {
            bool blocked = false;
            try { File.Delete(n); } catch (UnauthorizedAccessException) { blocked = true; }
            Check("falls back to writing in place", blocked && Mark(n, A) == MarkResult.Marked && Sold(n, "FF9999") == "2:ABCD");
        }
        finally
        {
            dirAcl.RemoveAccessRule(dirDeny); Directory.SetAccessControl(_dir, dirAcl);
            acl.RemoveAccessRule(deny); File.SetAccessControl(n, acl);
        }
        Check("no lock or temp files left", Directory.GetFiles(_dir, "~*").Length == 0);
    }

    static void Sql(string db, string sql)
    {
        using (var con = new SQLiteConnection(Watcher.ConnectionString(db, false))) { con.Open(); using (var c = new SQLiteCommand(sql, con)) c.ExecuteNonQuery(); }
        File.SetLastWriteTimeUtc(db, File.GetLastWriteTimeUtc(db).AddSeconds(1));
    }

    static void AddDoc(string db, int id, int type, string note)
    {
        Sql(db, "INSERT INTO Document (Id, Number, DocumentTypeId, DateCreated, Note) VALUES (" + id + ", 'R" + id + "', " + type + ", '2026-01-01 10:00:0" + id + "', " + (note == null ? "NULL" : "'" + note + "'") + ")");
    }

    static void EndToEnd()
    {
        string book = MakeBook("stock.xlsx"), db = Path.Combine(_dir, "pos.db"), data = Path.Combine(_dir, "data");
        Sql(db, "CREATE TABLE DocumentType (Id INTEGER PRIMARY KEY, Code TEXT); INSERT INTO DocumentType VALUES (2,'200'),(4,'220');" +
            "CREATE TABLE Document (Id INTEGER PRIMARY KEY, Number TEXT, DocumentTypeId INT, DateCreated DATETIME, Note TEXT, InternalNote TEXT, UserId INT);" +
            "CREATE TABLE Company (Id INTEGER PRIMARY KEY, Name TEXT); CREATE TABLE User (Id INTEGER PRIMARY KEY, FirstName TEXT, LastName TEXT, Username TEXT, IsEnabled INT)");
        AddDoc(db, 1, 2, A);
        var said = new List<string>();
        Action<string, Severity> notify = (m, s) => said.Add(s + " " + m);
        var w = new Watcher(db, book, "FF9999", data, notify);

        w.Poll();
        Check("sales before install ignored", Sold(book, "FF9999") == "" && said.Count == 0);
        AddDoc(db, 2, 2, null); w.Poll();
        Sql(db, "UPDATE Document SET Note='IMEI " + B + "' WHERE Id=2"); w.Poll();
        Check("note added after the sale", Sold(book, "FF9999") == "3:ABCD" && said.Count == 1 && said[0].StartsWith("Success"));
        AddDoc(db, 3, 4, D); w.Poll();
        Check("refund ignored", Sold(book, "FF9999") == "3:ABCD" && said.Count == 1);

        AddDoc(db, 4, 2, D);
        using (new FileStream(book, FileMode.Open, FileAccess.Read, FileShare.Read)) { w.Poll(); w.Poll(); }
        Check("open spreadsheet: one warning, file untouched", said.Count == 2 && said[1].Contains("Close") && Sold(book, "FF9999") == "3:ABCD");
        w.Poll();
        Check("retried once closed", Sold(book, "FF9999") == "3:ABCD 7:ABCD" && said.Count == 3);

        AddDoc(db, 5, 2, Missing); w.Poll();
        new Watcher(db, book, "FF9999", data, notify).Poll();
        Check("missing IMEI warned once, even after restart", said.Count == 4 && said[3].Contains("not in the device spreadsheet"));
        string second = MakeBook("second.xlsx");
        w = new Watcher(db, null, "FF9999", data, notify); w.Poll();
        AddDoc(db, 6, 2, A); w.Poll();
        Check("nothing happens until a file is chosen", said.Count == 4);
        w.Spreadsheet = book; w.Poll();
        AddDoc(db, 7, 2, "f2lxk1abcd12"); w.Spreadsheet = second; w.Poll();
        Check("changing file applies without a restart", Sold(book, "FF9999") == "2:ABCD 3:ABCD 7:ABCD" && Sold(second, "FF9999") == "6:ABCD");
        Check("daily backup is the original", Sold(Directory.GetFiles(Path.Combine(data, "Backups"), "*stock.xlsx").Single(), "FF9999") == "");
    }

    static void Colors()
    {
        string book = MakeBook("colours.xlsx"), db = Path.Combine(_dir, "colours.db"), data = Path.Combine(_dir, "colourdata");
        Sql(db, "CREATE TABLE DocumentType (Id INTEGER PRIMARY KEY, Code TEXT); INSERT INTO DocumentType VALUES (2,'200');" +
            "CREATE TABLE Document (Id INTEGER PRIMARY KEY, Number TEXT, DocumentTypeId INT, DateCreated DATETIME, Note TEXT, InternalNote TEXT, UserId INT);" +
            "CREATE TABLE Company (Id INTEGER PRIMARY KEY, Name TEXT); CREATE TABLE User (Id INTEGER PRIMARY KEY, FirstName TEXT, LastName TEXT, Username TEXT, IsEnabled INT);" +
            "INSERT INTO User VALUES (1,'Ann','Lee',NULL,1),(2,NULL,NULL,'bob',1),(3,'Ann','Lee',NULL,1),(4,NULL,NULL,NULL,0)");
        var said = new List<string>();
        var w = new Watcher(db, book, "FF9999", data, (m, s) => said.Add(m));
        w.Poll();
        Check("user names", string.Join(",", w.ReadUserNames(true)) == "Ann Lee,bob,Ann Lee (3)" && w.ReadUserNames(false).Last() == "User 4");
        Check("first colours differ and are not saved yet", w.LoadColors(book).Values.Distinct().Count() == 4 && !File.Exists(book + ".colours.txt"));

        AddDoc(db, 1, 2, A); Sql(db, "UPDATE Document SET UserId=1");
        AddDoc(db, 2, 2, B); Sql(db, "UPDATE Document SET UserId=2 WHERE Id=2"); w.Poll();
        var c = w.LoadColors(book);
        Check("each sale in its seller's colour", c["Ann Lee"] != c["bob"] && Sold(book, c["Ann Lee"]) == "2:ABCD" && Sold(book, c["bob"]) == "3:ABCD");
        Check("message names the seller", said.Any(m => m.Contains("bob")));
        Check("colours saved for other tills", File.ReadAllLines(book + ".colours.txt").Contains("bob=Blue"));

        string fresh = MakeBook("fresh.xlsx");
        var shown = w.LoadColors(fresh);
        shown["bob"] = "C4C9D1";
        w.SaveColors(fresh, shown, new[] { "bob" });
        var used = SellerColors.LoadAndSave(fresh, SellerColors.FilesFor(fresh, "", ""), "", w.ReadUserNames(false));
        Check("colours used are the ones shown", shown.All(s => used[s.Key] == s.Value));

        w.SaveColors(book, new Dictionary<string, string> { { "bob", "9BE09B" } }, new[] { "bob" });
        AddDoc(db, 3, 2, D); Sql(db, "UPDATE Document SET UserId=2 WHERE Id=3");
        AddDoc(db, 4, 2, B); Sql(db, "UPDATE Document SET UserId=1 WHERE Id=4"); w.Poll();
        Check("changed colour used for new sales only", Sold(book, "9BE09B") == "7:ABCD" && Sold(book, "99BBFF") == "3:ABCD");
        Check("row in a former colour still counts as sold", Sold(book, c["Ann Lee"]) == "2:ABCD");

        string dir = Path.Combine(_dir, "named"); Directory.CreateDirectory(dir);
        string named = Path.Combine(dir, "stock.xlsx"), oldFile = named + ".colours.txt";
        File.Copy(MakeBook("named.xlsx"), named);
        w.Spreadsheet = named;
        w.SaveColors(named, new Dictionary<string, string> { { "bob", "C4C9D1" } }, new[] { "bob" });
        Check("no store name: named after the spreadsheet", File.Exists(oldFile));
        Sql(db, "INSERT INTO Company VALUES (1, 'Bob''s A/C: Phones')");
        AddDoc(db, 5, 2, "f2lxk1abcd12"); Sql(db, "UPDATE Document SET UserId=2 WHERE Id=5"); w.Poll();
        string storeFile = Path.Combine(dir, "Bob's A-C- Phones colours.txt");
        Check("file named after the store, colours kept", File.Exists(storeFile) && !File.Exists(oldFile) && w.LoadColors(named)["bob"] == "C4C9D1");
        Check("store name inside the file", File.ReadAllLines(storeFile)[0].StartsWith("# Bob's A/C: Phones"));
        Check("row uses the kept colour", Sold(named, "C4C9D1").Contains("6:ABCD"));
        Sql(db, "UPDATE Company SET Name='New Name'");
        w = new Watcher(db, named, "FF9999", data, (m, s) => { });
        Check("store renamed: colours kept", w.LoadColors(named)["bob"] == "C4C9D1");
        w.SaveColors(named, w.LoadColors(named), new string[0]);
        Check("store renamed: new file", File.Exists(Path.Combine(dir, "New Name colours.txt")));

        var many = SellerColors.Load(book, new[] { book + ".colours.txt" }, Enumerable.Range(1, 40).Select(i => "u" + i));
        Check("more users than colours", many.Count >= 40 && many.Values.Distinct().Count() == SellerColors.Palette.Length);
    }

    static IEnumerable<T> All<T>(System.Windows.DependencyObject o) where T : class
    {
        if (o is T) yield return o as T;
        foreach (var child in System.Windows.LogicalTreeHelper.GetChildren(o).OfType<System.Windows.DependencyObject>())
            foreach (T t in All<T>(child)) yield return t;
    }

    static void Window()
    {
        var page = new SettingsWindow();
        var colors = new Dictionary<string, string> { { "Ann", "FF9999" }, { "Bob", "99BBFF" } };
        page.ShowColors(new List<string> { "Ann", "Bob" }, colors);
        var pickers = All<System.Windows.Controls.ComboBox>(page).ToList();
        pickers[0].SelectedIndex = 1; // Blue, which is Bob's
        Check("taking a used colour swaps", pickers.Count == 2 && colors["Ann"] == "99BBFF" && colors["Bob"] == "FF9999" && pickers[1].SelectedIndex == 0);
        pickers[0].SelectedIndex = 2;
        Check("taking a free colour does not", colors["Ann"] == "9BE09B" && colors["Bob"] == "FF9999");
    }

    static void SettingsFile()
    {
        string user = Path.Combine(_dir, "user.txt"), installed = Path.Combine(_dir, "installed.txt");
        File.WriteAllLines(installed, new[] { "Spreadsheet=C:\\old.xlsx", "Color=FFFF00" });
        var s = new Settings(user, installed);
        Check("installer settings are the default", s.Get("Spreadsheet") == "C:\\old.xlsx" && s.Get("Database") == null);
        s.Set("Spreadsheet", "C:\\a = b.xlsx"); s.Set("Spreadsheet", "C:\\c = d.xlsx");
        s = new Settings(user, installed);
        Check("chosen file is remembered", s.Get("Spreadsheet") == "C:\\c = d.xlsx" && s.Get("Color") == "FFFF00" && File.ReadAllLines(user).Length == 1);
    }

    static void Database()
    {
        string program = Path.Combine(_dir, "program"), profile = Path.Combine(_dir, "profile"), local = Path.Combine(profile, "Aronium.Storage.Local");
        Directory.CreateDirectory(Path.Combine(program, "Data")); Directory.CreateDirectory(local);
        Check("database in the user profile", App.FindDatabase(program, profile) == Path.Combine(profile, "Data", "pos.db"));
        File.WriteAllText(Path.Combine(program, "Data", "pos.db"), "");
        Check("database in the program folder first", App.FindDatabase(program, profile) == Path.Combine(program, "Data", "pos.db"));
        string properties = Path.Combine(local, "Aronium.Local.properties");
        File.WriteAllText(properties, "<P><DatabasePath>\\\\offline-server\\shop\\pos.db</DatabasePath></P>");
        Check("custom database on a server", App.FindDatabase(program, profile) == "\\\\offline-server\\shop\\pos.db");
        File.WriteAllText(properties, "<P><DatabasePath>" + profile + "</DatabasePath></P>");
        Check("custom database folder", App.FindDatabase(program, profile) == Path.Combine(profile, "pos.db"));
    }

    static void Setup()
    {
        string root = Path.Combine(_dir, "setup"), aronium = Path.Combine(root, "Aronium"), key = @"Software\SoldDeviceTests-" + Guid.NewGuid().ToString("N");
        foreach (string f in new[] { "System.Data.SQLite.dll", "x64\\SQLite.Interop.dll", "Modules\\SoldDeviceMarker\\SoldDeviceMarker.dll" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(aronium, f)));
            File.WriteAllText(Path.Combine(aronium, f), f);
        }
        string self = Path.Combine(root, "setup.exe"), extra = Path.Combine(root, "App", "mine.txt");
        File.WriteAllText(self, "setup");
        var i = new SoldDeviceSetup.Installer { Folder = Path.Combine(root, "App"), StartupLink = Path.Combine(root, "startup.lnk"), MenuLink = Path.Combine(root, "menu.lnk"), RegistryKey = key,
            OldFolder = Path.Combine(root, "Old"), OldStartupLink = Path.Combine(root, "oldstartup.lnk"), OldMenuLink = Path.Combine(root, "oldmenu.lnk"), OldRegistryKey = key + "-old" };
        try
        {
            foreach (string f in new[] { "SoldDeviceMarker.exe", "Uninstall.exe", "System.Data.SQLite.dll", "x64\\SQLite.Interop.dll" })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(i.OldFolder, f)));
                File.WriteAllText(Path.Combine(i.OldFolder, f), "");
            }
            File.WriteAllText(Path.Combine(i.OldFolder, "settings.txt"), "AroniumFolder=" + aronium);
            File.WriteAllText(i.OldStartupLink, "");
            File.WriteAllText(i.OldMenuLink, "");
            Microsoft.Win32.Registry.CurrentUser.CreateSubKey(i.OldRegistryKey).Close();
            Check("setup finds the app under its old name", i.IsInstalled && i.StartsWithWindows && i.DefaultAronium() == aronium);
            bool refused = false;
            try { i.Install(root, true, new byte[] { 1 }, self); } catch (InvalidOperationException) { refused = true; }
            Check("setup refuses a folder without Aronium", refused && !Directory.Exists(i.Folder));
            i.Install(aronium, true, new byte[] { 1 }, self);
            Check("setup installs the files", File.ReadAllBytes(i.App).Length == 1 && File.Exists(Path.Combine(i.Folder, "x64", "SQLite.Interop.dll")) && i.DefaultAronium() == aronium);
            Check("setup replaces the app under its old name", !Directory.Exists(i.OldFolder) && !File.Exists(i.OldStartupLink) && !File.Exists(i.OldMenuLink) && Microsoft.Win32.Registry.CurrentUser.OpenSubKey(i.OldRegistryKey) == null);
            Check("setup creates the shortcuts", File.Exists(i.StartupLink) && File.Exists(i.MenuLink));
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key))
                Check("setup is listed in installed apps", ((string)k.GetValue("UninstallString")).EndsWith("Uninstall.exe\" --uninstall"));
            i.Install(aronium, false, new byte[] { 1, 2 }, Path.Combine(i.Folder, "Uninstall.exe"));
            Check("update replaces the app and startup choice", File.ReadAllBytes(i.App).Length == 2 && !File.Exists(i.StartupLink));
            SoldDeviceSetup.Installer.RemoveOldPlugin(aronium);
            Check("setup removes the old plugin only", !Directory.Exists(SoldDeviceSetup.Installer.OldPlugin(aronium)) && Directory.Exists(Path.Combine(aronium, "Modules")));
            File.WriteAllText(extra, "");
            i.Uninstall(self);
            Check("uninstall keeps files it did not create", Directory.GetFileSystemEntries(i.Folder).Single() == extra && !File.Exists(i.MenuLink) && Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key) == null);
            File.Delete(extra); i.Install(aronium, true, new byte[] { 1 }, self); i.Uninstall(self);
            Check("uninstall removes everything", !Directory.Exists(i.Folder) && !File.Exists(i.StartupLink));
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key, false); Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key + "-old", false); }
    }

    static void Updates()
    {
        string dir = Path.Combine(_dir, "updates"), data = Path.Combine(dir, "data"), json = Path.Combine(dir, "latest.json"), setup = Path.Combine(dir, "Setup.exe");
        Directory.CreateDirectory(data);
        File.Copy(typeof(Updater).Assembly.Location, setup);
        string prefix = new Uri(dir).AbsoluteUri + "/", sha;
        using (var h = System.Security.Cryptography.SHA256.Create()) sha = BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(setup))).Replace("-", "").ToLowerInvariant();
        Version real = typeof(Updater).Assembly.GetName().Version;
        string settings = Path.Combine(data, "settings.txt");
        Func<string, Updater> make = v => new Updater(data, new Settings(settings, "none")) { LatestUrl = new Uri(json).AbsoluteUri, DownloadPrefix = prefix, FileName = "Setup.exe", Current = new Version(v) };
        Action<string, string, string> publish = (tag, url, digest) => File.WriteAllText(json,
            "{\"tag_name\":\"" + tag + "\",\"assets\":[{\"name\":\"other.zip\"},{\"name\":\"Setup.exe\",\"browser_download_url\":\"" + url + "\"" + (digest == null ? "" : ",\"digest\":\"" + digest + "\"") + "}]}");
        Func<string, string> fails = v => { try { make(v).Download(false); return null; } catch (InvalidDataException ex) { return ex.Message; } };
        string tagged = "v" + real.ToString(3), good = "sha256:" + sha, file = Path.Combine(data, "Update", "Setup.exe");

        publish(tagged, prefix + "Setup.exe", good);
        Check("no update when already on the latest version", make(real.ToString()).Download(false) == null && make("99.0.0.0").Download(false) == null);
        publish(tagged, prefix + "Setup.exe", "sha256:" + new string('0', 64));
        Check("update with a wrong checksum refused", (fails("1.0.0.0") ?? "").Contains("checksum") && !File.Exists(file));
        publish(tagged, prefix + "Setup.exe", null);
        Check("update without a checksum refused", (fails("1.0.0.0") ?? "").Contains("no checksum"));
        publish(tagged, "https://example.com/Setup.exe", good);
        Check("update from elsewhere refused", (fails("1.0.0.0") ?? "").Contains("not from"));
        publish("v98.0.0", prefix + "Setup.exe", good);
        Check("mislabelled release refused", (fails(real.ToString()) ?? "").Contains("older version"));
        publish(tagged, prefix + "Setup.exe", good);
        Check("update downloaded", make("1.0.0.0").Download(false) == file && File.Exists(file));
        Check("failed update not repeated the same day", make("1.0.0.0").Download(false) == null && make("1.0.0.0").Download(true) == file);
        Check("update announced once", !make("1.0.0.0").JustUpdated() && make(real.ToString()).JustUpdated() && !make(real.ToString()).JustUpdated());
        Check("a copy that is not installed does not update itself", !make("1.0.0.0").Enabled);
    }
}
