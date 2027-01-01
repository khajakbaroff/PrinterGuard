using System;
using System.Collections.Generic;
using System.Linq;
using PrinterGuard.Models;

namespace PrinterGuard.Services
{
    public static class BrandDiagnosticsService
    {
        private static readonly List<ErrorGuideItem> _guides = new List<ErrorGuideItem>
        {
            // EPSON
            new ErrorGuideItem
            {
                Brand = "EPSON",
                CodeOrSymptom = "2 ta qizil chiroq navbatma-navbat yonyapti / E-11",
                Cause = "Siyoh yostig'i (Pampers / Waste Ink Pad) hisoblagichi to'lgan.",
                Solution = "Printer ichki pampers hisoblagichi limitga yetgan. Maxsus servis reset (Adjustment Program) va pampersni tozalash/almashtirish kerak.",
                QuickActionKey = ""
            },
            new ErrorGuideItem
            {
                Brand = "EPSON",
                CodeOrSymptom = "Oq chiziqlar tushyapti / ranglardan biri chiqmayapti",
                Cause = "Golovka dyuzalarida havo kirgan yoki siyoh qotib qolgan.",
                Solution = "1) Avval 'Dyuza Testi' chop eting. 2) 'Standart Golovka Chistkasi' qilib 5 daqiqa kuting. 3) Hali ham uzilish bo'lsa 'Chuqur CMYK' yoki 'Kuchli Chistka' qiling.",
                QuickActionKey = "head_clean"
            },
            new ErrorGuideItem
            {
                Brand = "EPSON",
                CodeOrSymptom = "0x97 / 0x69 / E-01 / Barcha chiroqlar birga miltillayapti",
                Cause = "Golovka kabellari, enkoder lentasi kirlangan yoki mexanizm tiqilgan.",
                Solution = "Printerni tokdan uzing, ichida qog'oz qoldig'i yo'qligini tekshiring, shaffof enkoder lentasini ehtiyotkorlik bilan artib qayta yoqing.",
                QuickActionKey = ""
            },
            new ErrorGuideItem
            {
                Brand = "EPSON",
                CodeOrSymptom = "Qog'ozni qiyshaytirib yoki birdan 2-3 ta tortib olyapti",
                Cause = "Qog'oz tortuvchi rolik (Pick-up Roller) changlagan yoki silliqlashgan.",
                Solution = "Rolikni spirtli salfetka bilan tozalang va lotokdagi qog'oz cheklagichlarini qog'oz eniga moslab qo'ying.",
                QuickActionKey = ""
            },

            // CANON
            new ErrorGuideItem
            {
                Brand = "CANON",
                CodeOrSymptom = "5B00 / 5B01 / P07 (Chiroq 7 marta miltillaydi)",
                Cause = "Canon pampers (Absorber) to'lish xatoligi.",
                Solution = "Service Mode orqali Service Tool bilan pampers hisoblagichini nolga tushirish va absorberni tozalash kerak.",
                QuickActionKey = ""
            },
            new ErrorGuideItem
            {
                Brand = "CANON",
                CodeOrSymptom = "E02 / E03 / Qog'oz tortmayapti",
                Cause = "Qog'oz tugagan, tiqilgan yoki orqa lotok roligi changlagan.",
                Solution = "Qog'ozni tekislab qayta soling, rolikni tozalang va '1 Tugmada Tuzatish'ni bosing.",
                QuickActionKey = "smart_fix"
            },
            new ErrorGuideItem
            {
                Brand = "CANON",
                CodeOrSymptom = "U052 / B200 (Bosma golovka xatoligi)",
                Cause = "Kartrij/golovka kontaktlari kirlangan yoki qizib ketgan.",
                Solution = "Printerni o'chirib 10 daqiqa sovuting, kartrij/golovka kontaktlarini quruq yumshoq mato bilan artib qayta o'rnating.",
                QuickActionKey = ""
            },

            // HP
            new ErrorGuideItem
            {
                Brand = "HP",
                CodeOrSymptom = "Supply Memory Error / 10.1000",
                Cause = "HP toner kartrij chipini o'qiy olmayapti.",
                Solution = "Kartrijni chiqarib chip kontaktlarini tekshiring va qattiqroq joyiga o'rnating (yoki zapravkadan keyin chipni almashtiring).",
                QuickActionKey = ""
            },
            new ErrorGuideItem
            {
                Brand = "HP",
                CodeOrSymptom = "Matn xira, bir tomoni oq yoki kulrang dog' chiqyapti (Lazer)",
                Cause = "Toner kamaygan, magnit val yoki fotobaraban (Drum) eskirgan.",
                Solution = "'Lazer Oq-Qora Test Sahifasi' chop etib holatni tekshiring; kartrijni sekin chayqab ko'ring yoki zapravka qildiring.",
                QuickActionKey = "nozzle"
            },
            new ErrorGuideItem
            {
                Brand = "HP",
                CodeOrSymptom = "50.2 Fuser Error / Qog'oz g'ijim chiqyapti",
                Cause = "Pech (Fuser) qizish tizimi yoki termoplyonka shikastlangan.",
                Solution = "UPS/stabilizator o'rniga to'g'ridan-to'g'ri rozetkaga ulang (past kuchlanishda fuser qizimaydi). Muammo qolsa termoplyonkani almashtiring.",
                QuickActionKey = ""
            },

            // BROTHER
            new ErrorGuideItem
            {
                Brand = "BROTHER",
                CodeOrSymptom = "Replace Toner / Toner Low (zapravkadan keyin ham)",
                Cause = "Toner bayroqcha mexanizmi (flag gear) yoki hisoblagich qayta o'rnatilmagan.",
                Solution = "Brother menyusidan 'Toner Reset' kombinatsiyasini bajaring yoki kartrij yonidagi flag-shesternyani boshlang'ich holatga qaytaring.",
                QuickActionKey = ""
            },
            new ErrorGuideItem
            {
                Brand = "BROTHER",
                CodeOrSymptom = "Replace Drum / Drum End Soon",
                Cause = "Fotobaraban (Drum Unit) hisoblagichi tugagan.",
                Solution = "Barabanni tozalang yoki yangilang, so'ng Brother menyusidan Drum hisoblagichini reset qiling.",
                QuickActionKey = ""
            },

            // KYOCERA / SAMSUNG
            new ErrorGuideItem
            {
                Brand = "KYOCERA",
                CodeOrSymptom = "C6000 / C6400 / JAM (Toner & Fuser)",
                Cause = "Qog'oz tiqilishi yoki pech datchigi xatoligi.",
                Solution = "Barcha qopqoqlarni ochib kichik qog'oz parchalarini tekshiring va printerni 15 daqiqaga tokdan o'chiring.",
                QuickActionKey = ""
            },
            new ErrorGuideItem
            {
                Brand = "SAMSUNG / XEROX",
                CodeOrSymptom = "Qizil chiroq yonyapti, chop etmayapti (Toner chip)",
                Cause = "Zapravkadan keyin toner chipi bloklangan.",
                Solution = "Yangi chip o'rnating yoki printer proshivkasini tekshiring.",
                QuickActionKey = ""
            },

            // CHEK / POS
            new ErrorGuideItem
            {
                Brand = "CHEK / POS",
                CodeOrSymptom = "Chek bo'sh (oq) chiqyapti, lekin qog'oz aylanmoqda",
                Cause = "Termal lenta teskari tomoni bilan qo'yilgan yoki oddiy qog'oz solingan.",
                Solution = "Termal qog'ozning silliq (tirnoq bilan chizganda qorayadigan) tomonini chop etish boshiga qaratib qayta joylang.",
                QuickActionKey = ""
            },
            new ErrorGuideItem
            {
                Brand = "CHEK / POS",
                CodeOrSymptom = "Chek printer USB/COM portda javob bermayapti",
                Cause = "USB port raqami o'zgargan yoki Print Spooler qotgan.",
                Solution = "'Chek / POS Test Sahifasi' yuborib ko'ring; ishlamasa 'Spooler Restart' bosing yoki drayver Port bo'limidan to'g'ri USB/COM portni tanlang.",
                QuickActionKey = "hard_spooler"
            },

            // WINDOWS & TARMOQ (UNIVERSAL)
            new ErrorGuideItem
            {
                Brand = "TARMOQ / WINDOWS",
                CodeOrSymptom = "0x0000011b yoki 0x00000709 (Tarmoq printeriga ulanish xatosi)",
                Cause = "Windows 10/11 xavfsizlik yangilanishidan keyin RPC shifrlash tarmoq printerlarini bloklagan.",
                Solution = "'Tarmoq Xatolarini Tuzatish (0x0000011b / 0x00000709)' tugmasini bosing (Admin ruxsati bilan avtomatik tuzatadi).",
                QuickActionKey = "net_fix"
            },
            new ErrorGuideItem
            {
                Brand = "TARMOQ / WINDOWS",
                CodeOrSymptom = "Hujjat 'Deleting - Sent to printer' bo'lib qotib qoldi",
                Cause = "Windows Print Spooler xizmati qotib qolgan va faylni qo'yib yubormayapti.",
                Solution = "'Majburiy Tozalash (Spooler)' tugmasini bosing — xizmatni to'xtatib, qotib qolgan fayllarni o'chirib qayta ishga tushiradi.",
                QuickActionKey = "hard_spooler"
            },
            new ErrorGuideItem
            {
                Brand = "TARMOQ / WINDOWS",
                CodeOrSymptom = "Printer Offline bo'lib qolgan (o'zi yoqilgan bo'lsa ham)",
                Cause = "Windows 'Use Printer Offline' bayrog'ini yoqib qo'ygan, USB kabel uzilgan yoki Wi-Fi IP manzil o'zgargan.",
                Solution = "'1 Tugmada Tuzatish'ni bosing. Wi-Fi printer bo'lsa 'Ping va SNMP Tekshirish' orqali aloqani tekshiring.",
                QuickActionKey = "smart_fix"
            }
        };

        public static List<ErrorGuideItem> Search(string brandFilter, string query)
        {
            IEnumerable<ErrorGuideItem> items = _guides;
            if (!string.IsNullOrWhiteSpace(brandFilter) && !brandFilter.Equals("Barchasi", StringComparison.OrdinalIgnoreCase))
            {
                items = items.Where(g => g.Brand.Equals(brandFilter, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(query))
            {
                string q = query.Trim();
                items = items.Where(g =>
                    g.Brand.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    g.CodeOrSymptom.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    g.Cause.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    g.Solution.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            return items.ToList();
        }

        public static string[] GetBrandFilters()
        {
            return new[] { "Barchasi", "EPSON", "CANON", "HP", "BROTHER", "KYOCERA", "SAMSUNG / XEROX", "CHEK / POS", "TARMOQ / WINDOWS" };
        }
    }
}
