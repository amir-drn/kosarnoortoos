using System.Web;
using System.Web.Mvc;

namespace Ghaforv3
{
    public class FilterConfig
    {
        public static void RegisterGlobalFilters(GlobalFilterCollection filters)
        {
            filters.Add(new HandleErrorAttribute());
            filters.Add(new Ghaforv3.Helpers.PersianDigitsAttribute());     // رقم‌های متن صفحه‌ها فارسی شود
        }
    }
}
