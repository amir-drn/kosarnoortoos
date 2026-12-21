using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Net;
using System.Security;
using System.Text;
using System.Xml.Linq;
using Ghaforv3.Models;

namespace Ghaforv3.Helpers
{
    // اطلاعات صفحهٔ «انتقال به بانک» (Views/Mellat/Go.cshtml)
    public class MellatGoVm { public string PayUrl; public string RefId; public int OrderId; public decimal Amount; public bool Test; }

    // درگاه اینترنتی «به‌پرداخت ملت» طبق سند نگارش ۱.۳۹ (وب‌سرویس SOAP).
    //
    // روند پرداخت:
    //   ۱) bpPayRequest      ← سایت درخواست پرداخت می‌دهد و RefId می‌گیرد
    //   ۲) Redirect (POST)    ← کاربر با RefId به صفحهٔ بانک می‌رود و کارت را وارد می‌کند
    //   ۳) Back Call (POST)   ← بانک نتیجه را (ResCode, SaleOrderId, SaleReferenceId, ...) به سایت برمی‌گرداند
    //   ۴) bpVerifyRequest   ← سایت پرداخت را تأیید می‌کند (حداکثر ۲۰ دقیقه بعد از پرداخت!)
    //   ۵) bpSettleRequest   ← درخواست واریز وجه به حساب پذیرنده
    //   اگر وضعیت نامشخص ماند: bpInquiryRequest (استعلام) و در نهایت bpReversalRequest (برگشت وجه)
    //
    // تنظیمات در Web.config (appSettings):
    //   PaymentGateway = Mellat | MellatTerminalId | MellatUserName | MellatPassword
    //   MellatTest (اختیاری) = true فقط برای سرور تست بانک؛ اگر نباشد یا false باشد، سرور عملیاتی و ترمینال اصلی است.
    public class MellatGateway : IPaymentGateway
    {
        public string Name { get { return "Mellat"; } }

        // ---------- آدرس‌ها (سند، بخش 2.2 و 2.3) ----------
        private const string TestHost = "https://pgw.dev.bpmellat.ir";   // سرور تستی
        private const string LiveHost = "https://bpm.shaparak.ir";       // سرور عملیاتی
        // namespace وب‌سرویس (targetNamespace فایل WSDL). اگر بانک خطای «method not found» داد، WSDL را باز کن و همین را با مقدار آن یکی کن.
        private const string Ns = "http://interfaces.core.sw.bps.com/";

        // پیش‌فرض: سرور «عملیاتی» (ترمینال اصلی). فقط اگر در Web.config صریحاً MellatTest=true بگذاری به سرور تست می‌رود.
        public static bool IsTest
        {
            get { return string.Equals(Cfg("MellatTest"), "true", StringComparison.OrdinalIgnoreCase); }
        }
        private static string Host { get { return IsTest ? TestHost : LiveHost; } }
        public static string ServiceUrl { get { return Host + "/pgwchannel/services/pgw"; } }        // آدرس WSDL = همین + ?wsdl
        public static string PayPageUrl { get { return Host + "/pgwchannel/startpay.mellat"; } }      // صفحهٔ پرداخت فارسی

        private static string Cfg(string key)
        {
            var v = ConfigurationManager.AppSettings[key];
            return v == null ? "" : v.Trim();
        }

        // ---------- شروع پرداخت (bpPayRequest) ----------
        // مبلغ سفارش تومان است؛ بانک ریال می‌خواهد (×۱۰).
        public PayStart Start(Order order, string callbackUrl, string mobile, string demoUrl)
        {
            if (Cfg("MellatTerminalId").Length == 0 || Cfg("MellatUserName").Length == 0 || Cfg("MellatPassword").Length == 0)
                return new PayStart { Error = "اطلاعات درگاه ملت (MellatTerminalId / MellatUserName / MellatPassword) در Web.config تنظیم نشده است" };
            try
            {
                long bankOrderId = NewBankOrderId(order.Id);
                var now = DateTime.Now;
                var r = Call("bpPayRequest",
                    "orderId", bankOrderId,
                    "amount", (long)(order.TotalAmount * 10),
                    "localDate", now.ToString("yyyyMMdd"),
                    "localTime", now.ToString("HHmmss"),
                    "additionalData", "Order-" + order.Id,
                    "callBackUrl", callbackUrl,
                    "payerId", 0);

                // پاسخ: "0,AF82041a2Bf6989c7fF9"  ← کد پاسخ، RefId
                var parts = r.Split(',');
                int code;
                if (parts.Length >= 2 && int.TryParse(parts[0].Trim(), out code) && code == 0 && IsToken(parts[1].Trim()))
                    // Authority = "شمارهدرخواستبانک:RefId" تا در بازگشت از بانک بتوانیم هر دو را با هم کنترل کنیم
                    return new PayStart { Ok = true, Authority = bankOrderId + ":" + parts[1].Trim() };

                int c;
                return new PayStart { Error = "بانک درخواست را نپذیرفت: " + Message(int.TryParse(parts[0].Trim(), out c) ? c : -2) };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Mellat bpPayRequest: " + ex);
                return new PayStart { Error = "ارتباط با درگاه پرداخت برقرار نشد. دوباره تلاش کنید." };
            }
        }

