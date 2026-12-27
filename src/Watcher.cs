// Watches Aronium's database for sales whose notes contain a device identifier and
// marks those devices in the spreadsheet. The database is only ever read.
using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Linq;

namespace SoldDeviceMarker
{
    public enum Severity { Success, Warning, Error }

    public class Watcher
    {
        private const int MaxSales = 500; // most recent sales re-checked for new notes
        private const int BackupsToKeep = 14;

        private readonly string _database, _color, _dataDir, _stateFile;
        private readonly Action<string, Severity> _notify;
        private readonly HashSet<string> _done = new HashSet<string>();
        private readonly HashSet<string> _warned = new HashSet<string>();
        private readonly object _gate = new object();
        private List<KeyValuePair<long, string>> _users;
        private string _store;
        private volatile string _savedStore; // the store name the colours were last saved under
        private long _startAfter = -1; // sales up to this Id predate the app
        private volatile string _spreadsheet;
        private string _checkedSpreadsheet;
        private DateTime _dbStamp, _sheetStamp;
        private bool _retry;
        private string _lastError;

        private class Pending { public string Key; public string Sale; public string Receipt; public string Seller; public Identifier Id; }

        public Watcher(string database, string spreadsheet, string color, string dataDir, Action<string, Severity> notify)
        {
            _database = database;
            _spreadsheet = spreadsheet;
            _color = color;
            _dataDir = dataDir;
            _notify = notify;
            Directory.CreateDirectory(dataDir);
            _stateFile = Path.Combine(dataDir, "state.txt");
            if (!File.Exists(_stateFile)) return;
            foreach (string line in File.ReadAllLines(_stateFile))
            {
                string[] p = line.Split(new[] { '\t' }, 2);
                if (p.Length < 2) continue;
                if (p[0] == "start") long.TryParse(p[1], out _startAfter);
                else if (p[0] == "done") _done.Add(p[1]);
                else if (p[0] == "warned") _warned.Add(p[1]);
                else if (p[0] == "store") _savedStore = p[1];
            }
        }

        /// <summary>Can be changed while running; takes effect at the next check.</summary>
        public string Spreadsheet { set { _spreadsheet = value; } }

        public void Poll()
        {
            if (!System.Threading.Monitor.TryEnter(_gate)) return; // previous check still running
            try
            {
                Check();
                _lastError = null;
            }
            catch (Exception ex)
            {
                _retry = true;
                if (ex.Message == _lastError) return; // say it once, keep retrying
                _lastError = ex.Message;
                if (Workbook.IsInUse(ex)) _notify("Close the device spreadsheet so the sold device can be highlighted.", Severity.Warning);
                else _notify("Sold device check failed: " + ex.Message, Severity.Error);
            }
            finally { System.Threading.Monitor.Exit(_gate); }
        }

        private void Check()
        {
            string spreadsheet = _spreadsheet;
            if (string.IsNullOrEmpty(spreadsheet)) return;
            DateTime db = File.GetLastWriteTimeUtc(_database), sheet = File.GetLastWriteTimeUtc(spreadsheet);
            if (!_retry && spreadsheet == _checkedSpreadsheet && db == _dbStamp && sheet == _sheetStamp) return;

            List<Pending> pending = ReadPending();
            if (pending.Count > 0)
            {
                if (!File.Exists(spreadsheet)) throw new FileNotFoundException("Spreadsheet not found: " + spreadsheet);
                Dictionary<string, string> colors = SellerColors.LoadAndSave(spreadsheet,
                    SellerColors.FilesFor(spreadsheet, _store, _savedStore), _store, _users.Select(u => u.Value));
                RememberStore(_store);
                var ids = pending.GroupBy(p => p.Id.Value).Select(g => g.First())
                    .ToDictionary(p => p.Id, p => p.Seller == null ? _color : colors[p.Seller]);
                var sold = SellerColors.Palette.Select(p => p[1]).Concat(new[] { _color });
                Report(pending, Workbook.Mark(spreadsheet, ids, sold, Backup));
                sheet = File.GetLastWriteTimeUtc(spreadsheet);
            }
            _checkedSpreadsheet = spreadsheet;
            _dbStamp = db;
            _sheetStamp = sheet;
            _retry = false;
        }

        public static string ConnectionString(string database, bool readOnly)
        {
            // SQLite's driver drops half of the leading backslashes of a \\server path.
            if (database.StartsWith(@"\\")) database = @"\\\\" + database.TrimStart('\\');
            return new SQLiteConnectionStringBuilder { DataSource = database, ReadOnly = readOnly, FailIfMissing = readOnly }.ConnectionString;
        }

        private void RememberStore(string store)
        {
            if (store == _savedStore) return;
            _savedStore = store;
            Remember("store", store);
        }

        private string ReadStore()
        {
            using (var con = new SQLiteConnection(ConnectionString(_database, true)))
            {
                con.Open();
                return SellerColors.ReadStore(con);
            }
        }

