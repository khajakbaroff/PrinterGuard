using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Linq;
using System.Text;
using PrinterGuard.Models;

namespace PrinterGuard.Services
{
    public enum CleaningPageMode
    {
        NozzleCheck,
        LightAntiClog,
        DeepCmykPurge,
        LaserMonoTest,
        ThermalReceiptTest
    }

    public class EpsonCleaningService
    {
        private readonly StorageService _storage;

        public EpsonCleaningService(StorageService storage)
        {
            _storage = storage;
        }

        // Authentic Epson ESC/P2 Remote Mode payloads (EJL packet exit + REMOTE1 + command + exit)
        private static byte[] BuildEpsonRemoteCommand(string cmdTwoChars, byte[] parameters)
        {
            var bytes = new List<byte>();

            bytes.AddRange(new byte[] { 0x00, 0x00, 0x00 });
            bytes.AddRange(new byte[] { 0x1B, 0x01 });
            bytes.AddRange(Encoding.ASCII.GetBytes("@EJL 1284.4\n@EJL     \n"));

            bytes.AddRange(new byte[] { 0x1B, 0x40 });
            bytes.AddRange(new byte[] { 0x1B, 0x28, 0x52, 0x08, 0x00, 0x00 });
            bytes.AddRange(Encoding.ASCII.GetBytes("REMOTE1"));

            bytes.AddRange(Encoding.ASCII.GetBytes(cmdTwoChars));
            int len = parameters != null ? parameters.Length : 0;
            bytes.Add((byte)(len & 0xFF));
            bytes.Add((byte)((len >> 8) & 0xFF));
            if (parameters != null && parameters.Length > 0)
                bytes.AddRange(parameters);

            bytes.AddRange(new byte[] { 0x1B, 0x00, 0x00, 0x00 });
            bytes.AddRange(new byte[] { 0x1B, 0x40 });

            return bytes.ToArray();
        }

        public ActionResult RunEpsonHeadCleaning(PrinterInfo printer, bool deepClean)
        {
            if (printer == null)
                return ActionResult.Fail("Printer tanlanmagan.");

            if (!printer.IsEpson)
                return ActionResult.Fail("Apparat golovka chistkasi (ESC/P2) faqat Epson printerlari uchun. Boshqa brendlar uchun 'Lazer / CMYK Test', 'Chuqur CMYK' yoki 'Drayver Sozlamalari'dan foydalaning.");

            if (printer.IsOffline)
                return ActionResult.Fail("Printer Offline/o'chiq holatda. Avval printerni yoqing va kabel/Wi-Fi aloqasini tekshiring.");

            byte[] payload = BuildEpsonRemoteCommand("CH", deepClean ? new byte[] { 0x00, 0x01 } : new byte[] { 0x00, 0x00 });
            string label = deepClean ? "Kuchli Golovka Chistkasi" : "Standart Golovka Chistkasi";

            var result = SendEpsonHardwarePayload(printer, label, payload);
            if (result.Success)
                _storage.RecordCleaningRun(printer.Name);
            return result;
        }

        public ActionResult RunEpsonHardwareNozzleCheck(PrinterInfo printer)
        {
            if (printer == null)
                return ActionResult.Fail("Printer tanlanmagan.");

            if (!printer.IsEpson)
                return ActionResult.Fail("Apparat dyuza buyrug'i faqat Epson printerlari uchun. 'Universal Dyuza Test Sahifasi'dan foydalaning.");

            if (printer.IsOffline)
                return ActionResult.Fail("Printer Offline/o'chiq holatda. Avval printerni yoqing.");

            byte[] payload = BuildEpsonRemoteCommand("NC", new byte[] { 0x00, 0x00 });
            var result = SendEpsonHardwarePayload(printer, "Epson Apparat Dyuza Testi", payload);
            if (result.Success)
                _storage.RecordCleaningRun(printer.Name);
            return result;
        }

