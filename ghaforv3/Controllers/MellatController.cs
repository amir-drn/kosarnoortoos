using System;
using System.Data.Entity;
using System.Diagnostics;
using System.Linq;
using System.Web.Mvc;
using Ghaforv3.Helpers;
using Ghaforv3.Models;

namespace Ghaforv3.Controllers
{
    // بخش «رفت و برگشت» درگاه ملت.
    //
    // چرا Session خاموش است؟ بانک نتیجه را با یک POST «از سایت دیگر» برمی‌گرداند. مرورگر در این حالت کوکی‌های
    // SameSite=Lax (نشست و ورود) را نمی‌فرستد؛ اگر Session روشن بود یک نشست خالی تازه برای کاربر ساخته و نشست
    // واقعی‌اش (مثلاً سبد خرید) جایگزین می‌شد. پس این کنترلر اصلاً به Session و ورود وابسته نیست و هرچه لازم دارد
    // (سفارش و پرداخت) را از دیتابیس برمی‌دارد. پیام نتیجه بعدش در PaymentController.MellatDone (با کوکی‌های درست) نشان داده می‌شود.
    [SessionState(System.Web.SessionState.SessionStateBehavior.Disabled)]
    public class MellatController : Controller
    {
        private readonly Ghaforv3Db db = new Ghaforv3Db();

        // ۲) رفتن به صفحهٔ بانک. بانک RefId را فقط با POST می‌پذیرد، پس صفحه‌ای می‌سازیم که فرم را خودکار ارسال کند.
        public ActionResult Go(string authority)
        {
            long bankOrderId; string refId;
            if (!MellatGateway.ParseAuthority(authority, out bankOrderId, out refId)) return HttpNotFound();
            var pay = db.Payments.FirstOrDefault(p => p.Gateway == "Mellat" && p.RefNumber == authority && !p.IsSuccess);
            if (pay == null) return HttpNotFound();
            return View(new MellatGoVm
            {
                PayUrl = MellatGateway.PayPageUrl, RefId = refId, OrderId = pay.OrderId, Amount = pay.Amount, Test = MellatGateway.IsTest
            });
        }

        // ۳) بازگشت از بانک (Back Call). پارامترها طبق جدول 13 سند: RefId, ResCode, SaleOrderId, SaleReferenceId, CardHolderPan, FinalAmount
        [HttpPost]
        public ActionResult Callback(string RefId, string ResCode, string SaleOrderId, string SaleReferenceId, string CardHolderPan)
        {
            if (!MellatGateway.IsToken(RefId)) return HttpNotFound();

            // پرداخت را با RefId پیدا می‌کنیم (RefId به بزرگی و کوچکی حروف حساس است؛ مقایسهٔ نهایی با ordinal)
            var suffix = ":" + RefId;
            var pay = db.Payments.Include(p => p.Order)
                .Where(p => p.Gateway == "Mellat" && p.RefNumber.EndsWith(suffix)).ToList()
                .FirstOrDefault(p => { long o; string r; return MellatGateway.ParseAuthority(p.RefNumber, out o, out r) && string.Equals(r, RefId, StringComparison.Ordinal); });
            if (pay == null) return RedirectToAction("Index", "Orders");     // قبلاً پردازش شده یا ناشناخته
            if (pay.IsSuccess) return Back(pay, 0);                            // بار دوم رسیدن همین آدرس

            long bankOrderId; string token;
            MellatGateway.ParseAuthority(pay.RefNumber, out bankOrderId, out token);

            // نکتهٔ امنیتی سند: SaleOrderId برگشتی باید دقیقاً همان شمارهٔ درخواستی باشد که فرستادیم
            long saleOrderId;
            if (!long.TryParse(SaleOrderId, out saleOrderId) || saleOrderId != bankOrderId) return Back(pay, -1);

            int res;
            if (!int.TryParse(ResCode, out res)) return Back(pay, -2);
            if (res != 0) return Back(pay, res);        // پرداخت انجام نشده (مثلاً 17 = انصراف)؛ پولی کم نشده

            long saleRef;
            if (!long.TryParse(SaleReferenceId, out saleRef)) return Back(pay, -2);

            var gw = new MellatGateway();

            // ۴) Verify (اگر 20 دقیقه بگذرد بانک خودش پول را برمی‌گرداند)
            int verifyCode;
            if (!EnsureVerified(gw, bankOrderId, saleRef, out verifyCode)) return Back(pay, verifyCode);

            // ۵) Settle: درخواست واریز. اگر نشد، بانک بعد از ۳ ساعت خودش به نیابت از ما انجام می‌دهد؛ پس پرداخت را موفق می‌دانیم.
            try
            {
                var s = gw.SettleRequest(bankOrderId, bankOrderId, saleRef);
                if (s != "0" && s != "45") Trace.TraceWarning("Mellat settle code " + s + " order " + bankOrderId);
            }
            catch (Exception ex) { Trace.TraceWarning("Mellat settle failed: " + ex.Message); }

            pay.IsSuccess = true;
            pay.RefNumber = saleRef.ToString();       // کد رهگیری بانک (SaleReferenceId)

            var order = pay.Order;
            if (order.Status == OrderService.Canceled)
            {
                // سفارش به‌خاطر تمام‌شدن مهلت لغو شده بود ولی پول کسر شده؛ اگر موجودی هست دوباره بازش می‌کنیم
                OrderService.Reopen(db, order);
            }
            else if (order.Status == OrderService.Pending)
            {
                order.Status = OrderService.Paid;
            }
            db.SaveChanges();
            return Back(pay, 0);
        }

        // Verify؛ اگر پاسخ ناموفق بود استعلام، و اگر باز هم روشن نشد برگشت وجه (توضیح سند: تابع bpReversalRequest)
        private static bool EnsureVerified(MellatGateway gw, long id, long saleRef, out int failCode)
        {
            failCode = 0;
            string v = null;
            try
            {
                v = gw.VerifyRequest(id, id, saleRef);
                if (v == "0" || v == "43") return true;           // 43 = قبلاً Verify شده
            }
            catch (Exception ex) { Trace.TraceWarning("Mellat verify failed: " + ex.Message); }

            try
            {
                if (gw.InquiryRequest(id, id, saleRef).Trim() == "0") return true;
            }
            catch (Exception ex) { Trace.TraceWarning("Mellat inquiry failed: " + ex.Message); }

            // نمی‌دانیم پرداخت درست ثبت شده یا نه؛ کالا نمی‌دهیم و از بانک می‌خواهیم وجه را برگرداند
            try { gw.ReversalRequest(id, id, saleRef); } catch (Exception ex) { Trace.TraceWarning("Mellat reversal failed: " + ex.Message); }
            int c;
            failCode = (v != null && int.TryParse(v, out c)) ? c : -3;
            return false;
        }

        // رفتن به صفحهٔ نتیجه با کوکی‌های درست (GET) تا پیام نمایش داده شود
        private ActionResult Back(Payment pay, int code)
        {
            return RedirectToAction("MellatDone", "Payment", new { id = pay.Id, c = code });
        }

        protected override void Dispose(bool disposing) { if (disposing) db.Dispose(); base.Dispose(disposing); }
    }
}
