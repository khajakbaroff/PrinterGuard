using System;
using System.Collections.Generic;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using PrinterGuard.Models;

namespace PrinterGuard.Services
{
    public class NetworkAndSnmpService
    {
        private readonly StorageService _storage;

        public NetworkAndSnmpService(StorageService storage)
        {
            _storage = storage;
        }

        public string ResolvePrinterIp(PrinterInfo printer)
        {
            if (printer == null || string.IsNullOrWhiteSpace(printer.PortName)) return null;
            string port = printer.PortName.Trim();

            var ipMatch = Regex.Match(port, @"\b(\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3})\b");
            if (ipMatch.Success) return ipMatch.Groups[1].Value;

            // Lookup via WMI Win32_TCPIPPrinterPort
            try
            {
                string escaped = port.Replace("\\", "\\\\").Replace("'", "\\'");
                using (var searcher = new ManagementObjectSearcher("SELECT HostAddress FROM Win32_TCPIPPrinterPort WHERE Name = '" + escaped + "'"))
                using (var res = searcher.Get())
                {
                    foreach (ManagementObject mo in res)
                    {
                        using (mo)
                        {
                            object ha = mo["HostAddress"];
                            if (ha != null && !string.IsNullOrWhiteSpace(ha.ToString()))
                                return ha.ToString().Trim();
                        }
                    }
                }
            }
            catch { }

            // Check shared UNC path \\HOST\Share -> resolve host IP
            if (port.StartsWith("\\\\"))
            {
                string[] parts = port.TrimStart('\\').Split('\\');
                if (parts.Length > 0 && !string.IsNullOrWhiteSpace(parts[0]))
                    return parts[0];
            }

            return null;
        }

        public NetworkCheckResult CheckNetworkPrinter(PrinterInfo printer, string manualIpOrHost = null)
        {
            var result = new NetworkCheckResult();
            string target = !string.IsNullOrWhiteSpace(manualIpOrHost)
                ? manualIpOrHost.Trim()
                : ResolvePrinterIp(printer);

            if (string.IsNullOrWhiteSpace(target))
            {
                result.Summary = "Tarmoq IP manzili aniqlanmadi (bu printer USB orqali ulangan bo'lishi mumkin). Yuqoridagi katakka IP manzilni qo'lda kiritib tekshirishingiz mumkin.";
                return result;
            }

            result.TargetIp = target;

            // 1. ICMP Ping
            try
            {
                using (var ping = new Ping())
                {
                    var reply = ping.Send(target, 1500);
                    if (reply != null && reply.Status == IPStatus.Success)
                    {
                        result.PingSuccess = true;
                        result.PingMs = reply.RoundtripTime;
                    }
                }
            }
            catch { }

            // 2. Port probes (9100 RAW, 631 IPP, 515 LPR)
            result.Port9100Open = TestTcpPort(target, 9100, 900);
            result.Port631Open = TestTcpPort(target, 631, 900);
            result.Port515Open = TestTcpPort(target, 515, 900);

            // 3. SNMPv1 Printer-MIB query (supplies & total page counter)
            IPAddress ipObj;
            if (!IPAddress.TryParse(target, out ipObj))
            {
                try
                {
                    var addrs = Dns.GetHostAddresses(target);
                    foreach (var a in addrs)
                    {
                        if (a.AddressFamily == AddressFamily.InterNetwork) { ipObj = a; break; }
                    }
                }
                catch { }
            }

            if (ipObj != null)
            {
                QuerySnmpPrinterMib(ipObj, result);
            }

            var sb = new StringBuilder();
            sb.AppendFormat("Manzil: {0} | Ping: {1} | Portlar: 9100={2}, 631(IPP)={3}, 515(LPR)={4}",
                target,
                result.PingSuccess ? (result.PingMs + " ms (OK)") : "Javob yo'q",
                result.Port9100Open ? "Ochiq" : "Yopiq",
                result.Port631Open ? "Ochiq" : "Yopiq",
                result.Port515Open ? "Ochiq" : "Yopiq");

            if (result.SnmpAvailable)
            {
                sb.AppendLine();
                sb.Append("SNMP ma'lumotlari olindi");
                if (result.HardwarePageCount >= 0)
                    sb.AppendFormat(" | Jami chop etilgan sahifa: {0:N0}", result.HardwarePageCount);
                if (result.Supplies.Count > 0)
                    sb.AppendFormat(" | Sarflanadigan moddalar: {0} ta topildi", result.Supplies.Count);
            }

            result.Summary = sb.ToString();
            _storage.AddLog(
                result.PingSuccess ? LogLevel.Info : LogLevel.Warning,
                "Tarmoq",
                printer != null ? printer.Name : target,
                result.Summary.Replace(Environment.NewLine, " "));
            return result;
        }