        private ActionResult SendEpsonHardwarePayload(PrinterInfo printer, string actionName, byte[] payload)
        {
            // Strategy 1: Direct USBPRINT interface for Epson (VID_04B8)
            if (printer.PortName != null && printer.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase))
            {
                var usbPaths = WinSpoolInterop.EnumerateUsbPrintDevicePaths();
                string epsonPath = usbPaths.FirstOrDefault(p =>
                    p.IndexOf("vid_04b8", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    p.IndexOf("epson", StringComparison.OrdinalIgnoreCase) >= 0);

                if (string.IsNullOrEmpty(epsonPath) && usbPaths.Count == 1)
                    epsonPath = usbPaths[0];

                if (!string.IsNullOrEmpty(epsonPath))
                {
                    string usbErr;
                    if (WinSpoolInterop.TryWriteDirectUsb(epsonPath, payload, out usbErr))
                    {
                        string okMsg = actionName + " buyrug'i Epson printeriga to'g'ridan-to'g'ri USB orqali yuborildi. Printer 30-90 soniya chistka qilishi mumkin, tugaguncha kuting.";
                        _storage.AddLog(LogLevel.Success, "Chistka", printer.Name, okMsg);
                        return ActionResult.Ok(okMsg);
                    }
                    else
                    {
                        _storage.AddLog(LogLevel.Warning, "Chistka", printer.Name, "USB to'g'ridan-to'g'ri yozish amalga oshmadi (" + usbErr + "), WinSpool RAW sinab ko'rilmoqda...");
                    }
                }
            }

            // Strategy 2: WinSpool RAW
            int rawErr;
            if (WinSpoolInterop.TrySendRawToSpooler(printer.Name, "PrinterGuard - " + actionName, payload, "RAW", out rawErr))
            {
                string okMsg = actionName + " buyrug'i WinSpool (RAW) orqali muvaffaqiyatli yuborildi.";
                _storage.AddLog(LogLevel.Success, "Chistka", printer.Name, okMsg);
                return ActionResult.Ok(okMsg);
            }

            // Strategy 3: WinSpool XPS_PASS fallback
            int xpsErr;
            if (WinSpoolInterop.TrySendRawToSpooler(printer.Name, "PrinterGuard - " + actionName, payload, "XPS_PASS", out xpsErr))
            {
                string okMsg = actionName + " buyrug'i WinSpool (XPS_PASS) orqali yuborildi.";
                _storage.AddLog(LogLevel.Success, "Chistka", printer.Name, okMsg);
                return ActionResult.Ok(okMsg);
            }

            string failMsg = string.Format(
                "{0} apparat buyrug'ini yuborib bo'lmadi (USB ulanishi band/topilmadi, RAW xato: {1}). Printer yoqilganini tekshiring yoki 'CMYK Chistka Sahifasi' / 'Drayver Sozlamalari'dan foydalaning.",
                actionName, rawErr);
            _storage.AddLog(LogLevel.Error, "Chistka", printer.Name, failMsg);
            return ActionResult.Fail(failMsg);
        }