        // تأیید پرداخت در Mellat داخل MellatController انجام می‌شود (چون ورودی‌ها از Back Call می‌آیند)
        public PayVerify Verify(Order order, string authority)
        {
            return new PayVerify { Error = "تأیید درگاه ملت از مسیر /Mellat/Callback انجام می‌شود" };
        }

        // شمارهٔ یکتای درخواست پرداخت (باید برای هر bpPayRequest تکراری نباشد، وگرنه کد 41)
        private static long NewBankOrderId(int orderId)
        {
            long seconds = (long)(DateTime.Now - new DateTime(2026, 1, 1)).TotalSeconds;
            return orderId * 10000000L + (seconds % 10000000L);
        }

        // ---------- بقیهٔ توابع؛ هر کدام «کد پاسخ» (رشته) برمی‌گردانند. "0" یعنی موفق ----------
        public string VerifyRequest(long orderId, long saleOrderId, long saleReferenceId)
        {
            return Call("bpVerifyRequest", "orderId", orderId, "saleOrderId", saleOrderId, "saleReferenceId", saleReferenceId).Trim();
        }
        public string SettleRequest(long orderId, long saleOrderId, long saleReferenceId)
        {
            return Call("bpSettleRequest", "orderId", orderId, "saleOrderId", saleOrderId, "saleReferenceId", saleReferenceId).Trim();
        }
        // تأیید + واریز با یک فراخوانی (جایگزین Verify و Settle)
        public string VerifySettleRequest(long orderId, long saleOrderId, long saleReferenceId)
        {
            return Call("bpVerifySettleRequest", "orderId", orderId, "saleOrderId", saleOrderId, "saleReferenceId", saleReferenceId).Trim();
        }
        public string InquiryRequest(long orderId, long saleOrderId, long saleReferenceId)
        {
            return Call("bpInquiryRequest", "orderId", orderId, "saleOrderId", saleOrderId, "saleReferenceId", saleReferenceId).Trim();
        }
        public string ReversalRequest(long orderId, long saleOrderId, long saleReferenceId)
        {
            return Call("bpReversalRequest", "orderId", orderId, "saleOrderId", saleOrderId, "saleReferenceId", saleReferenceId).Trim();
        }

        // ---------- SOAP ----------
        // کلید/مقدار: Call("bpXxx", "orderId", 5, "amount", 1000 ...)؛ terminalId و userName و userPassword خودکار اول می‌آیند
        private static string Call(string operation, params object[] pairs)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            sb.Append("<soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\" xmlns:int=\"").Append(Ns).Append("\">");
            sb.Append("<soapenv:Header/><soapenv:Body><int:").Append(operation).Append(">");
            Add(sb, "terminalId", Cfg("MellatTerminalId"));
            Add(sb, "userName", Cfg("MellatUserName"));
            Add(sb, "userPassword", Cfg("MellatPassword"));
            for (int i = 0; i + 1 < pairs.Length; i += 2) Add(sb, (string)pairs[i], Convert.ToString(pairs[i + 1], System.Globalization.CultureInfo.InvariantCulture));
            sb.Append("</int:").Append(operation).Append("></soapenv:Body></soapenv:Envelope>");

            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(ServiceUrl);
            req.Method = "POST";
            req.ContentType = "text/xml; charset=utf-8";
            req.Headers.Add("SOAPAction", "\"\"");
            req.Timeout = 30000;
            var bytes = new UTF8Encoding(false).GetBytes(sb.ToString());
            using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);

