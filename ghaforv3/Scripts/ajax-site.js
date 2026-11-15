// غفوریان - AJAX بخش‌های فروشگاه: صفحهٔ سبد خرید و لیست محصولات
// بعد از ajax-core.js و site.js بارگذاری می‌شود. بدون کد inline.
// نکته: افزودن به سبد، علاقه‌مندی (قلب) و پیشنهاد زندهٔ جستجو از قبل AJAX بودند و در site.js هستند.
(function () {
    'use strict';
    var d = document;
    var GH = window.GH;
    if (!GH || !window.fetch) return;
    var each = GH.each;

    // ================= صفحهٔ سبد خرید: کم/زیاد کردن تعداد و حذف، بدون بارگذاری دوباره =================
    var wrap = d.getElementById('cartWrap');
    if (wrap) {
        var text = function (sel, value) {
            var n = wrap.querySelector(sel);
            if (n && value !== null && value !== undefined) n.textContent = value;
        };

        // جمع‌ها و عدد سبد را با اعداد تازهٔ سرور به‌روز می‌کند
        var paintSummary = function (r) {
            text('[data-role="sub"]', r.subtotal);
            text('[data-role="ship"]', r.shipping);
            text('[data-role="total"]', r.total);
            var hint = wrap.querySelector('[data-role="hint"]');
            if (hint) { hint.textContent = r.hint || ''; hint.hidden = !r.hint; }
            var head = d.getElementById('cartCount');
            if (head) head.textContent = r.countText + ' کالا';
            GH.setBadge(r.count);
        };

        // وقتی آخرین کالا حذف شد، همان حالت «سبد خالی» صفحه نمایش داده می‌شود
        var showEmpty = function () {
            var box = d.createElement('div'); box.className = 'empty';
            var icon = d.createElement('div'); icon.textContent = '🛒';
            var p = d.createElement('p'); p.textContent = 'سبد خرید شما خالی است.';
            var a = d.createElement('a'); a.className = 'btn'; a.textContent = 'رفتن به فروشگاه';
            a.href = wrap.getAttribute('data-shop') || '/';
            box.appendChild(icon); box.appendChild(p); box.appendChild(a);
            if (wrap.parentNode) wrap.parentNode.replaceChild(box, wrap);
        };

        wrap.addEventListener('click', function (e) {
            var btn = e.target.closest ? e.target.closest('form[data-cart] button') : null;
            if (!btn) return;
            e.preventDefault();
            var form = btn.form, row = btn.closest('.citem');
            if (!form || !row || form._busy) return;

            var fd = new FormData(form);
            if (form.getAttribute('data-cart') === 'update') fd.set('qty', btn.value);   // دکمه‌ای که زده شد
            form._busy = true; row.classList.add('is-busy');

            GH.send(form.getAttribute('action'), fd).then(function (res) {
                form._busy = false; row.classList.remove('is-busy');
                var r = res.data;
                if (!res.ok || !r) { if (r && r.message) GH.say(r.message, true); return; }
                if (r.message) GH.say(r.message);

                if (r.qty > 0) {
                    // همین ردیف: تعداد و قیمت ردیف (و مقدار دکمه‌های + و −) تازه می‌شود
                    var q = row.querySelector('.qn'); if (q) q.textContent = r.qtyText;
                    var line = row.querySelector('[data-role="line"]'); if (line) line.textContent = r.lineTotal;
                    var plus = row.querySelector('[data-plus]'); if (plus) plus.value = r.qty + 1;
                    var minus = row.querySelector('[data-minus]'); if (minus) minus.value = r.qty - 1;
                } else {
                    GH.remove(row, function () { if (!r.lines) showEmpty(); });
                }
                paintSummary(r);
            });
        });
    }

    // ================= لیست محصولات: فیلتر، مرتب‌سازی، دسته و صفحه‌بندی بدون بارگذاری دوباره =================
    var head = d.getElementById('shopHead'), chips = d.getElementById('shopChips'), main = d.getElementById('shopMain');
    var form = d.querySelector('form.filters');
    if (head && chips && main && form && window.history && history.pushState && window.URLSearchParams) {
        var seq = 0;
        var loggedIn = d.body.getAttribute('data-auth') === '1';

        // آدرس جدا برای درخواست AJAX تا مرورگر آن را جای صفحهٔ کامل در کش نگذارد (دکمهٔ «بازگشت» خراب نشود)
        var ajaxUrl = function (url) { return url + (url.indexOf('?') < 0 ? '?' : '&') + '_ajax=1'; };

        // قلب‌ها فقط برای کارت‌های تازه دوباره رنگ می‌شوند (site.js فقط یک بار موقع بارگذاری این کار را می‌کند)
        var paintHearts = function (root) {
            var hearts = root.querySelectorAll('.heart[data-wish]');
            var url = d.body.getAttribute('data-wish-ids');
            if (!hearts.length || !loggedIn || !url) return;
            fetch(url, { credentials: 'same-origin' }).then(function (r) { return r.json(); }).then(function (res) {
                if (!res || !res.ids) return;
                var set = {}; res.ids.forEach(function (i) { set[i] = true; });
                each(hearts, function (h) {
                    var on = !!set[h.getAttribute('data-wish')];
                    h.classList.toggle('on', on);
                    h.setAttribute('aria-pressed', on ? 'true' : 'false');
                });
            }).catch(function () { });
        };

        // کارت‌های تازه کلاس reveal دارند (مخفی تا انیمیشن ظاهر شدن)؛ همان کاری که site.js با IntersectionObserver می‌کند
        var prepare = function (root) {
            each(root.querySelectorAll('.grid'), function (g) {
                each(g.children, function (c, i) { c.style.setProperty('--i', i % 4); });
            });
            void root.offsetWidth;
            each(root.querySelectorAll('.reveal'), function (el) {
                el.classList.add('in');
                el.addEventListener('transitionend', function done(ev) {
                    if (ev.target !== el) return;
                    el.classList.remove('reveal', 'in');
                    el.removeEventListener('transitionend', done);
                });
            });
            paintHearts(root);
        };

        var field = function (name, value) {
            var f = form.elements[name];
            if (f) f.value = value;
        };

        // بعد از جابه‌جایی با لینک دسته/صفحه، فیلدهای فرم و کادر جستجوی بالای سایت با آدرس جدید هماهنگ می‌شوند
        var syncForm = function (url) {
            var u = new URL(url, window.location.origin), q = u.searchParams;
            var m = u.pathname.match(/\/shop\/([^\/]+)/i);
            field('category', m ? decodeURIComponent(m[1]) : (q.get('category') || ''));
            field('q', q.get('q') || '');
            field('sort', q.get('sort') || 'newest');
            field('brand', q.get('brand') || '');
            field('min', q.get('min') || '');
            field('max', q.get('max') || '');
            var stock = form.querySelector('input[name="instock"]');
            if (stock) stock.checked = q.get('instock') === 'true';
            each(d.querySelectorAll('.search input[type=search],.dk-search input[type=search]'), function (i) { i.value = q.get('q') || ''; });
        };

        var slot = function (box, name) { return box.querySelector('[data-slot="' + name + '"]'); };

        var swap = function (html, url) {
            var box = d.createElement('div'); box.innerHTML = html;
            var h = slot(box, 'head'), c = slot(box, 'chips'), m = slot(box, 'main'), t = slot(box, 'title');
            if (!h || !c || !m) { window.location.href = url; return; }     // پاسخ غیرمنتظره؛ مثل قبل کل صفحه باز شود
            head.innerHTML = h.innerHTML;
            chips.innerHTML = c.innerHTML;
            main.innerHTML = m.innerHTML;
            if (t) d.title = t.getAttribute('data-title') + ' - غفوریان';
            prepare(main);
            syncForm(url);
        };

        var load = function (url, push) {
            var my = ++seq;
            d.documentElement.classList.add('shop-loading');
            GH.get(ajaxUrl(url)).then(function (html) {
                if (my !== seq || html === null) return;       // درخواست جدیدتری فرستاده شده است
                swap(html, url);
                if (push) history.pushState({ shop: 1 }, '', url);
                var r = head.getBoundingClientRect();
                if (r.top < 0) window.scrollTo({ top: Math.max(0, r.top + window.pageYOffset - 70), behavior: 'smooth' });
            }).catch(function () {
                window.location.href = url;                    // اگر AJAX شکست خورد، رفتار قدیمی (بارگذاری کامل)
            }).then(function () {
                if (my === seq) d.documentElement.classList.remove('shop-loading');
            });
        };

        var formUrl = function () {
            var params = new URLSearchParams();
            new FormData(form).forEach(function (v, k) {
                v = String(v).trim();
                if (v === '' || (k === 'sort' && v === 'newest')) return;
                params.append(k, v);
            });
            var qs = params.toString();
            return form.getAttribute('action') + (qs ? '?' + qs : '');
        };

        history.replaceState({ shop: 1 }, '', window.location.href);    // ورودی اول تاریخچه هم برای «بازگشت» علامت بخورد

        // لینک دسته‌ها و شمارهٔ صفحه‌ها
        d.addEventListener('click', function (e) {
            if (e.defaultPrevented || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey || e.button) return;
            var a = e.target.closest ? e.target.closest('#shopChips a, #shopMain .pager a') : null;
            if (!a || !a.getAttribute('href')) return;
            e.preventDefault();
            load(a.pathname + a.search, true);
        });

        // دکمهٔ «اعمال فیلتر» یا Enter در کادر قیمت
        form.addEventListener('submit', function (e) { e.preventDefault(); load(formUrl(), true); });

        // مرتب‌سازی، برند و «فقط موجود»: site.js با تغییر آن‌ها کل فرم را submit می‌کرد.
        // این شنونده در مرحلهٔ capture زودتر اجرا می‌شود و جلوی آن را می‌گیرد.
        d.addEventListener('change', function (e) {
            var t = e.target;
            if (!t || !t.hasAttribute || !t.hasAttribute('data-autosubmit') || t.form !== form) return;
            e.stopPropagation();
            load(formUrl(), true);
        }, true);

        // دکمهٔ بازگشت / جلو مرورگر
        window.addEventListener('popstate', function (e) {
            if (e.state && e.state.shop) load(window.location.pathname + window.location.search, false);
        });
    }
})();
