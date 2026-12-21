using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Caching;
using Ghaforv3.Models;

namespace Ghaforv3.Helpers
{
    // تنظیمات ذخیره‌شده در دیتابیس (جدول Settings)؛ چند دقیقه در حافظه کش می‌شود.
    // اگر مقداری در دیتابیس نبود، Site به appSettings در Web.config برمی‌گردد.
    public static class ShopSettings
    {
        private const string CacheKey = "shop-settings";

        private static Dictionary<string, string> Load()
        {
            var cached = HttpRuntime.Cache[CacheKey] as Dictionary<string, string>;
            if (cached != null) return cached;
            Dictionary<string, string> data;
            TimeSpan life;
            try
            {
                using (var db = new Ghaforv3Db()) data = db.Settings.ToDictionary(s => s.Name, s => s.Value);
                life = TimeSpan.FromMinutes(2);
            }
            catch (Exception)
            {
                data = new Dictionary<string, string>();    // دیتابیس در دسترس نبود؛ مقدارهای Web.config
                life = TimeSpan.FromSeconds(20);
            }
            HttpRuntime.Cache.Insert(CacheKey, data, null, DateTime.UtcNow.Add(life), Cache.NoSlidingExpiration);
            return data;
        }

        public static string Get(string name)
        {
            string v;
            return Load().TryGetValue(name, out v) ? v : null;
        }

        public static void Save(Ghaforv3Db db, string name, string value)
        {
            var s = db.Settings.Find(name);
            if (s == null) db.Settings.Add(new Setting { Name = name, Value = value });
            else s.Value = value;
        }

        public static void Invalidate() { HttpRuntime.Cache.Remove(CacheKey); }
    }
}