        public ActionResult PrintMaintenancePage(string printerName, CleaningPageMode mode)
        {
            if (string.IsNullOrWhiteSpace(printerName))
                return ActionResult.Fail("Printer tanlanmagan.");

            try
            {
                using (var doc = new PrintDocument())
                {
                    doc.PrinterSettings.PrinterName = printerName;
                    if (!doc.PrinterSettings.IsValid)
                        return ActionResult.Fail("Tanlangan printer tizimda topilmadi: " + printerName);

                    string title;
                    switch (mode)
                    {
                        case CleaningPageMode.NozzleCheck: title = "PrinterGuard - Dyuza Tekshirish Testi"; break;
                        case CleaningPageMode.LightAntiClog: title = "PrinterGuard - Yengil Profilaktika (CMYK)"; break;
                        case CleaningPageMode.DeepCmykPurge: title = "PrinterGuard - Chuqur CMYK Chistka Sahifasi"; break;
                        case CleaningPageMode.LaserMonoTest: title = "PrinterGuard - Lazer Oq-Qora Test Sahifasi"; break;
                        default: title = "PrinterGuard - Chek / POS Testi"; break;
                    }

                    doc.DocumentName = title;
                    doc.PrintController = new StandardPrintController();
                    doc.PrintPage += (s, e) =>
                    {
                        DrawCleaningPage(e.Graphics, e.MarginBounds, e.PageBounds, printerName, mode);
                        e.HasMorePages = false;
                    };

                    doc.Print();
                }

                _storage.RecordCleaningRun(printerName);
                string okMsg;
                switch (mode)
                {
                    case CleaningPageMode.NozzleCheck: okMsg = "Universal Dyuza Tekshirish sahifasi chop etishga yuborildi."; break;
                    case CleaningPageMode.LightAntiClog: okMsg = "Yengil CMYK profilaktika sahifasi chop etishga yuborildi."; break;
                    case CleaningPageMode.DeepCmykPurge: okMsg = "Chuqur CMYK tozalash sahifasi chop etishga yuborildi."; break;
                    case CleaningPageMode.LaserMonoTest: okMsg = "Lazer (oq-qora) aniqlik va toner test sahifasi chop etishga yuborildi."; break;
                    default: okMsg = "Chek / POS printer test sahifasi chop etishga yuborildi."; break;
                }
                _storage.AddLog(LogLevel.Success, "Profilaktika", printerName, okMsg);
                return ActionResult.Ok(okMsg);
            }
            catch (Exception ex)
            {
                string err = "Test sahifasini chop etishda xatolik: " + ex.Message;
                _storage.AddLog(LogLevel.Error, "Profilaktika", printerName, err);
                return ActionResult.Fail(err);
            }
        }

