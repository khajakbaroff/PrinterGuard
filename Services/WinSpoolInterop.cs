using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace PrinterGuard.Services
{
    public static class WinSpoolInterop
    {
        public const int PRINTER_ACCESS_ADMINISTER = 0x00000004;
        public const int PRINTER_ACCESS_USE = 0x00000008;
        public const int STANDARD_RIGHTS_REQUIRED = 0x000F0000;
        public const int PRINTER_ALL_ACCESS = STANDARD_RIGHTS_REQUIRED | PRINTER_ACCESS_ADMINISTER | PRINTER_ACCESS_USE;

        public const int PRINTER_CONTROL_PAUSE = 1;
        public const int PRINTER_CONTROL_RESUME = 2;
        public const int PRINTER_CONTROL_PURGE = 3;

        public const int JOB_CONTROL_PAUSE = 1;
        public const int JOB_CONTROL_RESUME = 2;
        public const int JOB_CONTROL_CANCEL = 3;
        public const int JOB_CONTROL_RESTART = 4;
        public const int JOB_CONTROL_DELETE = 5;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DOC_INFO_1
        {
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pDocName;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pOutputFile;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pDataType;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PRINTER_DEFAULTS
        {
            public IntPtr pDatatype;
            public IntPtr pDevMode;
            public int DesiredAccess;
        }

        [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool OpenPrinter(string szPrinter, out IntPtr hPrinter, ref PRINTER_DEFAULTS pd);

        [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool OpenPrinterSimple(string szPrinter, out IntPtr hPrinter, IntPtr pd);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool ClosePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern int StartDocPrinter(IntPtr hPrinter, int level, ref DOC_INFO_1 di);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool EndDocPrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool StartPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool EndPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool WritePrinter(IntPtr hPrinter, byte[] pBytes, int dwCount, out int dwWritten);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool SetPrinter(IntPtr hPrinter, int level, IntPtr pPrinter, int command);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool SetJob(IntPtr hPrinter, int jobId, int level, IntPtr pJob, int command);

        // SetupAPI for direct USBPRINT interface discovery (bypasses Windows V4 Class Driver RAW restrictions)
        private static readonly Guid GUID_DEVINTERFACE_USBPRINT = new Guid("28d78fad-5a12-11d1-ae5b-0000f803a8c2");
        private const int DIGCF_PRESENT = 0x00000002;
        private const int DIGCF_DEVICEINTERFACE = 0x00000010;

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(
            ref Guid ClassGuid,
            IntPtr Enumerator,
            IntPtr hwndParent,
            int Flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(
            IntPtr DeviceInfoSet,
            IntPtr DeviceInfoData,
            ref Guid InterfaceClassGuid,
            int MemberIndex,
            ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(
            IntPtr DeviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData,
            IntPtr DeviceInterfaceDetailData,
            int DeviceInterfaceDetailDataSize,
            out int RequiredSize,
            IntPtr DeviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        private const uint GENERIC_WRITE = 0x40000000;
        private const uint GENERIC_READ = 0x80000000;
        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            SafeFileHandle hFile,
            byte[] lpBuffer,
            int nNumberOfBytesToWrite,
            out int lpNumberOfBytesWritten,
            IntPtr lpOverlapped);

        public static List<string> EnumerateUsbPrintDevicePaths()
        {
            var results = new List<string>();
            Guid guid = GUID_DEVINTERFACE_USBPRINT;
            IntPtr hDevInfo = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (hDevInfo == IntPtr.Zero || hDevInfo == new IntPtr(-1))
                return results;

            try
            {
                int index = 0;
                while (true)
                {
                    var ifaceData = new SP_DEVICE_INTERFACE_DATA();
                    ifaceData.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                    if (!SetupDiEnumDeviceInterfaces(hDevInfo, IntPtr.Zero, ref guid, index, ref ifaceData))
                        break;

                    index++;
                    int requiredSize = 0;
                    SetupDiGetDeviceInterfaceDetail(hDevInfo, ref ifaceData, IntPtr.Zero, 0, out requiredSize, IntPtr.Zero);
                    if (requiredSize <= 0) continue;

                    IntPtr detailBuffer = Marshal.AllocHGlobal(requiredSize);
                    try
                    {
                        // cbSize for SP_DEVICE_INTERFACE_DETAIL_DATA_W is 8 on 64-bit, 6 on 32-bit
                        int cbSize = IntPtr.Size == 8 ? 8 : 6;
                        Marshal.WriteInt32(detailBuffer, cbSize);

                        if (SetupDiGetDeviceInterfaceDetail(hDevInfo, ref ifaceData, detailBuffer, requiredSize, out requiredSize, IntPtr.Zero))
                        {
                            IntPtr pathPtr = new IntPtr(detailBuffer.ToInt64() + 4);
                            string devicePath = Marshal.PtrToStringUni(pathPtr);
                            if (!string.IsNullOrEmpty(devicePath))
                                results.Add(devicePath);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detailBuffer);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(hDevInfo);
            }

            return results;
        }

        public static bool TryWriteDirectUsb(string devicePath, byte[] payload, out string error)
        {
            error = null;
            try
            {
                using (SafeFileHandle handle = CreateFile(
                    devicePath,
                    GENERIC_WRITE | GENERIC_READ,
                    FILE_SHARE_READ | FILE_SHARE_WRITE,
                    IntPtr.Zero,
                    OPEN_EXISTING,
                    0,
                    IntPtr.Zero))
                {
                    if (handle.IsInvalid)
                    {
                        // Retry write-only if read share fails
                        using (SafeFileHandle writeOnly = CreateFile(
                            devicePath,
                            GENERIC_WRITE,
                            FILE_SHARE_READ | FILE_SHARE_WRITE,
                            IntPtr.Zero,
                            OPEN_EXISTING,
                            0,
                            IntPtr.Zero))
                        {
                            if (writeOnly.IsInvalid)
                            {
                                error = "USB portga ulanib bo'lmadi (Win32 xato: " + Marshal.GetLastWin32Error() + "). Printer yoqilganini va band emasligini tekshiring.";
                                return false;
                            }
                            int written2;
                            if (!WriteFile(writeOnly, payload, payload.Length, out written2, IntPtr.Zero))
                            {
                                error = "USB orqali buyruq yozib bo'lmadi (Win32 xato: " + Marshal.GetLastWin32Error() + ").";
                                return false;
                            }
                            return written2 == payload.Length;
                        }
                    }

                    int written;
                    if (!WriteFile(handle, payload, payload.Length, out written, IntPtr.Zero))
                    {
                        error = "USB orqali buyruq yozib bo'lmadi (Win32 xato: " + Marshal.GetLastWin32Error() + ").";
                        return false;
                    }
                    return written == payload.Length;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool TrySendRawToSpooler(string printerName, string docName, byte[] payload, string dataType, out int win32Error)
        {
            win32Error = 0;
            IntPtr hPrinter;
            if (!OpenPrinterSimple(printerName, out hPrinter, IntPtr.Zero))
            {
                win32Error = Marshal.GetLastWin32Error();
                return false;
            }

            try
            {
                var di = new DOC_INFO_1
                {
                    pDocName = docName,
                    pOutputFile = null,
                    pDataType = dataType
                };

                int jobId = StartDocPrinter(hPrinter, 1, ref di);
                if (jobId == 0)
                {
                    win32Error = Marshal.GetLastWin32Error();
                    return false;
                }

                try
                {
                    if (!StartPagePrinter(hPrinter))
                    {
                        win32Error = Marshal.GetLastWin32Error();
                        return false;
                    }

                    try
                    {
                        int written;
                        if (!WritePrinter(hPrinter, payload, payload.Length, out written))
                        {
                            win32Error = Marshal.GetLastWin32Error();
                            return false;
                        }
                        return written == payload.Length;
                    }
                    finally
                    {
                        EndPagePrinter(hPrinter);
                    }
                }
                finally
                {
                    EndDocPrinter(hPrinter);
                }
            }
            finally
            {
                ClosePrinter(hPrinter);
            }
        }

        public static bool IsAdministrator()
        {
            try
            {
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool RunSelfElevated(string arguments, out string error)
        {
            error = null;
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = arguments,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                using (var proc = Process.Start(psi))
                {
                    if (proc != null)
                    {
                        proc.WaitForExit(30000);
                        return proc.ExitCode == 0;
                    }
                }
                return false;
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223)
                    error = "Administrator ruxsati foydalanuvchi tomonidan bekor qilindi.";
                else
                    error = "Admin rejimida ishga tushirishda xatolik: " + ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
