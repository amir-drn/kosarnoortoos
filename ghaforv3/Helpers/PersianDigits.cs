using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Mvc;

namespace Ghaforv3.Helpers
{
    // تبدیل خودکار رقم‌های انگلیسی «متن صفحه» به فارسی، در همهٔ صفحه‌های سایت و پنل مدیریت.
    // فقط متنِ دیده‌شده تبدیل می‌شود؛ این‌ها دست نمی‌خورند:
    //   • مقدار attributeها (value، href، src، data-*، ...) و آدرس‌ها
    //   • داخل <script> و <style> و <textarea> و کامنت HTML
    //   • موجودیت‌های HTML مثل &#39;
    //   • هر عنصری که dir="ltr" یا data-keep داشته باشد (کد محصول، کد رهگیری، ایمیل، شماره‌های لاتین)
    // برای حفظ رقم انگلیسی در یک جا: روی تگ، dir="ltr" یا data-keep بگذار.
    public static class PersianDigits
    {
        private static readonly HashSet<string> Void = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr" };
        private static readonly HashSet<string> Raw = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "script", "style", "textarea" };
        private static readonly Regex NameRx = new Regex(@"^<(/?)([A-Za-z][A-Za-z0-9:-]*)", RegexOptions.Compiled);
        private static readonly Regex KeepRx = new Regex(@"\sdir\s*=\s*[""']?ltr|\sdata-keep\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex EntityRx = new Regex(@"&#?\w+;", RegexOptions.Compiled);

        private static void AppendDigits(StringBuilder sb, string s, int start, int length)
        {
            for (int i = start; i < start + length; i++)
            {
                char ch = s[i];
                sb.Append(ch >= '0' && ch <= '9' ? (char)('\u06F0' + (ch - '0')) : ch);
            }
        }

        private static void AppendText(StringBuilder sb, string seg)
        {
            int last = 0;
            foreach (Match m in EntityRx.Matches(seg))
            {
                AppendDigits(sb, seg, last, m.Index - last);
                sb.Append(m.Value);                      // &#39; و مشابه بدون تغییر
                last = m.Index + m.Length;
            }
            AppendDigits(sb, seg, last, seg.Length - last);
        }

        public static string Convert(string html)
        {
            if (string.IsNullOrEmpty(html)) return html;
            var sb = new StringBuilder(html.Length + 64);
            int i = 0, n = html.Length, depth = 0;
            string keep = null;
            while (i < n)
            {
                if (html[i] == '<')
                {
                    if (string.CompareOrdinal(html, i, "<!--", 0, 4) == 0)
                    {
                        int e = html.IndexOf("-->", i + 4, StringComparison.Ordinal);
                        e = e < 0 ? n : e + 3;
                        sb.Append(html, i, e - i); i = e; continue;
                    }
                    int j = i + 1; char q = '\0';
                    while (j < n)
                    {
                        char ch = html[j];
                        if (q != '\0') { if (ch == q) q = '\0'; }
                        else if (ch == '"' || ch == '\'') q = ch;
                        else if (ch == '>') break;
                        j++;
                    }
                    int end = Math.Min(j, n - 1);
                    var tag = html.Substring(i, end - i + 1);
                    sb.Append(tag); i = end + 1;

                    var m = NameRx.Match(tag);
                    if (!m.Success) continue;
                    bool closing = m.Groups[1].Value == "/";
                    var name = m.Groups[2].Value.ToLowerInvariant();
                    bool selfClose = tag.EndsWith("/>", StringComparison.Ordinal);

                    if (!closing && !selfClose && Raw.Contains(name))
                    {
                        int k = html.IndexOf("</" + name, i, StringComparison.OrdinalIgnoreCase);
                        if (k < 0) k = n;
                        sb.Append(html, i, k - i); i = k; continue;       // داخل script/style/textarea دست نمی‌زنیم
                    }
                    if (Void.Contains(name) || selfClose) continue;

                    if (keep == null)
                    {
                        if (!closing && KeepRx.IsMatch(tag)) { keep = name; depth = 1; }
                    }
                    else if (name == keep)
                    {
                        if (closing) { depth--; if (depth == 0) keep = null; }
                        else depth++;
                    }
                }
                else
                {
                    int j = html.IndexOf('<', i);
                    if (j < 0) j = n;
                    var seg = html.Substring(i, j - i);
                    if (keep != null) sb.Append(seg); else AppendText(sb, seg);
                    i = j;
                }
            }
            return sb.ToString();
        }
    }

    // برای اکشن یا کنترلری که نمی‌خواهی اعدادش تبدیل شود
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class NoPersianDigitsAttribute : Attribute { }

    // فیلتر سراسری: خروجی HTML صفحه‌های کامل (نه JSON، نه فایل، نه child action) را قبل از ارسال تبدیل می‌کند
    public sealed class PersianDigitsAttribute : ActionFilterAttribute
    {
        private const string SkipKey = "persian-digits-skip";

        // ResultExecutingContext به ActionDescriptor دسترسی ندارد؛ پس «خاموش بودن» را اینجا می‌خوانیم و در Items نگه می‌داریم
        public override void OnActionExecuting(ActionExecutingContext ctx)
        {
            if (ctx.IsChildAction) return;
            bool skip = ctx.ActionDescriptor.IsDefined(typeof(NoPersianDigitsAttribute), true) ||
                        ctx.ActionDescriptor.ControllerDescriptor.IsDefined(typeof(NoPersianDigitsAttribute), true);
            ctx.HttpContext.Items[SkipKey] = skip;
        }

        public override void OnResultExecuting(ResultExecutingContext ctx)
        {
            if (ctx.IsChildAction || !(ctx.Result is ViewResult)) return;
            var skipValue = ctx.HttpContext.Items[SkipKey];
            if (skipValue is bool && (bool)skipValue) return;
            var resp = ctx.HttpContext.Response;
            resp.Filter = new DigitsStream(resp.Filter, resp.ContentEncoding ?? Encoding.UTF8);
        }

        // کل خروجی را نگه می‌دارد و هنگام بسته شدن، یک‌جا تبدیل و ارسال می‌کند
        private sealed class DigitsStream : Stream
        {
            private readonly Stream inner;
            private readonly Encoding encoding;
            private readonly MemoryStream buffer = new MemoryStream();
            private bool closed;

            public DigitsStream(Stream inner, Encoding encoding) { this.inner = inner; this.encoding = encoding; }

            public override bool CanRead { get { return false; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return true; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override int Read(byte[] b, int o, int c) { throw new NotSupportedException(); }
            public override long Seek(long o, SeekOrigin s) { throw new NotSupportedException(); }
            public override void SetLength(long v) { throw new NotSupportedException(); }
            public override void Write(byte[] b, int o, int c) { buffer.Write(b, o, c); }
            public override void Flush() { }          // تا پایان کار چیزی ارسال نمی‌شود

            public override void Close()
            {
                if (!closed)
                {
                    closed = true;
                    var bytes = encoding.GetBytes(PersianDigits.Convert(encoding.GetString(buffer.ToArray())));
                    inner.Write(bytes, 0, bytes.Length);
                    inner.Flush();
                    inner.Close();
                }
                base.Close();
            }
        }
    }
}
