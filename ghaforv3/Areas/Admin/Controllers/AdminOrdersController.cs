using System;
using System.Data.Entity;
using System.Linq;
using System.Web.Mvc;
using Ghaforv3.Helpers;
using Ghaforv3.Models;

namespace Ghaforv3.Areas.Admin.Controllers
{
    public class AdminOrdersController : BaseAdminController
    {
        private const int PageSize = 10;

        public ActionResult Index(int? status, bool refund = false, bool custom = false, int page = 1)
        {
            IQueryable<Order> query = db.Orders;
            if (refund) query = OrderService.NeedingRefund(query);
            if (custom) query = query.Where(o => o.OrderItems.Any(i => i.IsCustom));
            if (status.HasValue && status.Value >= 0 && status.Value <= 4) { byte s = (byte)status.Value; query = query.Where(o => o.Status == s); }
            int total = query.Count();
            int pages = (int)Math.Ceiling(total / (double)PageSize);
            page = ClampPage(page, pages);
            var rows = query.OrderByDescending(o => o.CreatedAt).Skip((page - 1) * PageSize).Take(PageSize)
                .Select(o => new OrderRow
                {
                    Id = o.Id, Customer = o.User.FullName, Total = o.TotalAmount, Status = o.Status, CreatedAt = o.CreatedAt,
                    Paid = o.Payments.Where(p => p.IsSuccess).Sum(p => (decimal?)p.Amount) ?? 0,
                    Refunded = o.RefundedAmount ?? 0,
                    HasCustom = o.OrderItems.Any(i => i.IsCustom),
                    CustomOnly = o.TotalAmount == 0 && o.OrderItems.Any(i => i.IsCustom)
                }).ToList();
            return View(new PagedVm<OrderRow> { Items = rows, Page = page, Pages = pages, Total = total, Status = status, Refund = refund, Custom = custom });
        }

        // فاکتور قابل چاپ / ذخیره به‌صورت PDF
        public ActionResult Invoice(int id)
        {
            var o = db.Orders.Include(x => x.User).Include(x => x.Address).Include(x => x.OrderItems).Include(x => x.Payments).FirstOrDefault(x => x.Id == id);
            if (o == null) return HttpNotFound();
            return View("~/Views/Shared/_Invoice.cshtml", o);
        }

        public ActionResult Details(int id)
        {
            ViewBag.CanDelete = Me.Role == 2;
            var o = db.Orders.Include(x => x.User).Include(x => x.Address).Include(x => x.OrderItems.Select(i => i.Product)).Include(x => x.Payments).FirstOrDefault(x => x.Id == id);
            if (o == null) return HttpNotFound();
            return View(new OrderDetailsVm
            {
                Id = o.Id, Customer = o.User.FullName, Mobile = o.User.Mobile,
                HasCustom = o.OrderItems.Any(i => i.IsCustom), CustomOnly = OrderService.IsCustomOnly(o),
                Receiver = o.Address.Receiver, Phone = o.Address.Phone,
                Address = o.Address.Province + "، " + o.Address.City + "، " + o.Address.Details,
                Status = o.Status, Total = o.TotalAmount, CreatedAt = o.CreatedAt,
                Items = o.OrderItems.OrderBy(i => i.Id).Select(i => new OrderItemRow
                {
                    Title = i.Title, UnitPrice = i.UnitPrice, Quantity = i.Quantity, BodyColor = i.BodyColor, LightColor = i.LightColor,
                    ProductId = i.ProductId, ImageUrl = i.Product == null ? null : i.Product.ImageUrl,
                    IsCustom = i.IsCustom, CustomNote = i.CustomNote
                }).ToList(),
                ShippingMode = o.ShippingMode, ShippingCost = o.ShippingCost ?? 0, Carrier = o.Carrier, ShippingNote = o.ShippingNote,
                TrackingCode = o.TrackingCode, TrackingCarrier = o.TrackingCarrier, ShippedAt = o.ShippedAt,
                PaymentLines = o.Payments.OrderBy(p => p.CreatedAt)
                    .Select(p => Fa.Stamp(p.CreatedAt) + " · " + p.Gateway + " · " + (p.IsSuccess ? "موفق (کد " + p.RefNumber + ")" : "ناموفق یا نیمه‌کاره")).ToList(),
                RefundNeeded = OrderService.RefundDue(o) > 0,
                Paid = OrderService.PaidAmount(o), Refunded = o.RefundedAmount ?? 0, RefundDue = OrderService.RefundDue(o),
                RefundedAt = o.RefundedAt, RefundRef = o.RefundRef, RefundNote = o.RefundNote, RefundedBy = o.RefundedBy
            });
        }

        private static bool TryMoney(string s, out decimal v)
        {
            v = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = Ghaforv3.Security.Digits.ToEnglish(s).Replace(",", "").Replace("\u066C", "").Replace("\u060C", "").Replace("تومان", "").Replace(" ", "");
            return decimal.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out v);
        }

