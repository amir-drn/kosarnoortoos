// غفوریان - AJAX پنل مدیریت: ورود از اکسل، گالری عکس، جستجو و صفحه‌بندی لیست‌ها
// بعد از ajax-core.js و admin.js بارگذاری می‌شود. بدون کد inline.
// (حذف‌های ساده مثل حذف محصول/دسته/برند/بنر با صفات data-ajax در خود ویوها انجام می‌شود؛ ajax-core.js)
(function () {
    'use strict';
    var d = document;
    var GH = window.GH;
    if (!GH || !window.fetch) return;
    var each = GH.each;

    // ================= ۱) ورود محصولات از اکسل: آپلود ← پیش‌نمایش ← تأیید، همه در همین صفحه =================
    var imp = d.querySelector('form[data-import]');
    var out = d.getElementById('importResult');
    if (imp && out) {
        var bar = d.getElementById('importBar');
        var pick = imp.querySelector('input[type=file]');
        var go = imp.querySelector('button[type=submit]');

        var setBar = function (v) { if (bar) { bar.hidden = v === null; if (v !== null) bar.value = v; } };

        imp.addEventListener('submit', function (e) {
            e.preventDefault();
            if (imp._busy) return;
            var file = pick.files && pick.files[0];
            if (!file) { GH.say('فایلی انتخاب نشده است', true); return; }
            if (!/\.(xlsx|csv)$/i.test(file.name)) { GH.say('فقط فایل .xlsx یا .csv پذیرفته می‌شود', true); return; }
            var maxMb = parseFloat(pick.getAttribute('data-max-mb')) || 4;
            if (file.size > maxMb * 1024 * 1024) { GH.say('حجم فایل بیشتر از ' + maxMb + ' مگابایت است', true); return; }   // بدون آپلود بی‌خود

            imp._busy = true; go.disabled = true; go.textContent = 'در حال بارگذاری...';
            out.textContent = '';
            setBar(0);
            GH.upload(imp.getAttribute('action'), new FormData(imp), setBar).then(function (res) {
                imp._busy = false; go.disabled = false; go.textContent = 'بارگذاری و پیش‌نمایش';
                setBar(null);
                if (res.html !== undefined && res.html !== null) {
                    out.innerHTML = res.html;                          // تکهٔ HTML پیش‌نمایش از سرور
                    out.scrollIntoView({ behavior: 'smooth', block: 'start' });
                } else if (res.data && res.data.message) {
                    GH.say(res.data.message, true);
                }
            });
        });

        // دکمهٔ «تأیید و ثبت» داخل پیش‌نمایش
        out.addEventListener('submit', function (e) {
            var f = e.target;
            if (!f.hasAttribute || !f.hasAttribute('data-import-confirm')) return;
            e.preventDefault();
            if (f._busy) return;
            f._busy = true; f.classList.add('is-busy');
            GH.send(f.getAttribute('action'), new FormData(f)).then(function (res) {
                f._busy = false; f.classList.remove('is-busy');
                var r = res.data || {};
                if (r.message) GH.say(r.message, !res.ok);
                if (res.ok) {
                    out.textContent = '';
                    var box = d.createElement('div'); box.className = 'a-card';
                    var note = d.createElement('div'); note.className = 'a-flash ok'; note.textContent = r.message || 'ثبت شد';
                    var link = d.createElement('a'); link.className = 'a-btn'; link.textContent = 'مشاهدهٔ محصولات';
                    link.href = r.redirect || '#';
                    box.appendChild(note); box.appendChild(link); out.appendChild(box);
                    imp.reset();
                } else if (r.expired) {
                    out.textContent = '';              // پیش‌نمایش دیگر معتبر نیست؛ باید فایل دوباره بارگذاری شود
                }
            });
        });

        out.addEventListener('click', function (e) {
            var a = e.target.closest ? e.target.closest('[data-import-cancel]') : null;
            if (!a) return;
            e.preventDefault();
            out.textContent = '';
            imp.reset();
        });
    }

    // ================= ۲) گالری عکس محصول =================
    var grid = d.getElementById('galGrid');
    if (grid) {
        var tools = d.getElementById('galTools'), none = d.getElementById('galEmpty');

        var refreshGallery = function () {
            var n = grid.querySelectorAll('[data-img]').length;
            if (tools) tools.hidden = n === 0;
            if (none) none.hidden = n !== 0;
        };

        // حذف تکی / انتخاب‌شده‌ها / همه (فرم و دکمه‌ها data-ajax هستند؛ سرور شناسهٔ حذف‌شده‌ها را برمی‌گرداند)
        d.addEventListener('gh:done', function (e) {
            var r = e.detail && e.detail.data;
            if (!r || !e.detail.ok) return;
            if (r.removed) r.removed.forEach(function (id) {
                var n = grid.querySelector('[data-img="' + id + '"]');
                if (n) GH.remove(n, refreshGallery);
            });
            if (r.all) each(grid.querySelectorAll('[data-img]'), function (n) { GH.remove(n, refreshGallery); });
        });

        // ساخت کارت یک عکس تازه (همان ساختار ویو Images.cshtml)
        var card = function (im) {
            var box = d.createElement('div'); box.className = 'a-gimg'; box.setAttribute('data-img', im.id);
            var lab = d.createElement('label'); lab.className = 'a-pick';
            var cb = d.createElement('input'); cb.type = 'checkbox'; cb.name = 'ids'; cb.value = im.id;
            lab.appendChild(cb); lab.appendChild(d.createTextNode(' انتخاب'));
            var img = d.createElement('img'); img.src = im.url; img.alt = '';
            var del = d.createElement('button'); del.type = 'submit'; del.className = 'a-btn sm danger'; del.textContent = 'حذف';
            del.setAttribute('formaction', im.del);
            del.setAttribute('data-confirm', 'این عکس حذف شود؟');
            del.setAttribute('data-ajax', '');
            del.setAttribute('data-fields', '');            // فقط توکن؛ شناسه‌ها در آدرس‌اند
            box.appendChild(lab); box.appendChild(img); box.appendChild(del);
            return box;
        };

        var up = d.querySelector('form[data-gallery-upload]');
        if (up) {
            var galBar = d.getElementById('galBar');
            var files = up.querySelector('input[type=file]');
            var upBtn = up.querySelector('button[type=submit]');
            up.addEventListener('submit', function (e) {
                e.preventDefault();
                if (up._busy) return;
                if (!files.files || !files.files.length) { GH.say('فایلی انتخاب نشده است', true); return; }
                up._busy = true; upBtn.disabled = true;
                if (galBar) { galBar.hidden = false; galBar.value = 0; }
                GH.upload(up.getAttribute('action'), new FormData(up), function (p) { if (galBar) galBar.value = p; }).then(function (res) {
                    up._busy = false; upBtn.disabled = false;
                    if (galBar) galBar.hidden = true;
                    var r = res.data || {};
                    if (r.message) GH.say(r.message, !res.ok);
                    if (res.ok && r.images) {
                        r.images.forEach(function (im) { grid.appendChild(card(im)); });
                        up.reset();
                        refreshGallery();
                    }
                });
            });
        }
    }

    // ================= ۳) لیست‌ها: جستجوی زنده، تب‌ها و صفحه‌بندی بدون بارگذاری دوباره =================
    // کل صفحه از سرور خوانده می‌شود (لِی‌اوت پنل سبک است) و فقط بدنهٔ اصلی عوض می‌شود.
    var main = d.querySelector('main.a-main');
    var search = d.querySelector('form.a-search');
    if (main && window.history && history.pushState && (search || main.querySelector('.a-pager,.a-tabs'))) {
        var seq = 0;

        var swapMain = function (html, url) {
            var doc = new DOMParser().parseFromString(html, 'text/html');
            var fresh = doc.querySelector('main.a-main');
            if (!fresh) { window.location.href = url; return; }
            each(main.querySelectorAll('.a-flash'), function (n) { n.parentNode.removeChild(n); });
            var oldForm = main.querySelector('form.a-search'), newForm = fresh.querySelector('form.a-search');
            if (oldForm && newForm) {
                // کادر جستجو دست نمی‌خورد تا هنگام تایپ، فوکوس و مکان‌نما نپرد؛ فقط بقیهٔ محتوا عوض می‌شود
                while (oldForm.nextSibling) main.removeChild(oldForm.nextSibling);
                for (var n = newForm.nextSibling; n; n = n.nextSibling) main.appendChild(d.importNode(n, true));
            } else {
                main.innerHTML = fresh.innerHTML;
            }
            if (doc.title) d.title = doc.title;
        };

        // push: true ← ورودی جدید تاریخچه | false ← جایگزین ورودی فعلی (تایپ زنده) | 'none' ← بدون تغییر تاریخچه
        var softLoad = function (url, push) {
            var my = ++seq;
            main.setAttribute('aria-busy', 'true');
            GH.get(url).then(function (html) {
                if (my !== seq || html === null) return;
                swapMain(html, url);
                if (push === true) history.pushState({ list: 1 }, '', url);
                else if (push === false) history.replaceState({ list: 1 }, '', url);
            }).catch(function () {
                window.location.href = url;
            }).then(function () {
                if (my === seq) main.removeAttribute('aria-busy');
            });
        };

        // بعد از حذف یک ردیف (data-refresh) لیست همین صفحه دوباره خوانده می‌شود تا شمارنده و صفحه‌بندی درست شوند
        GH.refresh = function () { softLoad(window.location.pathname + window.location.search, 'none'); };

        history.replaceState({ list: 1 }, '', window.location.href);

        var searchUrl = function () {
            var input = search.querySelector('input[type=search]');
            var q = input ? input.value.trim() : '';
            return search.getAttribute('action') + (q ? '?q=' + encodeURIComponent(q) : '');
        };

        if (search) {
            var timer = 0;
            var box = search.querySelector('input[type=search]');
            if (box) box.addEventListener('input', function () {
                clearTimeout(timer);
                timer = setTimeout(function () { softLoad(searchUrl(), false); }, 350);
            });
            search.addEventListener('submit', function (e) {
                e.preventDefault();
                clearTimeout(timer);
                softLoad(searchUrl(), true);
            });
        }

        main.addEventListener('click', function (e) {
            if (e.defaultPrevented || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey || e.button) return;
            var a = e.target.closest ? e.target.closest('.a-pager a,.a-tabs a') : null;
            if (!a || !a.getAttribute('href')) return;
            e.preventDefault();
            softLoad(a.pathname + a.search, true);
        });

        window.addEventListener('popstate', function (e) {
            if (e.state && e.state.list) softLoad(window.location.pathname + window.location.search, 'none');
        });
    }
})();
