using System;
using System.Collections.Generic;
using System.IO;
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
                        string raw = File.ReadAllText(_settingsPath);
                        var loaded = _json.Deserialize<AppSettings>(raw);
                        if (loaded != null)
                        {
                            if (loaded.LastActivityIsoByPrinter == null)
                                loaded.LastActivityIsoByPrinter = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            if (loaded.LastAntiClogNoticeIsoByPrinter == null)
                                loaded.LastAntiClogNoticeIsoByPrinter = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            if (loaded.PollIntervalSeconds < 2) loaded.PollIntervalSeconds = 5;
                            if (loaded.AntiClogDaysInterval < 1) loaded.AntiClogDaysInterval = 5;
                            if (loaded.StuckJobThresholdMinutes < 1) loaded.StuckJobThresholdMinutes = 5;
                            return loaded;
                        }
                    }
                }
                catch
                {
                    // Fallback to defaults if corrupted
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
                    File.WriteAllText(temp, raw);
                    if (File.Exists(_settingsPath)) File.Delete(_settingsPath);
                    File.Move(temp, _settingsPath);
                }
                catch
                {
                    // Ignore disk write failure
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
                        string raw = File.ReadAllText(_historyPath);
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
                File.WriteAllText(temp, raw);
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
                if (Logs.Count > 400)
                {
                    Logs.RemoveRange(400, Logs.Count - 400);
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
    }
}