        private static void DrawCleaningPage(Graphics g, Rectangle bounds, Rectangle pageBounds, string printerName, CleaningPageMode mode)
        {
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

            Color cCyan = Color.FromArgb(0, 174, 239);
            Color cMagenta = Color.FromArgb(236, 0, 140);
            Color cYellow = Color.FromArgb(255, 242, 0);
            Color cBlack = Color.Black;

            int left = bounds.Left;
            int top = bounds.Top;
            int width = Math.Max(160, bounds.Width);

            using (var titleFont = new Font("Segoe UI", 13, FontStyle.Bold))
            using (var subFont = new Font("Segoe UI", 9, FontStyle.Regular))
            using (var labelFont = new Font("Segoe UI", 9, FontStyle.Bold))
            using (var blackBrush = new SolidBrush(Color.Black))
            using (var grayBrush = new SolidBrush(Color.FromArgb(80, 80, 80)))
            {
                if (mode == CleaningPageMode.ThermalReceiptTest)
                {
                    int w = Math.Min(260, Math.Max(150, pageBounds.Width - 16));
                    int x = 8;
                    int yPos = 10;
                    using (var fTitle = new Font("Consolas", 11, FontStyle.Bold))
                    using (var fBody = new Font("Consolas", 8.5f, FontStyle.Regular))
                    using (var pen = new Pen(Color.Black, 1.5f))
                    {
                        g.DrawString("PRINTERGUARD POS TEST", fTitle, blackBrush, x, yPos); yPos += 22;
                        g.DrawLine(pen, x, yPos, x + w, yPos); yPos += 8;
                        g.DrawString("Printer: " + printerName, fBody, blackBrush, x, yPos); yPos += 16;
                        g.DrawString("Sana: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"), fBody, blackBrush, x, yPos); yPos += 18;
                        g.DrawString("O'zbekcha: O' Q G' H Ch Sh", fBody, blackBrush, x, yPos); yPos += 16;
                        g.DrawString("Raqamlar: 0123456789", fBody, blackBrush, x, yPos); yPos += 20;
                        // Simulated barcode density test
                        for (int bx = x; bx < x + w - 10; bx += 6)
                            g.FillRectangle(blackBrush, bx, yPos, (bx % 12 == 0) ? 3 : 1, 28);
                        yPos += 36;
                        g.DrawLine(pen, x, yPos, x + w, yPos); yPos += 8;
                        g.DrawString("Termal chop etish: OK", fBody, blackBrush, x, yPos);
                    }
                    return;
                }

                if (mode == CleaningPageMode.LaserMonoTest)
                {
                    g.DrawString("PrinterGuard — Lazer / Oq-Qora Printer Testi", titleFont, blackBrush, left, top);
                    g.DrawString("Printer: " + printerName + "   |   Sana: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                        subFont, grayBrush, left, top + 24);

                    int y = top + 56;
                    // 1. Grayscale gradient 10% -> 100%
                    g.DrawString("Kulrang To'yinganlik (Grayscale 10% — 100%):", labelFont, blackBrush, left, y);
                    y += 22;
                    int segW = width / 10;
                    for (int i = 1; i <= 10; i++)
                    {
                        int shade = Math.Max(0, 255 - (i * 25));
                        using (var br = new SolidBrush(Color.FromArgb(shade, shade, shade)))
                            g.FillRectangle(br, left + (i - 1) * segW, y, segW - 3, 42);
                        using (var pen = new Pen(Color.Gray, 1))
                            g.DrawRectangle(pen, left + (i - 1) * segW, y, segW - 3, 42);
                        g.DrawString((i * 10) + "%", subFont, blackBrush, left + (i - 1) * segW + 4, y + 46);
                    }
                    y += 78;

                    // 2. Font sharpness ladder (6pt to 16pt)
                    g.DrawString("Shrift Aniqligi (6pt — 16pt):", labelFont, blackBrush, left, y);
                    y += 22;
                    foreach (int pt in new[] { 6, 8, 10, 12, 16 })
                    {
                        using (var f = new Font("Segoe UI", pt))
                        {
                            g.DrawString(pt + "pt: O'zbekiston PrinterGuard Lazer Matn Aniqligi 0123456789", f, blackBrush, left, y);
                            y += pt + 12;
                        }
                    }

                    y += 12;
                    // 3. Alignment & Drum horizontal/vertical lines
                    g.DrawString("Chiziq va Fotobaraban (Drum) Tekshiruvi:", labelFont, blackBrush, left, y);
                    y += 22;
                    using (var pen = new Pen(Color.Black, 1f))
                    {
                        g.DrawRectangle(pen, left, y, width - 2, 110);
                        for (int gx = left + 20; gx < left + width - 2; gx += 25)
                            g.DrawLine(pen, gx, y, gx, y + 110);
                        for (int gy = y + 20; gy < y + 110; gy += 22)
                            g.DrawLine(pen, left, gy, left + width - 2, gy);
                    }
                    g.DrawString("Agar sahifada takroriy qora nuqtalar yoki xira yo'llar bo'lsa, fotobaraban (Drum) yoki pech (Fuser) ni tekshiring.",
                        subFont, grayBrush, left, y + 124);
                    return;
                }

                string headerText = mode == CleaningPageMode.NozzleCheck
                    ? "PrinterGuard — Dyuza Tekshirish (Nozzle Check)"
                    : (mode == CleaningPageMode.LightAntiClog
                        ? "PrinterGuard — Yengil CMYK Profilaktika (Siyoh Qurishiga Qarshi)"
                        : "PrinterGuard — Chuqur CMYK Tozalash Sahifasi");

                g.DrawString(headerText, titleFont, blackBrush, left, top);
                g.DrawString("Printer: " + printerName + "   |   Sana: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                    subFont, grayBrush, left, top + 24);

                int yC = top + 52;

                if (mode == CleaningPageMode.LightAntiClog)
                {
                    int stripW = (width - 30) / 4;
                    int stripH = 26;
                    Color[] colors = { cBlack, cCyan, cMagenta, cYellow };
                    string[] names = { "K (Qora)", "C (Havorang)", "M (Pushti)", "Y (Sariq)" };

                    for (int i = 0; i < 4; i++)
                    {
                        int x = left + i * (stripW + 10);
                        using (var br = new SolidBrush(colors[i]))
                            g.FillRectangle(br, x, yC, stripW, stripH);
                        using (var pen = new Pen(Color.FromArgb(180, 180, 180), 1))
                            g.DrawRectangle(pen, x, yC, stripW, stripH);
                        g.DrawString(names[i], labelFont, blackBrush, x, yC + stripH + 4);
                    }

                    int lineY = yC + stripH + 28;
                    for (int i = 0; i < 4; i++)
                    {
                        int x = left + i * (stripW + 10);
                        using (var pen = new Pen(colors[i], 1f))
                        {
                            for (int r = 0; r < 8; r++)
                                g.DrawLine(pen, x, lineY + r * 4, x + stripW, lineY + r * 4);
                        }
                    }

                    g.DrawString("Eslatma: Ushbu kichik profilaktika barcha 4 ta siyoh kanalini ochiq holda saqlaydi.",
                        subFont, grayBrush, left, lineY + 44);
                    return;
                }

                if (mode == CleaningPageMode.NozzleCheck)
                {
                    Color[] colors = { cBlack, cCyan, cMagenta, cYellow };
                    string[] names = { "QORA (Black / K)", "HAVORANG (Cyan / C)", "PUSHTI (Magenta / M)", "SARIQ (Yellow / Y)" };

                    int blockHeight = 115;
                    for (int c = 0; c < 4; c++)
                    {
                        g.DrawString(names[c], labelFont, blackBrush, left, yC);
                        int gy = yC + 20;

                        using (var pen = new Pen(colors[c], 1f))
                        using (var thickPen = new Pen(colors[c], 2f))
                        {
                            int cols = 16;
                            int segW = (width - 20) / cols;
                            for (int col = 0; col < cols; col++)
                            {
                                int sx = left + col * segW;
                                for (int step = 0; step < 5; step++)
                                {
                                    int sy = gy + step * 12 + (col % 2) * 4;
                                    g.DrawLine(pen, sx + 2, sy, sx + segW - 4, sy);
                                }
                            }

                            int tickY = gy + 66;
                            for (int x = left; x < left + width - 10; x += 14)
                                g.DrawLine(thickPen, x, tickY, x, tickY + 18);
                        }
                        yC += blockHeight;
                    }

                    g.DrawString("Tekshirish: Agar chiziqlarda uzilishlar yoki oq izlar bo'lsa, 'Golovka Chistkasi'ni ishga tushiring.",
                        subFont, blackBrush, left, yC + 10);
                    return;
                }

                Color[] purgeColors = { cBlack, cCyan, cMagenta, cYellow };
                string[] purgeNames = { "K — QORA (100%)", "C — HAVORANG (100%)", "M — PUSHTI (100%)", "Y — SARIQ (100%)" };
                int bandH = Math.Max(70, (bounds.Height - 170) / 5);

                for (int i = 0; i < 4; i++)
                {
                    g.DrawString(purgeNames[i], labelFont, blackBrush, left, yC);
                    using (var br = new SolidBrush(purgeColors[i]))
                        g.FillRectangle(br, left, yC + 18, width, bandH - 28);

                    using (var pen = new Pen(purgeColors[i], 1.5f))
                    {
                        for (int r = 0; r < 4; r++)
                        {
                            int ly = yC + bandH - 6 + r * 3;
                            g.DrawLine(pen, left, ly, left + width, ly);
                        }
                    }
                    yC += bandH + 14;
                }

                int mixW = width / 4;
                Color[] mixColors = { Color.Red, Color.Green, Color.Blue, Color.FromArgb(64, 64, 64) };
                for (int i = 0; i < 4; i++)
                {
                    using (var br = new SolidBrush(mixColors[i]))
                        g.FillRectangle(br, left + i * mixW, yC + 10, mixW - 4, 34);
                }
            }
        }
    }
}