        // ثبت اطلاعات ارسال: شرکت حمل + کد رهگیری. اگر سفارش «پرداخت‌شده» بود، وضعیت به «ارسال‌شده» می‌رود
        // و مشتری کد رهگیری را در صفحهٔ سفارش خودش می‌بیند.
        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Ship(int id, string carrier, string trackingCode)
        {
            var o = db.Orders.Find(id);
            if (o == null) return HttpNotFound();
            Func<string, ActionResult> fail = msg => { TempData["err"] = msg; return RedirectToAction("Details", new { id }); };

            bool customOnly = o.Status == OrderService.Pending && OrderService.IsCustomOnly(db, o);     // سفارش فقط-سفارشی پرداخت ندارد
            if ((o.Status == OrderService.Pending && !customOnly) || o.Status == OrderService.Canceled)
                return fail("فقط سفارش پرداخت‌شده قابل ارسال است");
            carrier = (carrier ?? "").Trim();
            if (carrier.Length == 0 || carrier.Length > 60) return fail("شرکت حمل را انتخاب کن");
            var code = Ghaforv3.Security.Digits.ToEnglish(trackingCode ?? "").Replace(" ", "");
            if (code.Length < 3 || code.Length > 100 || !System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9-]+$"))
                return fail("کد رهگیری فقط حروف انگلیسی، عدد و خط تیره (۳ تا ۱۰۰ کاراکتر) می‌تواند باشد");

            o.TrackingCarrier = carrier;
            o.TrackingCode = code;
            if (!o.ShippedAt.HasValue) o.ShippedAt = DateTime.Now;
            if (o.Status == OrderService.Paid || customOnly) o.Status = OrderService.Shipped;
            db.SaveChanges();
            TempData["ok"] = "کد رهگیری ثبت شد و مشتری آن را در صفحهٔ سفارش می‌بیند";
            return RedirectToAction("Details", new { id });
        }

        // ثبت عودت وجه برای سفارش لغوشده. پول از طریق درگاه/بانک به مشتری برگردانده شده و اینجا فقط «ثبت» می‌شود.
        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Refund(int id, string amount, string refundRef, string note)
        {
            var o = db.Orders.Include(x => x.Payments).FirstOrDefault(x => x.Id == id);
            if (o == null) return HttpNotFound();
            Func<string, ActionResult> fail = msg => { TempData["err"] = msg; return RedirectToAction("Details", new { id }); };

            if (o.Status != OrderService.Canceled) return fail("عودت وجه فقط برای سفارش «لغو شده» ثبت می‌شود");
            var due = OrderService.RefundDue(o);
            if (due <= 0) return fail("مبلغی برای عودت باقی نمانده است");

            decimal value;
            if (!TryMoney(amount, out value) || value <= 0) return fail("مبلغ عودت معتبر نیست");
            if (value > due) return fail("مبلغ واردشده از مبلغ قابل عودت (" + Fa.Money(due) + " تومان) بیشتر است");
            refundRef = (refundRef ?? "").Trim();
            if (refundRef.Length == 0) return fail("کد پیگیری یا شمارهٔ تراکنش عودت را وارد کن");
            if (refundRef.Length > 100) return fail("کد پیگیری عودت بیشتر از ۱۰۰ کاراکتر است");
            note = (note ?? "").Trim();
            if (note.Length > 300) return fail("توضیحات بیشتر از ۳۰۰ کاراکتر است");

            o.RefundedAmount = (o.RefundedAmount ?? 0) + value;
            o.RefundedAt = DateTime.Now;
            o.RefundRef = refundRef;
            o.RefundedBy = Me.FullName;
            var line = Fa.Stamp(DateTime.Now) + " · " + Fa.Money(value) + " تومان · کد " + Fa.Digits(refundRef) + (note.Length > 0 ? " · " + note : "") + " · توسط " + Me.FullName;
            var log = string.IsNullOrEmpty(o.RefundNote) ? line : o.RefundNote + "\n" + line;
            o.RefundNote = log.Length > 2000 ? log.Substring(log.Length - 2000) : log;     // قدیمی‌ترین خط‌ها اگر زیاد شد حذف می‌شود
            db.SaveChanges();
            TempData["ok"] = "عودت " + Fa.Money(value) + " تومان ثبت شد" + (due - value > 0 ? "؛ " + Fa.Money(due - value) + " تومان باقی مانده" : " و سفارش کامل عودت شد");
            return RedirectToAction("Details", new { id });
        }

        // حذف سفارش: فقط سوپر ادمین، فقط سفارش «لغوشده» و بدون پرداخت موفق (برای حفظ سوابق مالی)
        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Delete(int id)
        {
            if (Me.Role != 2) return new HttpStatusCodeResult(403);
            var o = db.Orders.Include(x => x.OrderItems).Include(x => x.Payments).FirstOrDefault(x => x.Id == id);
            if (o == null) return HttpNotFound();
            if (o.Status != OrderService.Canceled)
            { TempData["err"] = "فقط سفارش «لغو شده» حذف می‌شود؛ اول وضعیت را لغو کن (موجودی کالاها برمی‌گردد)"; return RedirectToAction("Details", new { id }); }
            if (o.Payments.Any(p => p.IsSuccess))
            { TempData["err"] = "این سفارش پرداخت موفق دارد؛ برای حفظ سوابق مالی حذف نمی‌شود. اول مبلغ را به مشتری برگردان."; return RedirectToAction("Details", new { id }); }
            db.Payments.RemoveRange(o.Payments.ToList());
            db.Orders.Remove(o);                    // اقلام سفارش خودکار با آن حذف می‌شوند
            db.SaveChanges();
            TempData["ok"] = "سفارش حذف شد";
            return RedirectToAction("Index");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult SetStatus(int id, int status)
        {
            var o = db.Orders.Find(id);
            if (o == null || status < 0 || status > 4) return HttpNotFound();
            var error = OrderService.SetStatus(db, o, (byte)status);     // لغو، موجودی را برمی‌گرداند
            if (error != null) { TempData["err"] = error; return RedirectToAction("Details", new { id }); }
            TempData["ok"] = "وضعیت سفارش به «" + AdminLabels.Order((byte)status) + "» تغییر کرد";
            if (status == OrderService.Canceled && OrderService.RefundDue(db.Orders.Include(x => x.Payments).First(x => x.Id == id)) > 0)
                TempData["err"] = "این سفارش پرداخت موفق داشته؛ بعد از برگرداندن پول، «عودت وجه» را در همین صفحه ثبت کن";
            return RedirectToAction("Details", new { id });
        }
    }
}
