// غفوریان - هستهٔ مشترک AJAX (هم سایت، هم پنل مدیریت)
// نکته: مثل site.js هیچ کد inline ندارد تا Content-Security-Policy سخت‌گیر بماند.
//
// فرم یا دکمه‌ای که این صفات را داشته باشد، بدون بارگذاری دوبارهٔ صفحه ارسال می‌شود:
//   data-ajax            فرم (یا دکمهٔ دارای formaction) با fetch ارسال شود
//   data-remove="سلکتور" بعد از موفقیت، نزدیک‌ترین عنصر با این سلکتور حذف شود؛ «this» یعنی خود دکمه
//                        (چند سلکتور را با ویرگول جدا کن)
//   data-refresh         بعد از موفقیت، لیست صفحه دوباره (بدون بارگذاری کامل) خوانده شود (ajax-admin.js)
//   data-clear="سلکتور"  بعد از موفقیت، مقدار این فیلدها خالی شود
//   data-fields="A,B"    فقط توکن امنیتی + همین فیلدهای فرم ارسال شود (به‌جای کل فرم)
//   data-follow          اگر پاسخ آدرس redirect داشت، به آن برود
// پاسخ سرور باید JSON باشد: { ok: true/false, message: "..." , ...}  (کنترلر: this.Reply(...))
(function () {
    'use strict';
    var d = document;
    var GH = window.GH = window.GH || {};
    var each = GH.each = function (list, fn) { Array.prototype.forEach.call(list, fn); };

    // ---------- پیام کوتاه (همان #toast صفحه) ----------
    var toastTimer;
    GH.say = function (text, isErr) {
        var t = d.getElementById('toast');
        if (!t || !text) return;
        t.textContent = text;
        t.classList.toggle('err', !!isErr);
        t.classList.add('show');
        clearTimeout(toastTimer);
        toastTimer = setTimeout(function () { t.classList.remove('show'); }, isErr ? 4500 : 2800);
    };

    // عدد روی آیکن سبد
    GH.setBadge = function (n) {
        each(d.querySelectorAll('.cart-count'), function (b) {
            b.textContent = Number(n).toLocaleString('fa-IR');
            b.hidden = n <= 0;
        });
    };

    // ---------- مدیریت خطاهای مشترک ----------
    var STATUS = {
        400: 'درخواست نامعتبر بود',
        401: 'نشست تمام شده؛ دوباره وارد شو',
        403: 'نشست منقضی شده؛ صفحه را دوباره بارگذاری کن',
        404: 'پیدا نشد (شاید قبلاً حذف شده)'
    };
    function isLogin(url) { return /\/(account\/login|login)(\/|\?|$)/i.test(url || ''); }

    // اگر نشست تمام شده باشد، سرور به صفحهٔ ورود ریدایرکت می‌کند و fetch آن را دنبال می‌کند
    function sessionEnded(url) {
        GH.say('نشست تمام شده؛ دوباره وارد شو', true);
        setTimeout(function () { window.location.href = url; }, 1300);
    }

    // ---------- ارسال POST ----------
    // خروجی همیشه { ok, data, html } است و خطاها خودشان پیام نشان می‌دهند (Promise رد نمی‌شود)
    GH.send = function (url, body) {
        return fetch(url, {
            method: 'POST', credentials: 'same-origin', body: body,
            headers: { 'X-Requested-With': 'XMLHttpRequest' }
        }).then(function (r) {
            if (r.redirected) {
                if (isLogin(r.url)) sessionEnded(r.url); else GH.say('خطایی رخ داد؛ دوباره تلاش کن', true);
                return { ok: false, data: null };
            }
            if (!r.ok) { GH.say(STATUS[r.status] || 'خطای سرور؛ دوباره تلاش کن', true); return { ok: false, data: null }; }
            var type = r.headers.get('Content-Type') || '';
            if (type.indexOf('json') >= 0) return r.json().then(function (j) { return { ok: !!j.ok, data: j }; });
            return r.text().then(function (h) { return { ok: true, html: h, data: null }; });
        }).catch(function () {
            GH.say('خطا در ارتباط با سرور', true);
            return { ok: false, data: null };
        });
    };

    // ---------- ارسال فایل با نوار پیشرفت (fetch نوار پیشرفت آپلود ندارد؛ پس XMLHttpRequest) ----------
    GH.upload = function (url, body, onProgress) {
        return new Promise(function (resolve) {
            var x = new XMLHttpRequest();
            x.open('POST', url);
            x.setRequestHeader('X-Requested-With', 'XMLHttpRequest');
            x.upload.onprogress = function (e) {
                if (e.lengthComputable && onProgress) onProgress(Math.round(e.loaded * 100 / e.total));
            };
            x.onerror = function () { GH.say('خطا در ارتباط با سرور', true); resolve({ ok: false, data: null }); };
            x.onload = function () {
                if (isLogin(x.responseURL)) { sessionEnded(x.responseURL); resolve({ ok: false, data: null }); return; }
                if (x.status < 200 || x.status >= 300) {
                    GH.say(STATUS[x.status] || 'خطای سرور؛ دوباره تلاش کن', true);
                    resolve({ ok: false, data: null });
                    return;
                }
                var type = x.getResponseHeader('Content-Type') || '';
                if (type.indexOf('json') >= 0) {
                    var j;
                    try { j = JSON.parse(x.responseText); } catch (err) { j = { ok: false, message: 'پاسخ نامعتبر از سرور' }; }
                    resolve({ ok: !!j.ok, data: j });
                } else {
                    resolve({ ok: true, html: x.responseText, data: null });
                }
            };
            x.send(body);
        });
    };

    // ---------- خواندن یک صفحه (GET) به‌صورت متن HTML ----------
    GH.get = function (url) {
        return fetch(url, { credentials: 'same-origin', headers: { 'X-Requested-With': 'XMLHttpRequest' } }).then(function (r) {
            if (r.redirected && isLogin(r.url)) { window.location.href = r.url; return null; }
            if (!r.ok) throw new Error(String(r.status));
            return r.text();
        });
    };

    // ---------- حذف عنصر با انیمیشن ----------
    GH.remove = function (el, done) {
        if (!el || !el.parentNode) { if (done) done(null); return; }
        var parent = el.parentNode;
        el.classList.add('gh-out');
        setTimeout(function () {
            if (el.parentNode) el.parentNode.removeChild(el);
            if (done) done(parent);
        }, 260);
    };

    // اگر ظرف لیست خالی شد و data-empty="#سلکتور" داشت، پیام «خالی است» نمایش داده شود
    function afterRemove(parent) {
        if (!parent || !parent.getAttribute) return;
        var sel = parent.getAttribute('data-empty');
        if (sel && !parent.children.length) {
            var msg = d.querySelector(sel);
            if (msg) msg.hidden = false;
        }
    }

    function removeTargets(el, spec) {
        spec.split(',').forEach(function (tok) {
            tok = tok.trim();
            if (!tok) return;
            if (tok === 'this') { GH.remove(el, afterRemove); return; }
            var near = el.closest(tok);
            if (near) GH.remove(near, afterRemove);
            else each(d.querySelectorAll(tok), function (n) { GH.remove(n, afterRemove); });
        });
    }

    // ---------- ساخت بدنهٔ درخواست ----------
    function tokenOf(form) {
        var i = form.querySelector('input[name="__RequestVerificationToken"]');
        return i ? i.value : '';
    }
    function bodyFor(el, form) {
        if (!el.hasAttribute('data-fields')) return new FormData(form);
        var fd = new FormData();
        fd.append('__RequestVerificationToken', tokenOf(form));
        (el.getAttribute('data-fields') || '').split(',').forEach(function (name) {
            name = name.trim();
            var f = name ? form.elements[name] : null;
            if (f && f.value !== undefined) fd.append(name, f.value);
        });
        return fd;
    }

    function busy(el, on) {
        el.classList.toggle('is-busy', on);
        if (on) el.setAttribute('aria-busy', 'true'); else el.removeAttribute('aria-busy');
    }

    function run(el, form, url) {
        if (el._busy) return;
        el._busy = true; busy(el, true);
        GH.send(url, bodyFor(el, form)).then(function (res) {
            el._busy = false; busy(el, false);
            var data = res.data || {};
            if (data.message) GH.say(data.message, !res.ok);
            if (res.ok) {
                var clear = el.getAttribute('data-clear');
                if (clear) each(d.querySelectorAll(clear), function (n) { n.value = ''; });
                var spec = el.getAttribute('data-remove');
                if (el.hasAttribute('data-refresh') && GH.refresh) GH.refresh();
                else if (spec) removeTargets(el, spec);
                if (data.redirect && el.hasAttribute('data-follow')) window.location.href = data.redirect;
            }
            // صفحه‌های خاص (گالری، ...) با این رویداد خودشان را به‌روز می‌کنند
            el.dispatchEvent(new CustomEvent('gh:done', { bubbles: true, detail: { ok: res.ok, data: data, el: el } }));
        });
    }

    // فرم‌های data-ajax
    // (پرسش data-confirm را قبلاً site.js / admin.js پرسیده‌اند؛ اگر کاربر «انصراف» زده باشد defaultPrevented است)
    d.addEventListener('submit', function (e) {
        var f = e.target;
        if (e.defaultPrevented || !f || !f.hasAttribute || !f.hasAttribute('data-ajax')) return;
        e.preventDefault();
        run(f, f, f.getAttribute('action') || window.location.href);
    });

    // دکمه‌های data-ajax (مثل دکمه‌هایی که formaction دارند)
    d.addEventListener('click', function (e) {
        var b = e.target.closest ? e.target.closest('button[data-ajax],input[data-ajax]') : null;
        if (!b || e.defaultPrevented || !b.form) return;
        e.preventDefault();
        run(b, b.form, b.getAttribute('formaction') || b.form.getAttribute('action') || window.location.href);
    });
})();
