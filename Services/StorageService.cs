using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using PrinterGuard.Models;

namespace PrinterGuard.Services
{
    public class StorageService
    {
        private readonly object _sync = new object();
        private readonly string _dataDir;
        private readonly string _settingsPath;
        private readonly string _historyPath;
        private readonly string _promoCachePath;
        private readonly JavaScriptSerializer _json;

        public AppSettings Settings { get; private set; }
        public List<LogEntry> Logs { get; private set; }

        public event Action<LogEntry> LogAdded;

        public StorageService()
        {
            _dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "PrinterGuard");
            _settingsPath = Path.Combine(_dataDir, "settings.json");
            _historyPath = Path.Combine(_dataDir, "history.json");
            _promoCachePath = Path.Combine(_dataDir, "promo_cache.json");
            _json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

            Directory.CreateDirectory(_dataDir);
            Settings = LoadSettings();
            Logs = LoadLogs();
        }

        public string DataDirectory
        {
            get { return _dataDir; }
        }

        private AppSettings LoadSettings()
        {
            lock (_sync)
            {
                try
                {
                    if (File.Exists(_settingsPath))
                    {
                        string raw = File.ReadAllText(_settingsPath, Encoding.UTF8);
                        var loaded = _json.Deserialize<AppSettings>(raw);
                        if (loaded != null)
                        {
                            if (loaded.LastActivityIsoByPrinter == null)
                                loaded.LastActivityIsoByPrinter = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            if (loaded.LastAntiClogNoticeIsoByPrinter == null)
                                loaded.LastAntiClogNoticeIsoByPrinter = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            if (loaded.UsageStatsByPrinter == null)
                                loaded.UsageStatsByPrinter = new Dictionary<string, PrinterUsageStats>(StringComparer.OrdinalIgnoreCase);
                            if (loaded.PollIntervalSeconds < 2) loaded.PollIntervalSeconds = 5;
                            if (loaded.AntiClogDaysInterval < 1) loaded.AntiClogDaysInterval = 5;
                            if (loaded.StuckJobThresholdMinutes < 1) loaded.StuckJobThresholdMinutes = 5;
                            return loaded;
                        }
                    }
                }
                catch
                {
                }
                return new AppSettings();
            }
        }

        public void SaveSettings()
        {
            lock (_sync)
            {
                try
                {
                    Directory.CreateDirectory(_dataDir);
                    string raw = _json.Serialize(Settings);
                    string temp = _settingsPath + ".tmp";
                    File.WriteAllText(temp, raw, Encoding.UTF8);
                    if (File.Exists(_settingsPath)) File.Delete(_settingsPath);
                    File.Move(temp, _settingsPath);
                }
                catch
                {
                }
            }
        }

        private List<LogEntry> LoadLogs()
        {
            lock (_sync)
            {
                try
                {
                    if (File.Exists(_historyPath))
                    {
                        string raw = File.ReadAllText(_historyPath, Encoding.UTF8);
                        var list = _json.Deserialize<List<LogEntry>>(raw);
                        if (list != null) return list;
                    }
                }
                catch
                {
                }
                return new List<LogEntry>();
            }
        }

        private void SaveLogsLocked()
        {
            try
            {
                Directory.CreateDirectory(_dataDir);
                string raw = _json.Serialize(Logs);
                string temp = _historyPath + ".tmp";
                File.WriteAllText(temp, raw, Encoding.UTF8);
                if (File.Exists(_historyPath)) File.Delete(_historyPath);
                File.Move(temp, _historyPath);
            }
            catch
            {
            }
        }

        public void AddLog(LogLevel level, string category, string printerName, string message)
        {
            var entry = new LogEntry
            {
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                Level = level.ToString(),
                Category = category ?? "Tizim",
                PrinterName = string.IsNullOrEmpty(printerName) ? "-" : printerName,
                Message = message ?? ""
            };

            lock (_sync)
            {
                Logs.Insert(0, entry);
                if (Logs.Count > 500)
                {
                    Logs.RemoveRange(500, Logs.Count - 500);
                }
                SaveLogsLocked();
            }

            var handler = LogAdded;
            if (handler != null) handler(entry);
        }

        public List<LogEntry> GetLogsSnapshot()
        {
            lock (_sync)
            {
                return new List<LogEntry>(Logs);
            }
        }

        public void ClearLogs()
        {
            lock (_sync)
            {
                Logs.Clear();
                SaveLogsLocked();
            }
        }