        private static bool TestTcpPort(string host, int port, int timeoutMs)
        {
            try
            {
                using (var client = new TcpClient())
                {
                    var iar = client.BeginConnect(host, port, null, null);
                    bool ok = iar.AsyncWaitHandle.WaitOne(timeoutMs, false);
                    if (!ok) return false;
                    client.EndConnect(iar);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        // Minimal, zero-dependency SNMPv1 GET implementation for RFC 3805 Printer-MIB
        private static void QuerySnmpPrinterMib(IPAddress ip, NetworkCheckResult result)
        {
            try
            {
                // Total life marker count: 1.3.6.1.2.1.43.10.2.1.4.1.1
                object lifeCount = SnmpGet(ip, "public", new[] { 1, 3, 6, 1, 2, 1, 43, 10, 2, 1, 4, 1, 1 });
                if (lifeCount is int)
                {
                    result.SnmpAvailable = true;
                    result.HardwarePageCount = (int)lifeCount;
                }

                // Supply slots 1..8:
                // Description: 1.3.6.1.2.1.43.11.1.1.6.1.<i>
                // MaxCapacity: 1.3.6.1.2.1.43.11.1.1.8.1.<i>
                // Level:       1.3.6.1.2.1.43.11.1.1.9.1.<i>
                for (int i = 1; i <= 8; i++)
                {
                    object descObj = SnmpGet(ip, "public", new[] { 1, 3, 6, 1, 2, 1, 43, 11, 1, 1, 6, 1, i });
                    string desc = descObj as string;
                    if (string.IsNullOrWhiteSpace(desc))
                    {
                        if (i > 4) break;
                        continue;
                    }

                    result.SnmpAvailable = true;
                    object maxObj = SnmpGet(ip, "public", new[] { 1, 3, 6, 1, 2, 1, 43, 11, 1, 1, 8, 1, i });
                    object curObj = SnmpGet(ip, "public", new[] { 1, 3, 6, 1, 2, 1, 43, 11, 1, 1, 9, 1, i });

                    int maxCap = maxObj is int ? (int)maxObj : -1;
                    int curVal = curObj is int ? (int)curObj : -1;

                    int pct = -1;
                    if (maxCap > 0 && curVal >= 0)
                        pct = Math.Max(0, Math.Min(100, (int)Math.Round(curVal * 100.0 / maxCap)));
                    else if (curVal == -3) // SNMP Printer-MIB -3 = "some remaining"
                        pct = 50;

                    result.Supplies.Add(new SupplyLevelInfo
                    {
                        Name = desc.Trim(),
                        Percent = pct,
                        ColorHint = DetectSupplyColor(desc)
                    });
                }
            }
            catch { }
        }

        private static string DetectSupplyColor(string desc)
        {
            string u = (desc ?? "").ToUpperInvariant();
            if (u.Contains("CYAN")) return "Cyan";
            if (u.Contains("MAGENTA")) return "Magenta";
            if (u.Contains("YELLOW")) return "Yellow";
            if (u.Contains("BLACK") || u.Contains("TONER") || u.Contains("DRUM")) return "Black";
            return "Gray";
        }

        private static object SnmpGet(IPAddress ip, string community, int[] oid)
        {
            try
            {
                byte[] pkt = BuildSnmpV1GetPacket(community, oid, 1001);
                using (var udp = new UdpClient())
                {
                    udp.Client.SendTimeout = 800;
                    udp.Client.ReceiveTimeout = 800;
                    var ep = new IPEndPoint(ip, 161);
                    udp.Send(pkt, pkt.Length, ep);
                    var remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] resp = udp.Receive(ref remote);
                    return ParseSnmpV1ResponseValue(resp);
                }
            }
            catch
            {
                return null;
            }
        }

        private static byte[] BuildSnmpV1GetPacket(string community, int[] oid, int requestId)
        {
            byte[] oidBytes = EncodeOid(oid);
            byte[] varBind = WrapSequence(Concat(
                WrapTag(0x06, oidBytes),
                new byte[] { 0x05, 0x00 } // NULL
            ));
            byte[] varBindList = WrapSequence(varBind);

            byte[] reqId = WrapTag(0x02, EncodeInt(requestId));
            byte[] errStat = WrapTag(0x02, new byte[] { 0x00 });
            byte[] errIdx = WrapTag(0x02, new byte[] { 0x00 });
            byte[] pdu = WrapTag(0xA0, Concat(reqId, errStat, errIdx, varBindList));

            byte[] version = WrapTag(0x02, new byte[] { 0x00 }); // v1
            byte[] comm = WrapTag(0x04, Encoding.ASCII.GetBytes(community));
            return WrapSequence(Concat(version, comm, pdu));
        }

        private static object ParseSnmpV1ResponseValue(byte[] data)
        {
            if (data == null || data.Length < 15) return null;
            int idx = 0;
            if (data[idx++] != 0x30) return null;
            ReadLen(data, ref idx);

            // version
            if (data[idx++] != 0x02) return null;
            int vLen = ReadLen(data, ref idx);
            idx += vLen;

            // community
            if (data[idx++] != 0x04) return null;
            int cLen = ReadLen(data, ref idx);
            idx += cLen;

            // GetResponse PDU 0xA2
            if (data[idx++] != 0xA2) return null;
            ReadLen(data, ref idx);

            // request-id
            if (data[idx++] != 0x02) return null;
            idx += ReadLen(data, ref idx);

            // error-status
            if (data[idx++] != 0x02) return null;
            int esLen = ReadLen(data, ref idx);
            int errStatus = esLen == 1 ? data[idx] : 0;
            idx += esLen;
            if (errStatus != 0) return null;

            // error-index
            if (data[idx++] != 0x02) return null;
            idx += ReadLen(data, ref idx);

            // VarBindList
            if (data[idx++] != 0x30) return null;
            ReadLen(data, ref idx);
            // VarBind
            if (data[idx++] != 0x30) return null;
            ReadLen(data, ref idx);
            // OID
            if (data[idx++] != 0x06) return null;
            idx += ReadLen(data, ref idx);

            // Value tag
            byte tag = data[idx++];
            int valLen = ReadLen(data, ref idx);
            if (idx + valLen > data.Length) return null;

            if (tag == 0x02 || tag == 0x41 || tag == 0x42) // INTEGER, Counter32, Gauge32
            {
                if (valLen == 0) return 0;
                int val = (data[idx] & 0x80) != 0 && tag == 0x02 ? -1 : 0;
                for (int i = 0; i < valLen; i++)
                    val = (val << 8) | data[idx + i];
                return val;
            }
            if (tag == 0x04) // OCTET STRING
            {
                return Encoding.UTF8.GetString(data, idx, valLen);
            }
            return null;
        }

        private static byte[] EncodeOid(int[] oid)
        {
            var list = new List<byte>();
            list.Add((byte)(oid[0] * 40 + oid[1]));
            for (int i = 2; i < oid.Length; i++)
            {
                int val = oid[i];
                if (val < 128)
                {
                    list.Add((byte)val);
                }
                else
                {
                    var stack = new Stack<byte>();
                    stack.Push((byte)(val & 0x7F));
                    val >>= 7;
                    while (val > 0)
                    {
                        stack.Push((byte)((val & 0x7F) | 0x80));
                        val >>= 7;
                    }
                    while (stack.Count > 0) list.Add(stack.Pop());
                }
            }
            return list.ToArray();
        }

        private static byte[] EncodeInt(int val)
        {
            var bytes = new List<byte>();
            while (val > 0)
            {
                bytes.Insert(0, (byte)(val & 0xFF));
                val >>= 8;
            }
            if (bytes.Count == 0) bytes.Add(0);
            if ((bytes[0] & 0x80) != 0) bytes.Insert(0, 0);
            return bytes.ToArray();
        }

        private static int ReadLen(byte[] data, ref int idx)
        {
            int len = data[idx++];
            if ((len & 0x80) == 0) return len;
            int count = len & 0x7F;
            int total = 0;
            for (int i = 0; i < count; i++)
                total = (total << 8) | data[idx++];
            return total;
        }

        private static byte[] WrapSequence(byte[] inner) { return WrapTag(0x30, inner); }

        private static byte[] WrapTag(byte tag, byte[] inner)
        {
            var res = new List<byte> { tag };
            if (inner.Length < 128)
            {
                res.Add((byte)inner.Length);
            }
            else
            {
                byte[] lenBytes = EncodeInt(inner.Length);
                if (lenBytes.Length > 1 && lenBytes[0] == 0)
                {
                    var trimmed = new byte[lenBytes.Length - 1];
                    Array.Copy(lenBytes, 1, trimmed, 0, trimmed.Length);
                    lenBytes = trimmed;
                }
                res.Add((byte)(0x80 | lenBytes.Length));
                res.AddRange(lenBytes);
            }
            res.AddRange(inner);
            return res.ToArray();
        }

        private static byte[] Concat(params byte[][] arrays)
        {
            int total = 0;
            foreach (var a in arrays) total += a.Length;
            var res = new byte[total];
            int pos = 0;
            foreach (var a in arrays)
            {
                Array.Copy(a, 0, res, pos, a.Length);
                pos += a.Length;
            }
            return res;
        }

        // Fix Windows 10/11 shared network printer errors (0x0000011b, 0x00000709)
        public ActionResult FixSharedNetworkPrinterErrors()
        {
            if (!WinSpoolInterop.IsAdministrator())
            {
                string err;
                if (WinSpoolInterop.RunSelfElevated("--elevated-action fix-network-print", out err))
                {
                    string msg = "Tarmoq printeri xatoliklari (0x0000011b / 0x00000709) sozlamalari qo'llandi va Spooler qayta yoqildi.";
                    _storage.AddLog(LogLevel.Success, "Tarmoq", "-", msg);
                    return ActionResult.Ok(msg);
                }
                return ActionResult.Fail(err ?? "Tarmoq printeri tuzatishi uchun Administrator ruxsati kerak.", true);
            }

            var res = FixSharedNetworkPrinterErrorsDirect();
            _storage.AddLog(res.Success ? LogLevel.Success : LogLevel.Error, "Tarmoq", "-", res.Message);
            return res;
        }

        public static ActionResult FixSharedNetworkPrinterErrorsDirect()
        {
            try
            {
                // 1. Fix 0x0000011b (RpcAuthnLevelPrivacyEnabled = 0)
                using (RegistryKey printKey = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Print"))
                {
                    if (printKey != null)
                        printKey.SetValue("RpcAuthnLevelPrivacyEnabled", 0, RegistryValueKind.DWord);
                }

                // 2. Fix 0x00000709 on Windows 11 22H2+ (RpcUseNamedPipeProtocol = 1)
                using (RegistryKey rpcKey = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Windows NT\Printers\RPC"))
                {
                    if (rpcKey != null)
                        rpcKey.SetValue("RpcUseNamedPipeProtocol", 1, RegistryValueKind.DWord);
                }

                // 3. Restart Print Spooler so policy takes effect immediately
                var spoolRes = PrinterFixService.HardResetSpoolerDirect();
                if (!spoolRes.Success) return spoolRes;

                return ActionResult.Ok("0x0000011b va 0x00000709 tarmoq printeri xatoliklari tuzatildi hamda Print Spooler qayta ishga tushirildi.");
            }
            catch (Exception ex)
            {
                return ActionResult.Fail("Registry sozlamasini yozishda xato: " + ex.Message);
            }
        }
    }
}
