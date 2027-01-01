# PrinterGuard v2.0.0

**PrinterGuard** — Windows kompyuterlaridagi barcha turdagi printerlarni (**HP, Canon, Epson, Brother, Kyocera, Samsung, Chek/POS va Wi-Fi/Tarmoq printerlari**) doimiy nazorat qilish, chistka/test sahifalarini chop etish, tarmoq hamda Spooler xatoliklarini tuzatish uchun yaratilgan bepul, yengil desktop dastur.

---

## Asosiy imkoniyatlar (v2.0.0)

- **Universal Brend va Aloqa Nazorati (System Tray):** USB, Wi-Fi/LAN va ulashilgan (Shared) printerlarni avtomatik taniydi, tray ikonka rangini o'zgartiradi va xatolikda bildirishnoma chiqaradi.
- **Epson Golovka Chistkasi + Barcha Printerlar uchun Testlar:**
  - Epson ESC/P2 apparat golovka chistkasi (Standart & Power Clean) va apparat dyuza testi (V4 drayverlarda ham to'g'ridan-to'g'ri USB orqali ishlaydi).
  - **Universal Rangli Dyuza Testi**, **Yengil CMYK Profilaktika**, **Chuqur CMYK Tozalash**.
  - **Lazer / Oq-Qora Test Sahifasi** (10%–100% kulrang shkalasi, 6pt–16pt aniqlik va drum testi).
  - **Chek / POS Termal Testi** (58mm/80mm printerlar uchun o'zbekcha shrift va shtrix-kod testi).
- **Wi-Fi / Tarmoq va SNMP Diagnostikasi:** IP Ping, TCP port (9100/631/515) tekshiruvi, **SNMPv1** orqali siyoh/toner/baraban darajasi va printer umumiy sahifa hisoblagichi.
- **Tarmoq Printeri Xatolarini 1 Tugmada Tuzatish:** Windows 10/11 dagi mashhur `0x0000011b` va `0x00000709` ulanish xatolarini tuzatadi va `Print Spooler`ni qayta yoqadi.
- **Brendlar Bo'yicha Xato Kodlari Bazasi:** Epson, Canon, HP, Brother, Kyocera, Samsung, Chek/POS va Windows xatolari (masalan, `5B00`, `0x97`, `50.2 Fuser`, pampers) bo'yicha qidiruv va tezkor yechimlar.
- **Statistika va CSV Eksport:** Printerlar bo'yicha chop etilgan hujjatlar/sahifalar/chistkalar soni va hodisalar tarixini `.csv` faylga eksport qilish.
- **Qorong'i (Dark) & Yorug' (Light) Mavzular + Avto-Yangilanish:** Sozlamalardan mavzuni darhol almashtirish, Task Scheduler orqali Admin avto-zapusk, GitHub Releases orqali yangilanish tekshiruvi va masofaviy e'lon/hamkor banneri.

---

## Yuklab olish va Yig'ish (Build)

- Tayyor yagona fayl (`PrinterGuard.exe`)ni [Releases](https://github.com/khajakbaroff/PrinterGuard/releases) bo'limidan yuklab olib to'g'ridan-to'g'ri ishga tushiring (Windows 10/11 da qo'shimcha kutubxona o'rnatish shart emas — .NET Framework 4.8 tayyor bor).
- Koddan yig'ish uchun PowerShell da:
  ```powershell
  .\build.ps1
  ```
  Natijada `bin\Release\PrinterGuard.exe` hosil bo'ladi.

---

## Loyiha fayllari tuzilmasi

| Fayl | Vazifasi |
|---|---|
| `README.md` | Loyiha hujjati, imkoniyatlar va tuzilma tavsifi. |
| `LICENSE` | MIT ochiq manbali litsenziya. |
| `.gitignore` / `.gitattributes` | Git istisnolari va `C#` tilini asosiy qilib ko'rsatish qoidasi. |
| `PrinterGuard.csproj` / `app.manifest` / `build.ps1` | .NET 4.8 MSBuild loyihasi, HiDPI manifest va toza yagona `.exe` build skripti. |
| `Program.cs` | Dastur kirish nuqtasi (`Mutex`, `--minimized`, `--elevated-action`, `--smoke-test`). |
| `Models/Models.cs` | Printer, navbat, brend, SNMP, statistika, promo va sozlamalar modellari. |
| `Services/StorageService.cs` | JSON sozlamalar, tarix, statistika, promo kesh va CSV eksport servisi. |
| `Services/WinSpoolInterop.cs` | `winspool.drv`, `setupapi.dll` (USBPRINT) va Administrator UAC qatlami. |
| `Services/PrinterMonitorService.cs` | Doimiy WMI/Spooler monitoring, brend/ulanish aniqlash va statistika yuritish. |
| `Services/PrinterFixService.cs` | 1 tugmada tuzatish, navbatni o'chirish, Spooler reset va diagnostika. |
| `Services/EpsonCleaningService.cs` | Epson ESC/P2 apparat chistkasi + Rangli, Lazer va POS test sahifalari. |
| `Services/NetworkAndSnmpService.cs` | Wi-Fi/LAN Ping, Port 9100/631/515, SNMPv1 siyoh/toner va `0x0000011b`/`0x00000709` tuzatuvchisi. |
| `Services/BrandDiagnosticsService.cs` | Brendlar bo'yicha xato kodlari va yechimlar bazasi. |
| `Services/UpdateAndPromoService.cs` | Masofaviy Gist reklama banneri va GitHub Releases yangilanish tekshiruvi. |
| `Services/TaskSchedulerService.cs` | Windows Task Scheduler Admin avto-zapusk va Desktop yorliq yaratish. |
| `UI/DarkTheme.cs` / `UI/CustomControls.cs` / `UI/MainForm.cs` | Qorong'i/Yorug' mavzu, zamonaviy komponentlar, 6 bo'limli UI va System Tray boshqaruvi. |
