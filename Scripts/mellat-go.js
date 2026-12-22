// ارسال خودکار فرم صفحهٔ «انتقال به بانک» (CSP اجازهٔ کد inline نمی‌دهد، پس اینجاست)
(function () {
    'use strict';
    var f = document.getElementById('bankForm');
    if (f) setTimeout(function () { f.submit(); }, 900);
})();
