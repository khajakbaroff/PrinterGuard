using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using PrinterGuard.Models;

namespace PrinterGuard.Services
{
    public class PrinterFixService
    {
        private readonly StorageService _storage;

        public PrinterFixService(StorageService storage)
        {
            _storage = storage;
        }

        public ActionResult SmartFixPrinter(PrinterInfo printer, bool spoolerRunning)
        {
            var steps = new List<string>();
            bool anyFailure = false;
            bool needsAdmin = false;

            // Step 1: Ensure Print Spooler is running
            if (!spoolerRunning)
            {
                var sp = EnsureSpoolerRunning();
                steps.Add("Spooler: " + sp.Message);
                if (!sp.Success)
                {
                    anyFailure = true;
                    if (sp.NeedsElevation) needsAdmin = true;
                }
            }

            if (printer != null)
            {
                // Step 2: Unpause & Disable WorkOffline
                if (printer.IsPaused || printer.IsOffline)
                {
                    var onlineRes = ResumeAndSetOnline(printer.Name);
                    steps.Add("Holat: " + onlineRes.Message);
                    if (!onlineRes.Success) anyFailure = true;
                }

                // Step 3: Clear stuck or errored jobs
                if (printer.StuckJobCount > 0 || printer.ErrorJobCount > 0)
                {
                    var purgeRes = PurgePrinterQueue(printer.Name);
                    steps.Add("Navbat: " + purgeRes.Message);
                    if (!purgeRes.Success)
                    {
                        // Try hard reset if soft purge fails
                        var hard = HardResetSpooler();
                        steps.Add("Majburiy tozalash: " + hard.Message);
                        if (!hard.Success)
                        {
                            anyFailure = true;
                            if (hard.NeedsElevation) needsAdmin = true;
                        }
                    }
                }
            }

            if (steps.Count == 0)
            {
                string msg = "Muammo topilmadi, printer holati normal.";
                _storage.AddLog(LogLevel.Info, "Tuzatish", printer != null ? printer.Name : "-", msg);
                return ActionResult.Ok(msg);
            }

            string summary = string.Join(" | ", steps);
            _storage.AddLog(anyFailure ? LogLevel.Warning : LogLevel.Success, "Tuzatish", printer != null ? printer.Name : "-", summary);
            return anyFailure ? ActionResult.Fail(summary, needsAdmin) : ActionResult.Ok(summary);
        }

        public ActionResult ResumeAndSetOnline(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName))
                return ActionResult.Fail("Printer tanlanmagan.");