        public void RecordPrinterActivity(string printerName, DateTime? whenUtc = null)
        {
            if (string.IsNullOrWhiteSpace(printerName)) return;
            lock (_sync)
            {
                DateTime utc = whenUtc ?? DateTime.UtcNow;
                Settings.LastActivityIsoByPrinter[printerName] = utc.ToString("o");
                SaveSettings();
            }
        }

        public void RecordCompletedPrintJob(string printerName, int pages)
        {
            if (string.IsNullOrWhiteSpace(printerName)) return;
            lock (_sync)
            {
                PrinterUsageStats st;
                if (!Settings.UsageStatsByPrinter.TryGetValue(printerName, out st) || st == null)
                {
                    st = new PrinterUsageStats { PrinterName = printerName };
                    Settings.UsageStatsByPrinter[printerName] = st;
                }
                st.TotalJobsCompleted += 1;
                st.TotalPagesEstimated += Math.Max(1, pages);
                st.LastUsedIso = DateTime.UtcNow.ToString("o");
                Settings.LastActivityIsoByPrinter[printerName] = DateTime.UtcNow.ToString("o");
                SaveSettings();
            }
        }

        public void RecordCleaningRun(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName)) return;
            lock (_sync)
            {
                PrinterUsageStats st;
                if (!Settings.UsageStatsByPrinter.TryGetValue(printerName, out st) || st == null)
                {
                    st = new PrinterUsageStats { PrinterName = printerName };
                    Settings.UsageStatsByPrinter[printerName] = st;
                }
                st.TotalCleanings += 1;
                st.LastUsedIso = DateTime.UtcNow.ToString("o");
                Settings.LastActivityIsoByPrinter[printerName] = DateTime.UtcNow.ToString("o");
                SaveSettings();
            }
        }

        public List<PrinterUsageStats> GetUsageStatsSnapshot()
        {
            lock (_sync)
            {
                var list = new List<PrinterUsageStats>();
                foreach (var kv in Settings.UsageStatsByPrinter)
                {
                    if (kv.Value != null) list.Add(kv.Value);
                }
                return list;
            }
        }

        public DateTime? GetLastPrinterActivityLocal(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName)) return null;
            lock (_sync)
            {
                string iso;
                if (Settings.LastActivityIsoByPrinter.TryGetValue(printerName, out iso))
                {
                    DateTime dt;
                    if (DateTime.TryParse(iso, null, System.Globalization.DateTimeStyles.RoundtripKind, out dt))
                    {
                        return dt.ToLocalTime();
                    }
                }
                return null;
            }
        }

        public DateTime? GetLastAntiClogNoticeLocal(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName)) return null;
            lock (_sync)
            {
                string iso;
                if (Settings.LastAntiClogNoticeIsoByPrinter.TryGetValue(printerName, out iso))
                {
                    DateTime dt;
                    if (DateTime.TryParse(iso, null, System.Globalization.DateTimeStyles.RoundtripKind, out dt))
                    {
                        return dt.ToLocalTime();
                    }
                }
                return null;
            }
        }

        public void RecordAntiClogNotice(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName)) return;
            lock (_sync)
            {
                Settings.LastAntiClogNoticeIsoByPrinter[printerName] = DateTime.UtcNow.ToString("o");
                SaveSettings();
            }
        }

        public PromoBannerData LoadCachedPromo()
        {
            lock (_sync)
            {
                try
                {
                    if (File.Exists(_promoCachePath))
                    {
                        string raw = File.ReadAllText(_promoCachePath, Encoding.UTF8);
                        var promo = _json.Deserialize<PromoBannerData>(raw);
                        if (promo != null) return promo;
                    }
                }
                catch { }
                return new PromoBannerData();
            }
        }

        public void SaveCachedPromo(PromoBannerData promo)
        {
            if (promo == null) return;
            lock (_sync)
            {
                try
                {
                    Directory.CreateDirectory(_dataDir);
                    File.WriteAllText(_promoCachePath, _json.Serialize(promo), Encoding.UTF8);
                }
                catch { }
            }
        }

        public string ExportHistoryCsv(string targetPath)
        {
            var logs = GetLogsSnapshot();
            var sb = new StringBuilder();
            sb.AppendLine("Vaqt,Daraja,Bolim,Printer,Izoh");
            foreach (var l in logs)
            {
                sb.AppendLine(string.Join(",",
                    CsvEsc(l.Timestamp),
                    CsvEsc(l.Level),
                    CsvEsc(l.Category),
                    CsvEsc(l.PrinterName),
                    CsvEsc(l.Message)));
            }
            File.WriteAllText(targetPath, sb.ToString(), new UTF8Encoding(true));
            return targetPath;
        }

        private static string CsvEsc(string s)
        {
            if (s == null) return "\"\"";
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }
}
