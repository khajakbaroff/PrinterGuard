using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using PrinterGuard.Models;

namespace PrinterGuard.Services
{
    public static class TaskSchedulerService
    {
        public const string TaskName = "PrinterGuard_AutoStart";

        public static bool IsAutoStartEnabled()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = "/Query /TN \"" + TaskName + "\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit(5000);
                    return p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static ActionResult EnableAutoStartAdmin()
        {
            if (!WinSpoolInterop.IsAdministrator())
            {
                string err;
                if (WinSpoolInterop.RunSelfElevated("--elevated-action enable-autostart", out err))
                    return ActionResult.Ok("Windows Task Scheduler orqali doimiy Admin avto-zapusk yoqildi.");
                return ActionResult.Fail(err ?? "Task Scheduler yaratish uchun Administrator ruxsati kerak.", true);
            }

            return EnableAutoStartDirect();
        }

        public static ActionResult DisableAutoStartAdmin()
        {
            if (!WinSpoolInterop.IsAdministrator())
            {
                string err;
                if (WinSpoolInterop.RunSelfElevated("--elevated-action disable-autostart", out err))
                    return ActionResult.Ok("Avto-zapusk o'chirildi.");
                return ActionResult.Fail(err ?? "Task Scheduler o'chirish uchun Administrator ruxsati kerak.", true);
            }

            return DisableAutoStartDirect();
        }

        public static ActionResult EnableAutoStartDirect()
        {
            string xmlPath = Path.Combine(Path.GetTempPath(), "PrinterGuard_Task_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string workDir = Path.GetDirectoryName(exePath);
                string userId = Environment.UserDomainName + "\\" + Environment.UserName;

                string xml =
@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo>
    <Description>PrinterGuard doimiy printer nazorati va xatoliklarni tuzatish dasturi (Admin huquqi bilan)</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>" + SecurityElement.Escape(userId) + @"</UserId>
      <Delay>PT5S</Delay>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>" + SecurityElement.Escape(userId) + @"</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>" + SecurityElement.Escape(exePath) + @"</Command>
      <Arguments>--minimized</Arguments>
      <WorkingDirectory>" + SecurityElement.Escape(workDir) + @"</WorkingDirectory>
    </Exec>
  </Actions>
</Task>";

                File.WriteAllText(xmlPath, xml, Encoding.Unicode);

                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = "/Create /TN \"" + TaskName + "\" /XML \"" + xmlPath + "\" /F",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using (var p = Process.Start(psi))
                {
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit(10000);
                    if (p.ExitCode == 0)
                        return ActionResult.Ok("Windows bilan Administrator huquqida avtomatik yonish yoqildi (UAC so'ramaydi).");
                    return ActionResult.Fail("Task Scheduler xatosi: " + stderr.Trim());
                }
            }
            catch (Exception ex)
            {
                return ActionResult.Fail("Avto-zapusk o'rnatishda xatolik: " + ex.Message);
            }
            finally
            {
                try { if (File.Exists(xmlPath)) File.Delete(xmlPath); } catch { }
            }
        }

        public static ActionResult DisableAutoStartDirect()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = "/Delete /TN \"" + TaskName + "\" /F",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                {
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit(10000);
                    if (p.ExitCode == 0 || stderr.IndexOf("cannot find", StringComparison.OrdinalIgnoreCase) >= 0)
                        return ActionResult.Ok("Windows avto-zapusk o'chirildi.");
                    return ActionResult.Fail("O'chirishda xato: " + stderr.Trim());
                }
            }
            catch (Exception ex)
            {
                return ActionResult.Fail("Avto-zapusk o'chirishda xato: " + ex.Message);
            }
        }

        public static ActionResult CreateDesktopShortcut()
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string workDir = Path.GetDirectoryName(exePath);
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string shortcutPath = Path.Combine(desktop, "PrinterGuard.lnk");

                // Create .lnk via Windows Script Host COM dynamically (zero extra DLL dependencies)
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                dynamic shell = Activator.CreateInstance(shellType);
                dynamic shortcut = shell.CreateShortcut(shortcutPath);
                shortcut.TargetPath = exePath;
                shortcut.WorkingDirectory = workDir;
                shortcut.Description = "PrinterGuard — Printer nazorati, chistka va tuzatish";
                shortcut.Save();

                return ActionResult.Ok("Ish stoliga (Desktop) PrinterGuard yorlig'i yaratildi.");
            }
            catch (Exception ex)
            {
                return ActionResult.Fail("Yorliq yaratishda xatolik: " + ex.Message);
            }
        }
    }
}
