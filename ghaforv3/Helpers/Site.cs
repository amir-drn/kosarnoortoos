using System;
using System.Configuration;
using System.Globalization;
using System.Web;

namespace Ghaforv3.Helpers
{
    // تنظیمات فروشگاه از appSettings در Web.config
    public static class Site
    {
        // اول تنظیمات پنل مدیریت (دیتابیس)، بعد Web.config، بعد مقدار پیش‌فرض
        private static string S(string key, string fallback)
        {
            var dbv = ShopSettings.Get(key);
            if (!string.IsNullOrWhiteSpace(dbv)) return dbv.Trim();
            var v = ConfigurationManager.AppSettings[key];
            return string.IsNullOrWhiteSpace(v) ? fallback : v.Trim();
        }
        private static bool B(string key, bool fallback)
        {
            var v = S(key, fallback ? "1" : "0");
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
        }
        private static decimal D(string key, decimal fallback)
        {
            decimal v;
            return decimal.TryParse(S(key, ""), NumberStyles.Number, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        public static decimal ShippingFee { get { return D("ShippingFee", 0); } }              // تومان؛ ۰ = رایگان
        public static decimal FreeShippingFrom { get { return D("FreeShippingFrom", 0); } }    // ارسال رایگان از این مبلغ به بالا؛ ۰ = غیرفعال
        public static int ReserveMinutes { get { return (int)Math.Max(5, D("ReserveMinutes", 30)); } }  // مدت نگه‌داشتن موجودی سفارش پرداخت‌نشده

        public static string Phone { get { return S("ContactPhone", ""); } }
        public static string Email { get { return S("ContactEmail", ""); } }
        public static string Address { get { return S("ContactAddress", ""); } }
        public static string Hours { get { return S("ContactHours", "هر روز ۹ صبح تا ۱۰ شب"); } }
        public static string Instagram { get { return S("SocialInstagram", ""); } }
        public static string Telegram { get { return S("SocialTelegram", ""); } }
        public static string WhatsApp { get { return S("SocialWhatsApp", ""); } }

        public static string Gateway { get { return S("PaymentGateway", "Demo"); } }          // Demo | ZarinPal
        public static string ZarinPalMerchant { get { return S("ZarinPalMerchantId", ""); } }

        // ---------- ارسال: پیش‌کرایه / پس‌کرایه / رایگان ----------
        public const byte ModePrepaid = 0, ModePostpaid = 1, ModeFree = 2;

        public static bool PrepayEnabled { get { return B("ShippingPrepay", true); } }
        public static bool PostpayEnabled { get { return B("ShippingPostpay", true); } }
        public static string ShippingInfo
        {
            get { return S("ShippingInfo", "بسته با روشی که انتخاب می‌کنی ارسال می‌شود. در پس‌کرایه، هزینهٔ ارسال را هنگام تحویل مستقیماً به شرکت حمل می‌پردازی."); }
        }

        // شرکت‌های حمل قابل انتخاب (در تنظیمات با ویرگول، | یا خط جدید جدا می‌شوند)
        public static System.Collections.Generic.List<string> Carriers
        {
            get { return Ghaforv3.Models.ProductOptions.Parse(S("ShippingCarriers", "پست، پست پیشتاز، تیپاکس، ماهکس، چاپار، باربری اتوبوس")); }
        }
        
        // ---------- رنگ سفارشی ----------
        // متنی که به‌جای قیمت نشان داده می‌شود
        public static string CustomPriceText { get { return S("CustomPriceText", "تماس بگیرید (این کالا به صورت سفارشی عرضه می شود)"); } }
        // متن توضیح کالای سفارشی: روی فاکتور و صفحهٔ سفارش/سبد/پرداخت
        public static string CustomInvoiceText
        {
            get { return S("CustomInvoiceText", "این کالا سفارشی است؛ مبلغی بابت آن دریافت نشده و همکاران ما برای هماهنگی و اعلام قیمت با شما تماس می‌گیرند."); }
        }

        // از این مبلغ به بالا ارسال رایگان است (۰ = غیرفعال)
        public static bool IsFreeShipping(decimal subtotal) { var f = FreeShippingFrom; return f > 0 && subtotal >= f; }

        // حالت معتبر ارسال را برمی‌گرداند؛ ورودی مشتری هیچ‌وقت مستقیم اعتماد نمی‌شود
        public static byte ResolveMode(decimal subtotal, byte requested)
        {
            if (IsFreeShipping(subtotal)) return ModeFree;
            if (requested == ModePostpaid && PostpayEnabled) return ModePostpaid;
            if (requested == ModePrepaid && PrepayEnabled) return ModePrepaid;
            return PrepayEnabled ? ModePrepaid : ModePostpaid;
        }

        // هزینهٔ ارسالی که به مبلغ سفارش اضافه می‌شود (پس‌کرایه و رایگان: صفر)
        public static decimal ShippingCost(decimal subtotal, byte mode)
        {
            return ResolveMode(subtotal, mode) == ModePrepaid ? Math.Max(0, ShippingFee) : 0;
        }

        public static decimal Shipping(decimal subtotal) { return ShippingCost(subtotal, ModePrepaid); }

        public static string ModeLabel(byte? mode)
        {
            if (mode == ModePostpaid) return "پس‌کرایه (پرداخت هنگام تحویل به شرکت حمل)";
            if (mode == ModeFree) return "ارسال رایگان";
            return "پیش‌کرایه (همراه مبلغ سفارش)";
        }

        // فقط «دامنه» (بدون مسیر)؛ برای آدرس بازگشت درگاه پرداخت
        public static string Origin(HttpRequestBase req)
        {
            var configured = S("SiteUrl", "");
            if (configured.Length > 0)
            {
                try { return new Uri(configured).GetLeftPart(UriPartial.Authority); } catch (UriFormatException) { }
            }
            return req.Url.GetLeftPart(UriPartial.Authority);
        }

        // آدرس پایهٔ سایت برای sitemap و canonical (اگر SiteUrl تنظیم نشده از خود درخواست گرفته می‌شود)
        public static string BaseUrl(HttpRequestBase req)
        {
            var configured = S("SiteUrl", "");
            if (configured.Length > 0) return configured.TrimEnd('/');
            return req.Url.GetLeftPart(UriPartial.Authority) + (req.ApplicationPath == "/" ? "" : req.ApplicationPath);
        }
    }
}