            string body;
            try
            {
                using (var res = (HttpWebResponse)req.GetResponse())
                using (var r = new StreamReader(res.GetResponseStream(), Encoding.UTF8)) body = r.ReadToEnd();
            }
            catch (WebException ex)
            {
                if (ex.Response == null) throw;
                using (var r = new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8)) body = r.ReadToEnd();
                throw new InvalidOperationException(operation + " → خطای SOAP: " + Truncate(body, 600));
            }

            // پاسخ: <ns1:bpPayRequestResponse><return>0,AF82...</return></ns1:bpPayRequestResponse>
            var doc = XDocument.Parse(body);
            foreach (var el in doc.Descendants())
                if (el.Name.LocalName == "return") return el.Value;
            throw new InvalidOperationException(operation + " → پاسخ ناشناخته: " + Truncate(body, 600));
        }

        private static void Add(StringBuilder sb, string name, string value)
        {
            sb.Append('<').Append(name).Append('>').Append(SecurityElement.Escape(value ?? "")).Append("</").Append(name).Append('>');
        }
        private static string Truncate(string s, int n) { return s.Length > n ? s.Substring(0, n) : s; }

        // ---------- ابزارها ----------
        // RefId فقط حروف/عدد انگلیسی است (به بزرگی و کوچکی حروف حساس است)
        public static bool IsToken(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 60) return false;
            foreach (var ch in s)
                if (!((ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z'))) return false;
            return true;
        }

        // Authority ذخیره‌شده در Payment.RefNumber: "شمارهدرخواستبانک:RefId"
        public static bool ParseAuthority(string authority, out long bankOrderId, out string refId)
        {
            bankOrderId = 0; refId = null;
            if (string.IsNullOrEmpty(authority)) return false;
            var i = authority.IndexOf(':');
            if (i <= 0) return false;
            refId = authority.Substring(i + 1);
            return long.TryParse(authority.Substring(0, i), out bankOrderId) && IsToken(refId);
        }

        // ---------- متن کد پاسخ‌ها (جدول 11 سند) ----------
        private static readonly Dictionary<int, string> Codes = new Dictionary<int, string>
        {
            {11,"شماره کارت نامعتبر است"},{12,"موجودی کافی نیست"},{13,"رمز نادرست است"},{14,"تعداد دفعات وارد کردن رمز بیش از حد مجاز است"},
            {15,"کارت نامعتبر است"},{16,"دفعات برداشت وجه بیش از حد مجاز است"},{17,"از انجام تراکنش منصرف شدید"},{18,"تاریخ انقضای کارت گذشته است"},
            {19,"مبلغ برداشت وجه بیش از حد مجاز است"},{20,"پارامترهای احراز هویت مشتری ارسال نشده است"},{21,"پذیرنده نامعتبر است"},
            {23,"خطای امنیتی رخ داده است"},{24,"اطلاعات کاربری پذیرنده نامعتبر است"},{25,"مبلغ نامعتبر است"},{26,"این موسسه قادر به ارسال درخواست شما نیست"},
            {27,"این دستگاه قادر به انجام تراکنش نیست"},{28,"در حال حاضر دستگاه پاسخگو نیست؛ چند لحظه بعد دوباره تلاش کنید"},
            {29,"این فروشگاه قادر به انجام تراکنش نیست"},{30,"درخواست قبلی در حال انجام است"},{31,"پاسخ نامعتبر است"},{32,"فرمت اطلاعات وارد شده صحیح نیست"},
            {33,"حساب نامعتبر است"},{34,"خطای سیستمی"},{35,"تاریخ نامعتبر است"},{36,"موسسهٔ ارسال‌کننده یا شاپرک در حالت Sign Off است"},
            {37,"ارائه‌دهندهٔ خدمات پرداخت یا شاپرک Sign Off کرده است"},{38,"فرایند تغییر کلید در حال انجام است"},{39,"سامانهٔ شاپرک پاسخگو نیست"},
            {41,"شمارهٔ درخواست تکراری است"},{42,"تراکنش Sale یافت نشد"},{43,"قبلاً درخواست Verify داده شده است"},{44,"درخواست Verify یافت نشد"},
            {45,"تراکنش Settle شده است"},{46,"تراکنش Settle نشده است"},{47,"تراکنش Settle یافت نشد"},{48,"تراکنش Reverse شده است"},
            {51,"تراکنش تکراری است"},{54,"تراکنش مرجع موجود نیست"},{55,"تراکنش نامعتبر است"},{56,"خطا در تأییدیهٔ مالک کارت"},
            {57,"خطا در استعلام هویت دارندهٔ کارت"},{61,"خطا در واریز"},{62,"مسیر بازگشت به سایت در دامنهٔ ثبت‌شده برای پذیرنده نیست"},
            {98,"سقف استفاده از رمز ایستا به پایان رسیده است"},{111,"صادرکنندهٔ کارت نامعتبر است"},{112,"خطای سوییچ صادرکنندهٔ کارت"},
            {113,"پاسخی از سامانهٔ مقصد دریافت نشد"},{114,"دارندهٔ کارت مجاز به انجام این تراکنش نیست"},{115,"شما امکان انجام این تراکنش را ندارید"},
            {116,"صادرکنندهٔ کارت قادر به پاسخگویی نیست"},{117,"در حال حاضر صادرکنندهٔ کارت پاسخگو نیست؛ چند لحظه بعد تلاش کنید"},
            {211,"در حال حاضر انجام این تراکنش مقدور نیست؛ چند لحظه بعد تلاش کنید"},{415,"زمان جلسهٔ کاری به پایان رسیده است"},
            {416,"خطا در ثبت اطلاعات"},{417,"شناسهٔ پرداخت‌کننده نامعتبر است"},{421,"IP سرور پذیرنده نزد بانک ثبت نشده است"},
            {995,"تعلق کارت بانکی به مشتری احراز نشد"},{997,"سامانهٔ مقصد غیرفعال است"}
        };

        // کدهای منفی مخصوص خود برنامه‌اند: -1 اطلاعات بازگشتی نامطابق، -2 پاسخ نامعتبر، -3 ارتباط با بانک قطع شد
        public static string Message(int code)
        {
            if (code == -1) return "اطلاعات بازگشتی از بانک با درخواست پرداخت مطابقت نداشت";
            if (code == -2) return "پاسخ نامعتبر از بانک دریافت شد";
            if (code == -3) return "تأیید پرداخت با بانک انجام نشد. اگر مبلغی از حسابت کسر شده، خودکار برمی‌گردد";
            string m;
            return Codes.TryGetValue(code, out m) ? m : "پرداخت انجام نشد (کد " + code + ")";
        }
    }
}
