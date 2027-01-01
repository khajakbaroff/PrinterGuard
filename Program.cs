using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using PrinterGuard.Models;
using PrinterGuard.Services;
using PrinterGuard.UI;

namespace PrinterGuard
{
    static class Program
    {
        private static Mutex _singleInstanceMutex;

        [STAThread]
        static int Main(string[] args)
        {
            // Handle short-lived elevated helper commands (when user runs standard and clicks an Admin button)
            if (args != null && args.Length >= 2 && args[0].Equals("--elevated-action", StringComparison.OrdinalIgnoreCase))
            {
                return RunElevatedAction(args[1]);
            }

            // Headless smoke-test mode for automated verification
            if (args != null && args.Any(a => a.Equals("--smoke-test", StringComparison.OrdinalIgnoreCase)))
            {
                return RunSmokeTest();
            }

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "Local\\PrinterGuard_SingleInstance_v1", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show(
                    "PrinterGuard allaqachon ishlamoqda.\nUni soat yonidagi (System Tray) ikonkadan ochishingiz mumkin.",
                    "PrinterGuard",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return 0;
            }

            bool startMinimized = args != null && args.Any(a =>
                a.Equals("--minimized", StringComparison.OrdinalIgnoreCase) ||
                a.Equals("--tray", StringComparison.OrdinalIgnoreCase));

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            var storage = new StorageService();
            Application.ThreadException += (s, e) =>
            {
                storage.AddLog(LogLevel.Error, "Ilova", "-", "Kutilmagan xato: " + e.Exception.Message);
            };

            try
            {
                using (var form = new MainForm(storage, startMinimized))
                {
                    Application.Run(form);
                }
            }
            finally
            {
                try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                _singleInstanceMutex.Dispose();
            }

            return 0;
        }

        private static int RunElevatedAction(string action)
        {
            ActionResult res;
            switch (action.ToLowerInvariant())
            {
                case "start-spooler":
                    res = PrinterFixService.StartSpoolerDirect();
                    break;
                case "hard-reset-spooler":
                    res = PrinterFixService.HardResetSpoolerDirect();
                    break;
                case "enable-autostart":
                    res = TaskSchedulerService.EnableAutoStartDirect();
                    break;
                case "disable-autostart":
                    res = TaskSchedulerService.DisableAutoStartDirect();
                    break;
                case "fix-network-print":
                    res = NetworkAndSnmpService.FixSharedNetworkPrinterErrorsDirect();
                    break;
                default:
                    res = ActionResult.Fail("Noma'lum buyruq: " + action);
                    break;
            }
            return res.Success ? 0 : 1;
        }

        private static int RunSmokeTest()
        {
            try
            {
                var storage = new StorageService();
                var monitor = new PrinterMonitorService(storage);
                var snapshot = monitor.Poll();
                var usbPaths = WinSpoolInterop.EnumerateUsbPrintDevicePaths();
                var kbCount = BrandDiagnosticsService.Search("Barchasi", "").Count;

                // Verify UI instantiation & both Dark and Light theme rendering without blocking
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var form = new MainForm(storage, true))
                {
                    IntPtr h = form.Handle;
                    if (h == IntPtr.Zero) return 2;
                }

                Console.WriteLine("SMOKE_OK|Version=" + UpdateAndPromoService.CurrentVersion
                    + "|Spooler=" + snapshot.SpoolerRunning
                    + "|Printers=" + snapshot.Printers.Count
                    + "|Jobs=" + snapshot.Jobs.Count
                    + "|UsbPrint=" + usbPaths.Count
                    + "|KbItems=" + kbCount
                    + "|Admin=" + WinSpoolInterop.IsAdministrator());
                foreach (var p in snapshot.Printers)
                {
                    Console.WriteLine("PRINTER|" + p.Name + "|" + p.BrandLabel + "|" + p.ConnectionLabel + "|Status=" + p.StatusSummary);
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("SMOKE_FAIL|" + ex);
                return 1;
            }
        }
    }
}