        /// <summary>Everyone's colours, disabled users included, so theirs aren't given to others.</summary>
        public Dictionary<string, string> LoadColors(string spreadsheet)
        {
            return SellerColors.Load(spreadsheet, SellerColors.FilesFor(spreadsheet, ReadStore(), _savedStore), ReadUserNames(false));
        }

        public void SaveColors(string spreadsheet, Dictionary<string, string> shown, ICollection<string> changed)
        {
            string store = ReadStore();
            SellerColors.Save(spreadsheet, SellerColors.FilesFor(spreadsheet, store, _savedStore), store, shown, changed);
        }

        public List<string> ReadUserNames(bool enabledOnly)
        {
            using (var con = new SQLiteConnection(ConnectionString(_database, true)))
            {
                con.Open();
                return SellerColors.ReadUsers(con, enabledOnly).Select(u => u.Value).ToList();
            }
        }

        private List<Pending> ReadPending()
        {
            var pending = new List<Pending>();
            using (var con = new SQLiteConnection(ConnectionString(_database, true)))
            {
                con.Open();
                long newest;
                using (var cmd = new SQLiteCommand("SELECT COALESCE(MAX(Id), 0) FROM Document", con))
                    newest = Convert.ToInt64(cmd.ExecuteScalar());
                // First run, or the database was reset or restored from a backup.
                if (_startAfter < 0 || newest < _startAfter)
                {
                    _startAfter = newest;
                    Remember("start", newest.ToString());
                }

                _users = SellerColors.ReadUsers(con, false);
                _store = SellerColors.ReadStore(con);
                const string sql =
                    "SELECT d.Id, d.Number, CAST(d.DateCreated AS TEXT), COALESCE(d.Note, ''), COALESCE(d.InternalNote, ''), d.UserId " +
                    "FROM Document d JOIN DocumentType t ON t.Id = d.DocumentTypeId " +
                    "WHERE t.Code = '200' AND d.Id > @start ORDER BY d.Id DESC LIMIT @max";
                using (var cmd = new SQLiteCommand(sql, con))
                {
                    cmd.Parameters.AddWithValue("@start", _startAfter);
                    cmd.Parameters.AddWithValue("@max", MaxSales);
                    using (SQLiteDataReader r = cmd.ExecuteReader())
                        while (r.Read())
                        {
                            string sale = r.GetInt64(0) + "|" + r.GetValue(2);
                            long seller = r.IsDBNull(5) ? -1 : r.GetInt64(5);
                            foreach (Identifier id in Identifiers.Find(r.GetString(3) + "\n" + r.GetString(4)))
                            {
                                string key = sale + "|" + id.Value;
                                if (!_done.Contains(key))
                                    pending.Add(new Pending { Key = key, Sale = sale, Receipt = Convert.ToString(r.GetValue(1)), Id = id,
                                        Seller = _users.Where(u => u.Key == seller).Select(u => u.Value).FirstOrDefault() });
                            }
                        }
                }
            }
            return pending;
        }

        private void Report(List<Pending> pending, Dictionary<string, MarkResult> results)
        {
            foreach (var sale in pending.GroupBy(p => p.Sale))
            {
                bool resolved = _done.Any(k => k.StartsWith(sale.Key + "|", StringComparison.Ordinal));
                foreach (Pending p in sale)
                {
                    MarkResult result = results[p.Id.Value];
                    if (result != MarkResult.Marked && result != MarkResult.AlreadySold) continue;
                    resolved = true;
                    _done.Add(p.Key);
                    Remember("done", p.Key);
                    if (result == MarkResult.Marked)
                        _notify("Marked as sold: " + p.Id.Value + " (receipt " + p.Receipt + (p.Seller == null ? "" : ", " + p.Seller) + ")", Severity.Success);
                }

                bool hasImei = sale.Any(p => p.Id.Kind == IdKind.Imei);
                foreach (Pending p in sale)
                {
                    MarkResult result = results[p.Id.Value];
                    string message = null;
                    if (result == MarkResult.Ambiguous)
                        message = p.Id.Value + " is on several unsold rows. Highlight the right one by hand (receipt " + p.Receipt + ").";
                    // A serial-shaped word next to a device that was found is probably just text.
                    else if (result == MarkResult.NotFound && (p.Id.Kind == IdKind.Imei || (p.Id.Kind == IdKind.Serial && !resolved && !hasImei)))
                        message = p.Id.Value + " is not in the device spreadsheet (receipt " + p.Receipt + ").";
                    if (message == null || !_warned.Add(p.Key)) continue;
                    Remember("warned", p.Key);
                    _notify(message, Severity.Warning);
                }
            }
        }

        private void Remember(string kind, string value)
        {
            File.AppendAllText(_stateFile, kind + "\t" + value + Environment.NewLine);
        }

        // One copy per day, taken before that day's first change.
        private void Backup(string path)
        {
            string dir = Path.Combine(_dataDir, "Backups");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd") + " " + Path.GetFileName(path));
            if (File.Exists(file)) return;
            File.Copy(path, file);
            foreach (string old in Directory.GetFiles(dir).OrderByDescending(f => f, StringComparer.Ordinal).Skip(BackupsToKeep))
                File.Delete(old);
        }
    }
}
