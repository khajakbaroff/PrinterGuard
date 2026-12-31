# PrinterGuard

**PrinterGuard** — Windows tizimidagi printerlarni (xususan **EPSON L3200 Series** va boshqa Epson L-seriya hamda universal Windows printerlarni) doimiy nazorat qilish, golovka chistkasi/profilaktikasini bajarish va chop etish xatoliklarini tuzatish uchun mo'ljallangan yengil, qorong'i mavzudagi (Dark Mode) desktop dastur.

---

## Asosiy imkoniyatlar

- **Doimiy fon nazorati (System Tray):** Soat yonida ishlaydi, printer holatiga qarab ikonka rangi o'zgaradi (yashil / sariq / qizil) va muammo chiqqanda Windows bildirishnomasi yuboradi.
- **Epson golovka chistkasi va dyuza testi:** Windows V4 Class Driver cheklovini chetlab o'tib, to'g'ridan-to'g'ri USB (`VID_04B8`) yoki WinSpool RAW orqali Epson ESC/P2 Remote Mode (`CH` / `NC`) buyruqlarini yuboradi.
- **Universal CMYK profilaktika sahifalari:** Har qanday printer va drayverda ishlaydigan *Universal Dyuza Testi*, kam siyoh sarflaydigan *Yengil CMYK Profilaktika* va *Chuqur CMYK Tozalash Sahifasi*.
- **Siyoh qurishiga qarshi jadval:** Oxirgi chop etish/chistka sanasini kuzatadi; belgilangan kun (masalan, 5 kun) o'tsa eslatma beradi yoki ixtiyoriy ravishda yengil CMYK profilaktika sahifasini avtomatik chop etadi.
- **Gibrid xatoliklarni tuzatish:** 1 tugma bilan *Print Spooler*ni ishga tushirish, *Offline/Paused* holatidan chiqarish, navbatni tozalash va `spool\PRINTERS` fayllarini majburiy tozalash. Sozlamalardan avto-tuzatishni yoqish mumkin.
- **Admin huquqi bilan avto-zapusk:** Windows Task Scheduler orqali Windows yonganda UAC oynasisiz avtomatik ishga tushish.

---

## Ishga tushirish va Yig'ish (Build)

Dastur Windows 10/11 tarkibida tayyor bo'lgan **.NET Framework 4.8** asosida yozilgan — qo'shimcha Python, Node.js yoki SDK o'rnatish shart emas.

1. Tayyor `.exe` faylni **Releases** bo'limidan yuklab olib ishga tushiring, yoki
2. Koddan yig'ish uchun PowerShell orqali quyidagi skriptni bajaring:
   ```powershell
   .\build.ps1
   ```
   Tayyor fayl `bin\Release\PrinterGuard.exe` manzilida yaratiladi.

---

## Loyihadagi barcha fayllar haqida batafsil ma'lumot