            try
            {
                // WMI Resume + WorkOffline = false
                string escaped = printerName.Replace("\\", "\\\\").Replace("'", "\\'");
                using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_Printer WHERE Name = '" + escaped + "'"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            try { mo.InvokeMethod("Resume", null); } catch { }
                            try
                            {
                                mo["WorkOffline"] = false;
                                mo.Put();
                            }
                            catch { }
                        }
                    }
                }

                // Also issue WinSpool RESUME
                var defaults = new WinSpoolInterop.PRINTER_DEFAULTS
                {
                    DesiredAccess = WinSpoolInterop.PRINTER_ALL_ACCESS
                };
                IntPtr hPrinter;
                if (WinSpoolInterop.OpenPrinter(printerName, out hPrinter, ref defaults))
                {
                    try
                    {
                        WinSpoolInterop.SetPrinter(hPrinter, 0, IntPtr.Zero, WinSpoolInterop.PRINTER_CONTROL_RESUME);
                    }
                    finally
                    {
                        WinSpoolInterop.ClosePrinter(hPrinter);
                    }
                }

                string msg = "Printer pauzadan chiqarildi va Online rejimiga o'tkazildi.";
                _storage.AddLog(LogLevel.Success, "Tuzatish", printerName, msg);
                return ActionResult.Ok(msg);
            }
            catch (Exception ex)
            {
                string msg = "Online rejimiga o'tkazib bo'lmadi: " + ex.Message;
                _storage.AddLog(LogLevel.Error, "Tuzatish", printerName, msg);
                return ActionResult.Fail(msg);
            }
        }

        public ActionResult CancelPrintJob(string printerName, int jobId)
        {
            try
            {
                var defaults = new WinSpoolInterop.PRINTER_DEFAULTS
                {
                    DesiredAccess = WinSpoolInterop.PRINTER_ALL_ACCESS
                };
                IntPtr hPrinter;
                if (!WinSpoolInterop.OpenPrinter(printerName, out hPrinter, ref defaults))
                {
                    if (!WinSpoolInterop.OpenPrinterSimple(printerName, out hPrinter, IntPtr.Zero))
                        return ActionResult.Fail("Printerni ochib bo'lmadi.");
                }

                try
                {
                    bool ok = WinSpoolInterop.SetJob(hPrinter, jobId, 0, IntPtr.Zero, WinSpoolInterop.JOB_CONTROL_DELETE);
                    if (!ok)
                        ok = WinSpoolInterop.SetJob(hPrinter, jobId, 0, IntPtr.Zero, WinSpoolInterop.JOB_CONTROL_CANCEL);

                    if (ok)
                    {
                        string msg = "Hujjat #" + jobId + " navbatdan o'chirildi.";
                        _storage.AddLog(LogLevel.Success, "Navbat", printerName, msg);
                        return ActionResult.Ok(msg);
                    }
                    return ActionResult.Fail("Hujjatni o'chirib bo'lmadi. 'Majburiy tozalash'dan foydalaning.");
                }
                finally
                {
                    WinSpoolInterop.ClosePrinter(hPrinter);
                }
            }
            catch (Exception ex)
            {
                return ActionResult.Fail("Hujjatni o'chirishda xato: " + ex.Message);
            }
        }

        public ActionResult PurgePrinterQueue(string printerName)
        {
            if (string.IsNullOrWhiteSpace(printerName))
                return ActionResult.Fail("Printer tanlanmagan.");

            try
            {
                var defaults = new WinSpoolInterop.PRINTER_DEFAULTS
                {
                    DesiredAccess = WinSpoolInterop.PRINTER_ALL_ACCESS
                };
                IntPtr hPrinter;
                if (WinSpoolInterop.OpenPrinter(printerName, out hPrinter, ref defaults))
                {
                    try
                    {
                        if (WinSpoolInterop.SetPrinter(hPrinter, 0, IntPtr.Zero, WinSpoolInterop.PRINTER_CONTROL_PURGE))
                        {
                            string msg = "Navbatdagi barcha hujjatlar tozalandi.";
                            _storage.AddLog(LogLevel.Success, "Navbat", printerName, msg);
                            return ActionResult.Ok(msg);
                        }
                    }
                    finally
                    {
                        WinSpoolInterop.ClosePrinter(hPrinter);
                    }
                }

                // Fallback WMI CancelAllJobs
                string escaped = printerName.Replace("\\", "\\\\").Replace("'", "\\'");
                using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_Printer WHERE Name = '" + escaped + "'"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            mo.InvokeMethod("CancelAllJobs", null);
                        }
                    }
                }

                string okMsg = "Navbat tozalandi (WMI).";
                _storage.AddLog(LogLevel.Success, "Navbat", printerName, okMsg);
                return ActionResult.Ok(okMsg);
            }
            catch (Exception ex)
            {
                string err = "Navbatni oddiy tozalab bo'lmadi: " + ex.Message;
                _storage.AddLog(LogLevel.Warning, "Navbat", printerName, err);
                return ActionResult.Fail(err);
            }
        }

        public ActionResult EnsureSpoolerRunning()
        {
            if (!WinSpoolInterop.IsAdministrator())
            {
                string elevErr;
                if (WinSpoolInterop.RunSelfElevated("--elevated-action start-spooler", out elevErr))
                {
                    _storage.AddLog(LogLevel.Success, "Spooler", "-", "Print Spooler xizmati admin huquqi bilan ishga tushirildi.");
                    return ActionResult.Ok("Print Spooler xizmati ishga tushirildi.");
                }
                return ActionResult.Fail(elevErr ?? "Spoolerni ishga tushirish uchun Administrator ruxsati kerak.", true);
            }

            return StartSpoolerDirect();
        }

        public ActionResult HardResetSpooler()
        {
            if (!WinSpoolInterop.IsAdministrator())
            {
                string elevErr;
                if (WinSpoolInterop.RunSelfElevated("--elevated-action hard-reset-spooler", out elevErr))
                {
                    string msg = "Print Spooler qayta ishga tushirildi va spool\\PRINTERS fayllari majburan tozalandi.";
                    _storage.AddLog(LogLevel.Success, "Spooler", "-", msg);
                    return ActionResult.Ok(msg);
                }
                return ActionResult.Fail(elevErr ?? "Majburiy tozalash uchun Administrator ruxsati kerak.", true);
            }

            var res = HardResetSpoolerDirect();
            _storage.AddLog(res.Success ? LogLevel.Success : LogLevel.Error, "Spooler", "-", res.Message);
            return res;
        }

        public static ActionResult StartSpoolerDirect()
        {
            try
            {
                using (var sc = new ServiceController("Spooler"))
                {
                    if (sc.Status != ServiceControllerStatus.Running)
                    {
                        sc.Start();
                        sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
                    }
                }
                return ActionResult.Ok("Print Spooler xizmati ishlamoqda.");
            }
            catch (Exception ex)
            {
                return ActionResult.Fail("Print Spooler ishga tushmadi: " + ex.Message);
            }
        }

        public static ActionResult HardResetSpoolerDirect()
        {
            int deletedFiles = 0;
            try
            {
                using (var sc = new ServiceController("Spooler"))
                {
                    if (sc.Status != ServiceControllerStatus.Stopped && sc.Status != ServiceControllerStatus.StopPending)
                    {
                        sc.Stop();
                    }
                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                }

                Thread.Sleep(400);

                string spoolDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"spool\PRINTERS");
                if (Directory.Exists(spoolDir))
                {
                    foreach (string file in Directory.GetFiles(spoolDir))
                    {
                        try
                        {
                            File.Delete(file);
                            deletedFiles++;
                        }
                        catch { }
                    }
                }

                using (var sc = new ServiceController("Spooler"))
                {
                    sc.Start();
                    sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
                }

                return ActionResult.Ok(string.Format("Print Spooler qayta ishga tushirildi ({0} ta qotib qolgan fayl o'chirildi).", deletedFiles));
            }
            catch (Exception ex)
            {
                // Make sure we attempt to restart Spooler even if deletion threw
                try { StartSpoolerDirect(); } catch { }
                return ActionResult.Fail("Spoolerni qayta ishga tushirishda xatolik: " + ex.Message);
            }
        }

        public ActionResult OpenPrinterPreferences(string printerName)
        {
            try
            {
                Process.Start("rundll32.exe", "printui.dll,PrintUIEntry /e /n \"" + printerName + "\"");
                return ActionResult.Ok("Drayver sozlamalari ochildi.");
            }
            catch (Exception ex)
            {
                return ActionResult.Fail("Sozlamalarni ochib bo'lmadi: " + ex.Message);
            }
        }

        public ActionResult OpenPrinterProperties(string printerName)
        {
            try
            {
                Process.Start("rundll32.exe", "printui.dll,PrintUIEntry /p /n \"" + printerName + "\"");
                return ActionResult.Ok("Printer xususiyatlari ochildi.");
            }
            catch (Exception ex)
            {
                return ActionResult.Fail("Xususiyatlarni ochib bo'lmadi: " + ex.Message);
            }
        }

        public string RunFullDiagnostics(PrinterInfo printer, bool spoolerRunning)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TIZIM VA PRINTER DIAGNOSTIKASI ===");
            sb.AppendLine("Sana/Vaqt: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Admin huquqi: " + (WinSpoolInterop.IsAdministrator() ? "HA (To'liq boshqaruv faol)" : "YO'Q (Spooler uchun UAC so'raladi)"));
            sb.AppendLine("Print Spooler: " + (spoolerRunning ? "OK (Ishlamoqda)" : "XATO (To'xtagan!)"));
            sb.AppendLine();

            if (printer != null)
            {
                sb.AppendLine("Tanlangan printer: " + printer.Name);
                sb.AppendLine("Brend / Turi: " + printer.BrandLabel + "  |  Ulanish: " + printer.ConnectionLabel);
                sb.AppendLine("Drayver: " + printer.DriverName);
                sb.AppendLine("Port: " + printer.PortName);
                sb.AppendLine("Holat: " + printer.StatusSummary);
                sb.AppendLine("Navbatdagi hujjatlar: " + printer.JobCount + " (Xatoli: " + printer.ErrorJobCount + ", Qotib qolgan: " + printer.StuckJobCount + ")");

                if (printer.IsEpson && printer.IsV4ClassDriver)
                {
                    sb.AppendLine();
                    sb.AppendLine("[ESLATMA - EPSON V4 DRAYVER]");
                    sb.AppendLine("Kompyuterda Microsoft 'Epson ESC/P-R V4 Class Driver' o'rnatilgan.");
                    sb.AppendLine("PrinterGuard golovka chistkasini to'g'ridan-to'g'ri USB kanali orqali yuboradi.");
                }
                else if (printer.IsNetwork)
                {
                    sb.AppendLine();
                    sb.AppendLine("[TARMOQ PRINTERI]");
                    sb.AppendLine("Wi-Fi / LAN aloqasi va siyoh/toner darajasini 'Tarmoq va Xatolar' bo'limidan Ping/SNMP orqali tekshirishingiz mumkin.");
                }
            }
            else
            {
                sb.AppendLine("Faol printer topilmadi.");
            }

            sb.AppendLine();
            var usbPaths = WinSpoolInterop.EnumerateUsbPrintDevicePaths();
            sb.AppendLine("Topilgan USB printer interfeyslari: " + usbPaths.Count);
            foreach (string path in usbPaths)
            {
                bool epsonUsb = path.IndexOf("vid_04b8", StringComparison.OrdinalIgnoreCase) >= 0;
                sb.AppendLine("  - " + (epsonUsb ? "[EPSON USB] " : "[USB] ") + path);
            }

            string spoolDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"spool\PRINTERS");
            try
            {
                int files = Directory.Exists(spoolDir) ? Directory.GetFiles(spoolDir).Length : 0;
                sb.AppendLine("Spool papkasidagi vaqtinchalik fayllar: " + files);
            }
            catch
            {
                sb.AppendLine("Spool papkasini o'qish uchun Administrator huquqi kerak.");
            }

            return sb.ToString();
        }
    }
}
