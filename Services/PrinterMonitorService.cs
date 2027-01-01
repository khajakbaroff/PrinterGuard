using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.ServiceProcess;
using PrinterGuard.Models;

namespace PrinterGuard.Services
{
    public class PrinterMonitorService
    {
        private readonly StorageService _storage;
        private readonly Dictionary<string, int> _activeJobPages = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public PrinterMonitorService(StorageService storage)
        {
            _storage = storage;
        }

        public MonitorSnapshot Poll()
        {
            var snapshot = new MonitorSnapshot();

            // 1. Check Print Spooler Service
            try
            {
                using (var sc = new ServiceController("Spooler"))
                {
                    snapshot.SpoolerRunning = sc.Status == ServiceControllerStatus.Running;
                    snapshot.SpoolerStatusText = TranslateServiceStatus(sc.Status);
                }
            }
            catch (Exception ex)
            {
                snapshot.SpoolerRunning = false;
                snapshot.SpoolerStatusText = "Tekshirib bo'lmadi: " + ex.Message;
            }

            if (!snapshot.SpoolerRunning)
            {
                snapshot.OverallSeverity = HealthSeverity.Error;
                return snapshot;
            }

            // 2. Query Jobs first so we can map counts onto printers
            var jobsByPrinter = new Dictionary<string, List<PrintJobInfo>>(StringComparer.OrdinalIgnoreCase);
            var currentJobPages = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int stuckMinutes = _storage.Settings.StuckJobThresholdMinutes;

            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT Name, Document, Owner, JobId, JobStatus, StatusMask, PagesPrinted, TotalPages, Size, TimeSubmitted FROM Win32_PrintJob"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            string compositeName = SafeStr(mo["Name"]); // "PrinterName, JobId"
                            string printerName = compositeName;
                            int comma = compositeName.LastIndexOf(',');
                            if (comma > 0) printerName = compositeName.Substring(0, comma).Trim();

                            int jobId = SafeInt(mo["JobId"]);
                            int statusMask = SafeInt(mo["StatusMask"]);
                            string rawStatus = SafeStr(mo["JobStatus"]);
                            DateTime? submitted = ParseWmiDate(SafeStr(mo["TimeSubmitted"]));
                            int pagesPrinted = SafeInt(mo["PagesPrinted"]);
                            int totalPages = SafeInt(mo["TotalPages"]);

                            bool isError = (statusMask & 0x0002) != 0
                                || (statusMask & 0x0040) != 0
                                || (statusMask & 0x0080) != 0
                                || (statusMask & 0x0100) != 0
                                || rawStatus.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0;

                            bool isDeleting = (statusMask & 0x0004) != 0;
                            bool isStuck = false;
                            if (submitted.HasValue)
                            {
                                double ageMin = (DateTime.Now - submitted.Value).TotalMinutes;
                                if (ageMin >= stuckMinutes && (isError || isDeleting || (statusMask & 0x0010) == 0))
                                    isStuck = true;
                            }

                            var job = new PrintJobInfo
                            {
                                JobId = jobId,
                                PrinterName = printerName,
                                DocumentName = string.IsNullOrWhiteSpace(SafeStr(mo["Document"])) ? "Nomsiz hujjat" : SafeStr(mo["Document"]),
                                Owner = SafeStr(mo["Owner"]),
                                StatusText = TranslateJobStatus(statusMask, rawStatus),
                                PagesPrinted = pagesPrinted,
                                TotalPages = totalPages,
                                SizeBytes = SafeLong(mo["Size"]),
                                SubmittedLocal = submitted,
                                IsError = isError,
                                IsStuck = isStuck
                            };

                            snapshot.Jobs.Add(job);
                            if (!jobsByPrinter.ContainsKey(printerName))
                                jobsByPrinter[printerName] = new List<PrintJobInfo>();
                            jobsByPrinter[printerName].Add(job);

                            string key = printerName + "#" + jobId;
                            currentJobPages[key] = Math.Max(1, Math.Max(pagesPrinted, totalPages));
                        }
                    }
                }
            }
            catch
            {
            }

            // Detect completed jobs -> update LastPrinted + usage stats
            foreach (var kv in _activeJobPages)
            {
                if (!currentJobPages.ContainsKey(kv.Key))
                {
                    int sep = kv.Key.LastIndexOf('#');
                    if (sep > 0)
                    {
                        string pName = kv.Key.Substring(0, sep);
                        _storage.RecordCompletedPrintJob(pName, kv.Value);
                    }
                }
            }
            _activeJobPages.Clear();
            foreach (var kv in currentJobPages) _activeJobPages[kv.Key] = kv.Value;

            // 3. Query Printers
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name, DriverName, PortName, Default, WorkOffline, PrinterStatus, DetectedErrorState, PrinterState, Shared, Network FROM Win32_Printer"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            string name = SafeStr(mo["Name"]);
                            string driver = SafeStr(mo["DriverName"]);
                            string port = SafeStr(mo["PortName"]);
                            bool isDefault = SafeBool(mo["Default"]);
                            bool workOffline = SafeBool(mo["WorkOffline"]);
                            bool isShared = SafeBool(mo["Shared"]);
                            bool wmiNetwork = SafeBool(mo["Network"]);
                            int status = SafeInt(mo["PrinterStatus"]);
                            int errState = SafeInt(mo["DetectedErrorState"]);
                            int stateFlags = SafeInt(mo["PrinterState"]);

                            bool isVirtual = port.Equals("PORTPROMPT:", StringComparison.OrdinalIgnoreCase)
                                || port.Equals("nul:", StringComparison.OrdinalIgnoreCase)
                                || port.Equals("FILE:", StringComparison.OrdinalIgnoreCase)
                                || name.IndexOf("PDF", StringComparison.OrdinalIgnoreCase) >= 0
                                || name.IndexOf("OneNote", StringComparison.OrdinalIgnoreCase) >= 0
                                || name.IndexOf("XPS", StringComparison.OrdinalIgnoreCase) >= 0
                                || name.IndexOf("Fax", StringComparison.OrdinalIgnoreCase) >= 0;

                            PrinterBrand brand = DetectBrand(name, driver);
                            bool isEpson = brand == PrinterBrand.Epson;
                            bool isV4 = driver.IndexOf("V4 Class Driver", StringComparison.OrdinalIgnoreCase) >= 0;

                            bool isNetPort = wmiNetwork
                                || port.StartsWith("IP_", StringComparison.OrdinalIgnoreCase)
                                || port.StartsWith("WSD", StringComparison.OrdinalIgnoreCase)
                                || port.StartsWith("\\\\", StringComparison.OrdinalIgnoreCase)
                                || port.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                                || System.Text.RegularExpressions.Regex.IsMatch(port, @"^\d{1,3}(\.\d{1,3}){3}");

                            string connLabel = isVirtual
                                ? "Virtual"
                                : (port.StartsWith("\\\\")
                                    ? "Ulashilgan (Shared)"
                                    : (isNetPort
                                        ? "Wi-Fi / Tarmoq"
                                        : (port.StartsWith("USB", StringComparison.OrdinalIgnoreCase) ? "USB (" + port + ")" : port)));

                            List<PrintJobInfo> pJobs;
                            jobsByPrinter.TryGetValue(name, out pJobs);
                            int jobCount = pJobs != null ? pJobs.Count : 0;
                            int stuckCount = pJobs != null ? pJobs.Count(j => j.IsStuck) : 0;
                            int errJobCount = pJobs != null ? pJobs.Count(j => j.IsError) : 0;

                            bool isPaused = (stateFlags & 0x0001) != 0 || status == 1;
                            bool isOffline = workOffline || (stateFlags & 0x0080) != 0 || status == 7;

                            var info = new PrinterInfo
                            {
                                Name = name,
                                DriverName = driver,
                                PortName = port,
                                IsDefault = isDefault,
                                IsEpson = isEpson,
                                IsVirtual = isVirtual,
                                IsNetwork = isNetPort,
                                IsShared = isShared || port.StartsWith("\\\\"),
                                IsOffline = isOffline,
                                IsPaused = isPaused,
                                Brand = brand,
                                BrandLabel = BrandToLabel(brand),
                                ConnectionLabel = connLabel,
                                PrinterStatusCode = status,
                                DetectedErrorState = errState,
                                PrinterStateFlags = stateFlags,
                                JobCount = jobCount,
                                StuckJobCount = stuckCount,
                                ErrorJobCount = errJobCount,
                                IsV4ClassDriver = isV4
                            };

                            EvaluatePrinterHealth(info);
                            snapshot.Printers.Add(info);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _storage.AddLog(LogLevel.Error, "Monitoring", "-", "Printerlar ro'yxatini olishda xato: " + ex.Message);
            }

            // Sort: physical default/Epson first, then other physical, then virtual
            snapshot.Printers = snapshot.Printers
                .OrderBy(p => p.IsVirtual ? 1 : 0)
                .ThenByDescending(p => p.IsDefault)
                .ThenByDescending(p => p.IsEpson)
                .ThenBy(p => p.Name)
                .ToList();

            var physical = snapshot.Printers.Where(p => !p.IsVirtual).ToList();
            var targetList = physical.Count > 0 ? physical : snapshot.Printers;
            if (targetList.Any(p => p.Severity == HealthSeverity.Error))
                snapshot.OverallSeverity = HealthSeverity.Error;
            else if (targetList.Any(p => p.Severity == HealthSeverity.Warning))
                snapshot.OverallSeverity = HealthSeverity.Warning;
            else
                snapshot.OverallSeverity = HealthSeverity.Ok;

            return snapshot;
        }

        private static PrinterBrand DetectBrand(string name, string driver)
        {
            string combined = ((name ?? "") + " " + (driver ?? "")).ToUpperInvariant();
            if (combined.Contains("EPSON")) return PrinterBrand.Epson;
            if (combined.Contains("CANON")) return PrinterBrand.Canon;
            if (combined.Contains("HP ") || combined.Contains("HEWLETT") || combined.Contains("LASERJET") || combined.Contains("DESKJET") || combined.Contains("SMART TANK")) return PrinterBrand.HP;
            if (combined.Contains("BROTHER")) return PrinterBrand.Brother;
            if (combined.Contains("KYOCERA") || combined.Contains("ECOSYS") || combined.Contains("TASKALFA")) return PrinterBrand.Kyocera;
            if (combined.Contains("SAMSUNG") || combined.Contains("XEROX")) return PrinterBrand.Samsung;
            if (combined.Contains("XPRINTER") || combined.Contains("POS") || combined.Contains("THERMAL") || combined.Contains("58MM") || combined.Contains("80MM") || combined.Contains("RECEIPT") || combined.Contains("RONGTA"))
                return PrinterBrand.ThermalPos;
            return PrinterBrand.Universal;
        }

        private static string BrandToLabel(PrinterBrand brand)
        {
            switch (brand)
            {
                case PrinterBrand.Epson: return "EPSON";
                case PrinterBrand.Canon: return "CANON";
                case PrinterBrand.HP: return "HP";
                case PrinterBrand.Brother: return "BROTHER";
                case PrinterBrand.Kyocera: return "KYOCERA";
                case PrinterBrand.Samsung: return "SAMSUNG / XEROX";
                case PrinterBrand.ThermalPos: return "CHEK / POS";
                default: return "UNIVERSAL";
            }
        }

        private static void EvaluatePrinterHealth(PrinterInfo p)
        {
            int flags = p.PrinterStateFlags;
            int err = p.DetectedErrorState;

            if ((flags & 0x0008) != 0 || err == 8)
            {
                p.Severity = HealthSeverity.Error;
                p.StatusSummary = "Qog'oz tiqilib qolgan";
                p.DiagnosticDetails = "Printer ichida qog'oz tiqilib qolganligi aniqlandi.";
                p.RecommendedAction = "Printer qopqog'ini ochib tiqilgan qog'ozni ehtiyotkorlik bilan chiqarib oling, so'ng '1 Tugmada Tuzatish'ni bosing.";
                return;
            }

            if ((flags & 0x0010) != 0 || err == 4)
            {
                p.Severity = HealthSeverity.Error;
                p.StatusSummary = "Qog'oz tugagan";
                p.DiagnosticDetails = "Printer lotogida qog'oz yo'q yoki sensor qog'ozni ko'rmayapti.";
                p.RecommendedAction = "Qog'oz soling, cheklagichlarni to'g'rilang va printerdagi qog'oz tugmasini bosing.";
                return;
            }

            if ((flags & 0x400000) != 0 || err == 7)
            {
                p.Severity = HealthSeverity.Error;
                p.StatusSummary = "Qopqoq ochiq";
                p.DiagnosticDetails = "Printer qopqog'i yoki kartrij bo'limi yopilmagan.";
                p.RecommendedAction = "Printer qopqog'ini chertguncha mahkam yoping.";
                return;
            }

            if ((flags & 0x40000) != 0 || err == 6)
            {
                p.Severity = HealthSeverity.Error;
                p.StatusSummary = "Siyoh / Toner tugagan";
                p.DiagnosticDetails = "Siyoh yoki toner darajasi kritik holatda.";
                p.RecommendedAction = "Siyoh idishlari yoki toner kartrijini tekshiring va to'ldiring.";
                return;
            }

            if ((flags & 0x0002) != 0 || err == 11 || err == 9)
            {
                p.Severity = HealthSeverity.Error;
                p.StatusSummary = "Printer xatoligi";
                p.DiagnosticDetails = "Printer xatolik holatida (USB/Wi-Fi uzilishi, pampers to'lishi yoki drayver muammosi bo'lishi mumkin).";
                p.RecommendedAction = "'1 Tugmada Tuzatish'ni bosing. Chiroqlar yonib-o'chsa 'Tarmoq va Xatolar' bo'limidan xato kodini tekshiring.";
                return;
            }

            if (p.ErrorJobCount > 0 || p.StuckJobCount > 0)
            {
                p.Severity = HealthSeverity.Error;
                p.StatusSummary = "Navbatda hujjat qotib qolgan";
                p.DiagnosticDetails = string.Format("Navbatda {0} ta xatoli / {1} ta qotib qolgan hujjat bor.", p.ErrorJobCount, p.StuckJobCount);
                p.RecommendedAction = "'1 Tugmada Tuzatish' yoki 'Spooler Restart' orqali navbatni tozalang.";
                return;
            }

            if (p.IsPaused)
            {
                p.Severity = HealthSeverity.Warning;
                p.StatusSummary = "Pauzada (To'xtatilgan)";
                p.DiagnosticDetails = "Printer Windows tomonidan pauza rejimiga qo'yilgan.";
                p.RecommendedAction = "'1 Tugmada Tuzatish' tugmasini bosib pauzadan chiqaring.";
                return;
            }

            if (p.IsOffline)
            {
                p.Severity = HealthSeverity.Warning;
                p.StatusSummary = "Offline (Ulanmagan / O'chiq)";
                p.DiagnosticDetails = p.IsNetwork
                    ? "Wi-Fi/Tarmoq printeriga ulanib bo'lmayapti (o'chiq, IP o'zgargan yoki Windows tarmoq xatosi)."
                    : "Printer o'chirilgan, USB kabel uzilgan yoki 'Use Printer Offline' rejimi yoqilgan.";
                p.RecommendedAction = p.IsNetwork
                    ? "Printer Wi-Fi ga ulanganini tekshiring, so'ng 'Tarmoq va Xatolar' bo'limidan Ping/SNMP tekshiring."
                    : "Printer tokda va USB kabel ulanganligini tekshiring, so'ng '1 Tugmada Tuzatish'ni bosing.";
                return;
            }

            if ((flags & 0x20000) != 0 || err == 5)
            {
                p.Severity = HealthSeverity.Warning;
                p.StatusSummary = "Siyoh / Toner kamaygan";
                p.DiagnosticDetails = "Siyoh yoki toner kam qolganligi haqida ogohlantirish.";
                p.RecommendedAction = "Siyoh/toner zaxirasini tekshirib qo'ying.";
                return;
            }

            if ((flags & 0x0400) != 0 || p.PrinterStatusCode == 4)
            {
                p.Severity = HealthSeverity.Ok;
                p.StatusSummary = "Chop etmoqda...";
                p.DiagnosticDetails = string.Format("Faol chop etish jarayoni ({0} ta hujjat navbatda).", p.JobCount);
                p.RecommendedAction = "Hammasi joyida.";
                return;
            }

            p.Severity = HealthSeverity.Ok;
            p.StatusSummary = "Tayyor (Normal)";
            p.DiagnosticDetails = p.IsEpson && p.IsV4ClassDriver
                ? "Printer tayyor. Windows V4 drayverida ham Epson apparat chistkasi to'g'ridan-to'g'ri USB orqali ishlaydi."
                : "Printer normal holatda va chop etishga tayyor.";
            p.RecommendedAction = "Muammo aniqlanmadi.";
        }

        private static string TranslateServiceStatus(ServiceControllerStatus status)
        {
            switch (status)
            {
                case ServiceControllerStatus.Running: return "Ishlamoqda (Running)";
                case ServiceControllerStatus.Stopped: return "To'xtagan (Stopped)";
                case ServiceControllerStatus.Paused: return "Pauzada";
                case ServiceControllerStatus.StartPending: return "Ishga tushmoqda...";
                case ServiceControllerStatus.StopPending: return "To'xtatilmoqda...";
                default: return status.ToString();
            }
        }

        private static string TranslateJobStatus(int mask, string raw)
        {
            var parts = new List<string>();
            if ((mask & 0x0001) != 0) parts.Add("Pauzada");
            if ((mask & 0x0002) != 0) parts.Add("Xatolik");
            if ((mask & 0x0004) != 0) parts.Add("O'chirilmoqda");
            if ((mask & 0x0008) != 0) parts.Add("Spooling");
            if ((mask & 0x0010) != 0) parts.Add("Chop etilmoqda");
            if ((mask & 0x0020) != 0) parts.Add("Offline");
            if ((mask & 0x0040) != 0) parts.Add("Qog'oz yo'q");
            if ((mask & 0x0080) != 0) parts.Add("Chop etildi");
            if ((mask & 0x0100) != 0) parts.Add("Foydalanuvchi aralashuvi kerak");
            if (parts.Count > 0) return string.Join(", ", parts);
            return string.IsNullOrWhiteSpace(raw) ? "Navbatda" : raw;
        }

        private static DateTime? ParseWmiDate(string wmiDate)
        {
            if (string.IsNullOrWhiteSpace(wmiDate)) return null;
            try { return ManagementDateTimeConverter.ToDateTime(wmiDate); }
            catch { return null; }
        }

        private static string SafeStr(object obj) { return obj == null ? "" : obj.ToString(); }
        private static int SafeInt(object obj) { try { return obj == null ? 0 : Convert.ToInt32(obj); } catch { return 0; } }
        private static long SafeLong(object obj) { try { return obj == null ? 0 : Convert.ToInt64(obj); } catch { return 0; } }
        private static bool SafeBool(object obj) { try { return obj != null && Convert.ToBoolean(obj); } catch { return false; } }
    }
}