| Fayl | Vazifasi va tarkibi |
|---|---|
| `README.md` | Loyiha haqida umumiy ma'lumot, imkoniyatlar, yig'ish yo'riqnomasi va barcha fayllarning batafsil tavsifi. |
| `.gitignore` | Git omboriga keraksiz build natijalari (`bin/`, `obj/`), IDE fayllari va vaqtinchalik fayllar tushmasligi uchun qoidalar ro'yxati. |
| `PrinterGuard.csproj` | MSBuild (.NET Framework 4.8) loyiha konfiguratsiya fayli: Release/Debug sozlamalari, Windows tizim kutubxonalari (`System.Management`, `System.ServiceProcess`, `System.Windows.Forms` va b.) hamda barcha C# fayllar ro'yxatini belgilaydi. |
| `app.manifest` | Windows ilova manifesti: yuqori aniqlikdagi (HiDPI / PerMonitorV2) ekranlarda interfeys tiniq ko'rinishini ta'minlaydi va dasturni standart foydalanuvchi (`asInvoker`) darajasida ishga tushiradi (admin huquqi faqat kerakli amallarda yoki Task Scheduler orqali ishlatiladi). |
| `build.ps1` | Windows tarkibidagi `MSBuild.exe` orqali loyihani Release rejimida bitta buyruq bilan kompilyatsiya qiluvchi PowerShell skripti. |
| `Program.cs` | Dasturning boshlang'ich kirish nuqtasi (`Main`). Dasturning faqat bitta nusxasi ishlashini (`Mutex`) ta'minlaydi, `--minimized` (trayda yashirin boshlash), `--elevated-action` (Spooler va Task Scheduler uchun admin buyruqlarini bajarish) hamda `--smoke-test` (avtomatik tekshiruv) rejimlarini boshqaradi. |
| `Models/Models.cs` | Dasturdagi barcha ma'lumot strukturalari va holat turlari: `PrinterInfo` (printer holati, port, drayver, xatolik tahlili), `PrintJobInfo` (navbatdagi hujjat ma'lumotlari), `MonitorSnapshot` (umumiy monitoring surati), `ActionResult` (amal natijasi), `LogEntry` (tarix yozuvi), `AppSettings` (foydalanuvchi sozlamalari), `HealthSeverity` va `LogLevel`. |
| `Services/StorageService.cs` | Sozlamalar (`settings.json`) va hodisalar/chistkalar tarixini (`history.json`) `%APPDATA%\PrinterGuard\` papkasida xavfsiz (vaqtinchalik fayl orqali atomik) saqlash va o'qish servisi. Har bir printer bo'yicha oxirgi chop etish va profilaktika eslatmasi sanalarini ham yuritadi. |
| `Services/WinSpoolInterop.cs` | Windows past darajali API (P/Invoke) qatlami: `winspool.drv` orqali RAW/XPS_PASS ma'lumot yuborish va navbatni boshqarish, `setupapi.dll` + `kernel32.dll` orqali `USBPRINT` qurilma interfeyslarini topib to'g'ridan-to'g'ri USB portga yozish, hamda Administrator huquqini tekshirish va kerak bo'lganda UAC (`runas`) orqali ishga tushirish. |
| `Services/PrinterMonitorService.cs` | Doimiy monitoring servisi: `ServiceController("Spooler")` va WMI (`Win32_Printer`, `Win32_PrintJob`) orqali barcha printerlar va navbatlarni tekshiradi, Windows xato bayroqlarini (qog'oz tiqilishi, qog'oz tugashi, qopqoq ochiqligi, offline, pauza, qotib qolgan hujjatlar) tushunarli o'zbekcha izoh va tavsiyalarga o'giradi, hamda chop etilgan hujjatlarni kuzatib oxirgi faollik sanasini avtomatik yangilaydi. |
| `Services/PrinterFixService.cs` | Xatoliklarni tuzatish va diagnostika servisi: **1 tugmada aqlli tuzatish** (`SmartFixPrinter`), printerni pauza va Offline rejimidan chiqarish, bitta yoki barcha hujjatlarni navbatdan o'chirish, Print Spoolerni to'xtatib `C:\Windows\System32\spool\PRINTERS` fayllarini majburiy tozalash va qayta yoqish, to'liq tizim/USB diagnostika hisobotini tayyorlash hamda Windows drayver oynalarini ochish. |
| `Services/EpsonCleaningService.cs` | Golovka chistkasi va profilaktika chop etish servisi: Epson ESC/P2 Remote Mode (`CH` standart/kuchli golovka chistkasi va `NC` apparat dyuza testi) bayt paketlarini yaratib, avval to'g'ridan-to'g'ri USB orqali, so'ng WinSpool RAW/XPS_PASS zaxira usuli bilan yuboradi. Shuningdek, `PrintDocument` (GDI) orqali **Universal Dyuza Testi**, **Yengil CMYK Profilaktika** va **Chuqur CMYK Tozalash** sahifalarini chizib chop etadi. |
| `Services/TaskSchedulerService.cs` | Windows Task Scheduler boshqaruvi: `PrinterGuard_AutoStart` nomli topshiriqni XML konfiguratsiya bilan yaratadi (tizimga kirganda Administrator huquqida, batareyada ham cheklovsiz va vaqt chegarasisiz `PT0S`, `--minimized` rejimida ishga tushadi) hamda Ish stoliga (`Desktop`) `.lnk` yorliq yaratadi. |
| `UI/DarkTheme.cs` | Zamonaviy qorong'i (Dark) mavzu ranglari, shriftlari, Windows 10/11 qorong'i sarlavha qatori (`DwmSetWindowAttribute`), `DataGridView` qorong'i bezagi va holat rangiga (yashil/sariq/qizil) qarab vektorli System Tray printer ikonkalarini chizuvchi yordamchi klass. |
| `UI/CustomControls.cs` | Standart WinForms elementlarining zamonaviy qorong'i ko'rinishlari: yumaloq burchakli kartochka (`DarkCardPanel`), hover effektli tugma (`ModernButton`), yon navigatsiya tugmasi (`NavButton`) va qorong'i System Tray kontekst menyusi (`DarkMenuRenderer`). |
| `UI/MainForm.cs` | Dasturning asosiy oynasi va boshqaruv markazi: System Tray ikonka va tezkor menyu, fon polling taymeri, bildirishnomalar, gibrid avto-tuzatish, anti-clog profilaktika mantig'i va 5 ta to'liq bo'lim (*Holat paneli*, *Navbat*, *Chistka va Profilaktika*, *Diagnostika & Tarix*, *Sozlamalar*). |
