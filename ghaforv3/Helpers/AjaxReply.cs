using System.Collections.Generic;
using System.Web.Mvc;
using System.Web.Routing;

namespace Ghaforv3.Helpers
{
    // یک اکشن هم برای فرم معمولی (پیام + ریدایرکت) و هم برای AJAX (JSON) جواب می‌دهد.
    // اگر مرورگر جاوااسکریپت نداشته باشد، همان رفتار قبلی (ریدایرکت) کار می‌کند.
    //
    // مثال:  return this.Reply(true, "برند حذف شد", RedirectToAction("Index"));
    //        return this.Reply(true, "ذخیره شد", null, new { id = 5 });   // فقط AJAX
    public static class AjaxReply
    {
        public static bool IsAjax(this Controller c)
        {
            return c.Request != null && c.Request.IsAjaxRequest();
        }

        public static ActionResult Reply(this Controller c, bool ok, string message, ActionResult fallback, object data = null)
        {
            if (!c.IsAjax())
            {
                if (!string.IsNullOrEmpty(message)) c.TempData[ok ? "ok" : "err"] = message;
                return fallback;
            }

            // Dictionary<string, object> (نه RouteValueDictionary) تا JavaScriptSerializer آن را درست به JSON تبدیل کند
            var body = new Dictionary<string, object>();
            if (data != null)
                foreach (var kv in new RouteValueDictionary(data)) body[kv.Key] = kv.Value;
            body["ok"] = ok;
            body["message"] = message;

            return new JsonResult { Data = body, JsonRequestBehavior = JsonRequestBehavior.DenyGet, MaxJsonLength = int.MaxValue };
        }
    }
}
