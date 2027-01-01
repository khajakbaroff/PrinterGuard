using System;
using System.Collections.Generic;

namespace PrinterGuard.Models
{
    public enum HealthSeverity
    {
        Ok = 0,
        Warning = 1,
        Error = 2
    }

    public enum LogLevel
    {
        Info = 0,
        Success = 1,
        Warning = 2,
        Error = 3
    }

    public enum PrinterBrand
    {
        Universal = 0,
        Epson = 1,
        Canon = 2,
        HP = 3,
        Brother = 4,
        Kyocera = 5,
        Samsung = 6,
        ThermalPos = 7
    }

    public class PrinterInfo
    {
        public string Name { get; set; }
        public string DriverName { get; set; }
        public string PortName { get; set; }
        public bool IsDefault { get; set; }
        public bool IsEpson { get; set; }
        public bool IsVirtual { get; set; }
        public bool IsNetwork { get; set; }
        public bool IsShared { get; set; }
        public bool IsOffline { get; set; }
        public bool IsPaused { get; set; }
        public PrinterBrand Brand { get; set; }
        public string BrandLabel { get; set; }
        public string ConnectionLabel { get; set; }
        public int PrinterStatusCode { get; set; }
        public int DetectedErrorState { get; set; }
        public int PrinterStateFlags { get; set; }
        public string StatusSummary { get; set; }
        public string DiagnosticDetails { get; set; }
        public string RecommendedAction { get; set; }
        public HealthSeverity Severity { get; set; }
        public int JobCount { get; set; }
        public int StuckJobCount { get; set; }
        public int ErrorJobCount { get; set; }
        public bool IsV4ClassDriver { get; set; }
    }

    public class PrintJobInfo
    {
        public int JobId { get; set; }
        public string PrinterName { get; set; }
        public string DocumentName { get; set; }
        public string Owner { get; set; }
        public string StatusText { get; set; }
        public int PagesPrinted { get; set; }
        public int TotalPages { get; set; }
        public long SizeBytes { get; set; }
        public DateTime? SubmittedLocal { get; set; }
        public bool IsError { get; set; }
        public bool IsStuck { get; set; }
    }

    public class MonitorSnapshot
    {
        public DateTime Timestamp { get; set; }
        public bool SpoolerRunning { get; set; }
        public string SpoolerStatusText { get; set; }
        public List<PrinterInfo> Printers { get; set; }
        public List<PrintJobInfo> Jobs { get; set; }
        public HealthSeverity OverallSeverity { get; set; }

        public MonitorSnapshot()
        {
            Printers = new List<PrinterInfo>();
            Jobs = new List<PrintJobInfo>();
            Timestamp = DateTime.Now;
        }
    }

    public class ActionResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public bool NeedsElevation { get; set; }

        public static ActionResult Ok(string message)
        {
            return new ActionResult { Success = true, Message = message };
        }

        public static ActionResult Fail(string message, bool needsElevation = false)
        {
            return new ActionResult { Success = false, Message = message, NeedsElevation = needsElevation };
        }
    }

    public class LogEntry
    {
        public string Timestamp { get; set; }
        public string Level { get; set; }
        public string Category { get; set; }
        public string PrinterName { get; set; }
        public string Message { get; set; }
    }

    public class SupplyLevelInfo
    {
        public string Name { get; set; }
        public int Percent { get; set; } // -1 = unknown, 0..100 = percentage
        public string ColorHint { get; set; }
    }

    public class NetworkCheckResult
    {
        public string TargetIp { get; set; }
        public bool PingSuccess { get; set; }
        public long PingMs { get; set; }
        public bool Port9100Open { get; set; }
        public bool Port631Open { get; set; }
        public bool Port515Open { get; set; }
        public bool SnmpAvailable { get; set; }
        public int HardwarePageCount { get; set; }
        public List<SupplyLevelInfo> Supplies { get; set; }
        public string Summary { get; set; }

        public NetworkCheckResult()
        {
            Supplies = new List<SupplyLevelInfo>();
            HardwarePageCount = -1;
        }
    }

    public class ErrorGuideItem
    {
        public string Brand { get; set; }
        public string CodeOrSymptom { get; set; }
        public string Cause { get; set; }
        public string Solution { get; set; }
        public string QuickActionKey { get; set; } // "", "smart_fix", "hard_spooler", "net_fix", "head_clean", "nozzle"
    }

    public class PrinterUsageStats
    {
        public string PrinterName { get; set; }
        public int TotalJobsCompleted { get; set; }
        public int TotalPagesEstimated { get; set; }
        public int TotalCleanings { get; set; }
        public string LastUsedIso { get; set; }
    }

    public class PromoBannerData
    {
        public bool Enabled { get; set; }
        public string Badge { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string ButtonText { get; set; }
        public string Url { get; set; }

        public PromoBannerData()
        {
            Enabled = true;
            Badge = "HAMKOR";
            Title = "PrintCraft Studio & IT Xizmatlari";
            Subtitle = "Bosma dizayn studiyasi, printer dasturlari va AI yechimlari — bepul tanishing";
            ButtonText = "Ochish";
            Url = "https://github.com/khajakbaroff";
        }
    }

    public class UpdateCheckResult
    {
        public bool Success { get; set; }
        public bool UpdateAvailable { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string ReleaseUrl { get; set; }
        public string Message { get; set; }
    }

    public class AppSettings
    {
        public string PrimaryPrinterName { get; set; }
        public int PollIntervalSeconds { get; set; }
        public bool AutoFixOfflineAndPaused { get; set; }
        public bool AutoFixSpooler { get; set; }
        public bool AutoFixStuckJobs { get; set; }
        public int StuckJobThresholdMinutes { get; set; }
        public bool EnableNotifications { get; set; }
        public bool EnableAntiClogMonitor { get; set; }
        public int AntiClogDaysInterval { get; set; }
        public bool AutoPrintAntiClogSheet { get; set; }
        public bool MinimizeToTrayOnClose { get; set; }
        public bool UseLightTheme { get; set; }
        public bool OnboardingCompleted { get; set; }
        public string RemotePromoUrl { get; set; }
        public Dictionary<string, string> LastActivityIsoByPrinter { get; set; }
        public Dictionary<string, string> LastAntiClogNoticeIsoByPrinter { get; set; }
        public Dictionary<string, PrinterUsageStats> UsageStatsByPrinter { get; set; }

        public AppSettings()
        {
            PrimaryPrinterName = "";
            PollIntervalSeconds = 5;
            AutoFixOfflineAndPaused = false;
            AutoFixSpooler = false;
            AutoFixStuckJobs = false;
            StuckJobThresholdMinutes = 5;
            EnableNotifications = true;
            EnableAntiClogMonitor = true;
            AntiClogDaysInterval = 5;
            AutoPrintAntiClogSheet = false;
            MinimizeToTrayOnClose = true;
            UseLightTheme = false;
            OnboardingCompleted = false;
            RemotePromoUrl = "";
            LastActivityIsoByPrinter = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            LastAntiClogNoticeIsoByPrinter = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            UsageStatsByPrinter = new Dictionary<string, PrinterUsageStats>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
