using System;
using System.Linq;
using System.Web.Mvc;
using Ghaforv3.Helpers;
using Ghaforv3.Models;
using Ghaforv3.Security;

namespace Ghaforv3.Controllers
{
    public class CheckoutController : ShopController
    {
        private CheckoutVm Build(Cart cart, int addressId, AddressForm form, byte shipMode = 0, string carrier = null, string shipNote = null)
        {
            var me = Me;
            var subtotal = cart.Total;
            var addresses = db.Addresses.Where(a => a.UserId == me.Id).OrderByDescending(a => a.Id).ToList();
            var vm = new CheckoutVm
            {
                Cart = cart, Addresses = addresses,
                AddressId = addressId > 0 ? addressId : (addresses.Count > 0 ? addresses[0].Id : 0),
                NewAddress = form ?? new AddressForm { Receiver = me.FullName, Phone = me.Mobile },
                Subtotal = subtotal
            };
            vm.IsFree = Site.IsFreeShipping(subtotal);
            vm.ShipMode = Site.ResolveMode(subtotal, shipMode);
            vm.Shipping = Site.ShippingCost(subtotal, vm.ShipMode);
            vm.Total = subtotal + vm.Shipping;
            vm.PrepayFee = Site.ShippingFee; vm.PrepayEnabled = Site.PrepayEnabled; vm.PostpayEnabled = Site.PostpayEnabled;
            vm.Carriers = Site.Carriers; vm.ShippingInfo = Site.ShippingInfo;
            vm.Carrier = carrier; vm.ShipNote = shipNote;
            vm.HasCustom = cart.HasCustom; vm.CustomOnly = cart.AllCustom;
            vm.CustomPriceText = Site.CustomPriceText; vm.CustomInvoiceText = Site.CustomInvoiceText;
            if (vm.CustomOnly) { vm.IsFree = false; vm.Shipping = 0; vm.Total = 0; }     // فقط کالای سفارشی: مبلغی گرفته نمی‌شود
            return vm;
        }

        public ActionResult Index()
        {
            OrderService.ReleaseExpired(db);
            var cart = CartStore.Get(Session);
            CartStore.Sync(db, cart);
            if (cart.Items.Count == 0) return RedirectToAction("Index", "Cart");
            return View(Build(cart, 0, null));
        }

        [HttpPost, ValidateAntiForgeryToken]
        // پارامتر newAddress با فیلدهای NewAddress.* فرم هم‌نام است (مقایسهٔ بدون حساسیت به حروف)
        public ActionResult Place(int addressId, AddressForm newAddress, byte shipMode = 0, string carrier = null, string shipNote = null)
        {
            var me = Me;
            var cart = CartStore.Get(Session);
            CartStore.Sync(db, cart);
            if (cart.Items.Count == 0) return RedirectToAction("Index", "Cart");

            if (LoginThrottle.Hit("order", me.Id.ToString(), 10, TimeSpan.FromMinutes(10)))
            {
                ModelState.AddModelError("", "تعداد سفارش‌های پشت‌سرهم زیاد بود؛ چند دقیقه بعد دوباره امتحان کن");
                return View("Index", Build(cart, addressId, null));
            }

            // ---- روش ارسال: فقط از بین شرکت‌هایی که مدیر تعریف کرده؛ «سایر» با توضیح ----
            carrier = (carrier ?? "").Trim(); shipNote = (shipNote ?? "").Trim();
            string shipError = null;
            bool other = carrier == "__other";
            bool customOnly = cart.AllCustom;      // فقط کالای سفارشی: انتخاب شرکت حمل اختیاری است (هنگام تماس هماهنگ می‌شود)
            if (shipNote.Length > 300) shipError = "توضیحات ارسال بیشتر از ۳۰۰ کاراکتر است";
            else if (customOnly && carrier.Length == 0) { }
            else if (!other && !Site.Carriers.Contains(carrier)) shipError = "روش ارسال (شرکت حمل) را انتخاب کن";
            else if (other && shipNote.Length < 3) shipError = "برای گزینهٔ «سایر»، روش ارسال دلخواه را در توضیحات بنویس";
            if (shipError != null)
            {
                if (addressId > 0) ModelState.Clear();
                ModelState.AddModelError("", shipError);
                return View("Index", Build(cart, addressId, newAddress, shipMode, carrier, shipNote));
            }
            var carrierName = other ? "سایر" : (carrier.Length == 0 ? null : carrier);

            int aid = addressId;
            if (aid > 0)
            {
                ModelState.Clear();    // فرم آدرس جدید خالی است و نباید خطا بدهد
                // فقط آدرس‌های خود کاربر؛ جلوگیری از دسترسی به آدرس دیگران
                if (!db.Addresses.Any(a => a.Id == aid && a.UserId == me.Id)) return HttpNotFound();
            }
            else
            {
                if (newAddress == null)
                {
                    ModelState.AddModelError("", "اطلاعات آدرس را کامل کن");
                    return View("Index", Build(cart, 0, null));
                }
                newAddress.Phone = Digits.ToEnglish(newAddress.Phone ?? "");
                newAddress.PostalCode = Digits.ToEnglish(newAddress.PostalCode ?? "");
                if (!ModelState.IsValid) return View("Index", Build(cart, 0, newAddress));
                var addr = new Address
                {
                    UserId = me.Id, Receiver = newAddress.Receiver.Trim(), Phone = newAddress.Phone,
                    Province = newAddress.Province.Trim(), City = newAddress.City.Trim(),
                    PostalCode = string.IsNullOrWhiteSpace(newAddress.PostalCode) ? null : newAddress.PostalCode,
                    Details = newAddress.Details.Trim()
                };
                db.Addresses.Add(addr);
                db.SaveChanges();
                aid = addr.Id;
            }

            Order order;
            var error = OrderService.Create(db, me.Id, aid, cart.Items, shipMode, carrierName, shipNote.Length == 0 ? null : shipNote, out order);
            if (error != null)
            {
                ModelState.AddModelError("", error);
                CartStore.Sync(db, cart);
                return View("Index", Build(cart, aid, null, shipMode, carrier, shipNote));
            }

            cart.Items.Clear();      // کالاها در سفارش رزرو شده‌اند
            if (order.TotalAmount <= 0)
            {
                // فقط کالای سفارشی: پرداخت آنلاین ندارد؛ سفارش برای مدیر ثبت شد تا تماس بگیرد
                TempData["ok"] = "سفارش شما ثبت شد. مبلغی از شما دریافت نشد؛ همکاران ما برای هماهنگی با شما تماس می‌گیرند.";
                return RedirectToAction("Details", "Orders", new { id = order.Id });
            }
            return StartPayment(order);
        }
    }
}
