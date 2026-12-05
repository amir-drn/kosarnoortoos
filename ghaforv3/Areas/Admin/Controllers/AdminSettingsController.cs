using System.Globalization;
using System.Web.Mvc;
using Ghaforv3.Helpers;
using Ghaforv3.Models;
using Ghaforv3.Security;

namespace Ghaforv3.Areas.Admin.Controllers
{
    // تنظیمات ارسال: فقط سوپر ادمین (روی قیمت نهایی سفارش‌ها اثر دارد)
    public class AdminSettingsController : BaseAdminController
    {
        private static string Num(decimal d) { return decimal.Round(d, 0).ToString("0", CultureInfo.InvariantCulture); }

        private static bool TryMoney(string s, out decimal v)
        {
            v = 0;
            if (string.IsNullOrWhiteSpace(s)) return true;      // خالی = ۰
            s = Digits.ToEnglish(s).Replace(",", "").Replace("\u066C", "").Replace("\u060C", "").Replace("تومان", "").Replace(" ", "");
            return decimal.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) && v >= 0 && v <= 100000000000m;
        }

        public ActionResult Index()
        {
            if (Me.Role != 2) return new HttpStatusCodeResult(403);
            return View(new ShippingSettingsVm
            {
                ShippingFee = Num(Site.ShippingFee), FreeShippingFrom = Num(Site.FreeShippingFrom),
                Prepay = Site.PrepayEnabled, Postpay = Site.PostpayEnabled,
                Carriers = string.Join("\n", Site.Carriers), ShippingInfo = Site.ShippingInfo,
                CustomPriceText = Site.CustomPriceText, CustomInvoiceText = Site.CustomInvoiceText
            });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Save(ShippingSettingsVm m)
        {
            if (Me.Role != 2) return new HttpStatusCodeResult(403);
            decimal fee, free;
            if (!TryMoney(m.ShippingFee, out fee)) ModelState.AddModelError("ShippingFee", "مبلغ هزینهٔ ارسال معتبر نیست");
            if (!TryMoney(m.FreeShippingFrom, out free)) ModelState.AddModelError("FreeShippingFrom", "مبلغ ارسال رایگان معتبر نیست");
            if (!m.Prepay && !m.Postpay) ModelState.AddModelError("", "حداقل یکی از «پیش‌کرایه» یا «پس‌کرایه» باید فعال باشد");
            var carrierErr = ProductOptions.Validate(m.Carriers);
            if (carrierErr != null) ModelState.AddModelError("Carriers", carrierErr);
            var carriers = ProductOptions.Normalize(m.Carriers);
            if (carriers == null) ModelState.AddModelError("Carriers", "حداقل یک شرکت حمل لازم است");
            if (!ModelState.IsValid) return View("Index", m);

            ShopSettings.Save(db, "ShippingFee", Num(fee));
            ShopSettings.Save(db, "FreeShippingFrom", Num(free));
            ShopSettings.Save(db, "ShippingPrepay", m.Prepay ? "1" : "0");
            ShopSettings.Save(db, "ShippingPostpay", m.Postpay ? "1" : "0");
            ShopSettings.Save(db, "ShippingCarriers", carriers);
            ShopSettings.Save(db, "ShippingInfo", string.IsNullOrWhiteSpace(m.ShippingInfo) ? "" : m.ShippingInfo.Trim());      // خالی = متن پیش‌فرض
            ShopSettings.Save(db, "CustomPriceText", string.IsNullOrWhiteSpace(m.CustomPriceText) ? "" : m.CustomPriceText.Trim());          // خالی = «تماس بگیرید»
            ShopSettings.Save(db, "CustomInvoiceText", string.IsNullOrWhiteSpace(m.CustomInvoiceText) ? "" : m.CustomInvoiceText.Trim());    // خالی = متن پیش‌فرض
            db.SaveChanges();
            ShopSettings.Invalidate();
            TempData["ok"] = "تنظیمات ذخیره شد";
            return RedirectToAction("Index");
        }
    }
}
