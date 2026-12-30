// Film sohbeti: yanıtlama, Ctrl+Enter ile gönderme ve sayfa açıkken yeni mesajları getirme.
// Gelen parça sunucuda Razor ile üretilir; kullanıcı metni orada kodlanmış olur.
(function () {
    'use strict';
    var box = document.getElementById('chatMessages');
    if (!box) return;
    var form = document.getElementById('yaz');

    if (form) {
        var reply = form.querySelector('[name="replyToId"]');
        var bar = form.querySelector('[data-replying]');
        var text = form.querySelector('textarea');

        box.addEventListener('click', function (e) {
            var b = e.target.closest('[data-reply]');
            if (!b) return;
            reply.value = b.getAttribute('data-reply');
            bar.querySelector('span').textContent = b.getAttribute('data-reply-name') + ' kişisine yanıt yazıyorsun.';
            bar.hidden = false;
            text.focus();
        });
        form.querySelector('[data-reply-cancel]').addEventListener('click', function () {
            reply.value = '';
            bar.hidden = true;
            text.focus();
        });
        text.addEventListener('keydown', function (e) {
            if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) { e.preventDefault(); form.requestSubmit(); }
        });
        form.addEventListener('submit', function () { form.querySelector('[type="submit"]').disabled = true; });
        window.addEventListener('pageshow', function () { form.querySelector('[type="submit"]').disabled = false; });
    }

    if (box.getAttribute('data-live') !== 'true' || !window.fetch) return;
    var last = parseInt(box.getAttribute('data-last'), 10) || 0;
    var busy = false, timer = null;

    function poll() {
        if (busy || document.hidden) return;
        busy = true;
        fetch(box.getAttribute('data-url') + '?after=' + last, { credentials: 'same-origin' })
            .then(function (r) {
                if (r.redirected || r.status === 404) { clearInterval(timer); return ''; } // oturum kapanmış
                return r.status === 200 ? r.text() : '';
            })
            .then(function (html) {
                if (!html) return;
                var t = document.createElement('template');
                t.innerHTML = html;
                t.content.querySelectorAll('[data-message-id]').forEach(function (m) {
                    var id = parseInt(m.getAttribute('data-message-id'), 10);
                    if (id <= last) return;
                    last = id;
                    var empty = box.querySelector('[data-empty]');
                    if (empty) empty.remove();
                    box.appendChild(m);
                });
            })
            .catch(function () { /* bağlantı koptu; sonraki turda yeniden denenir */ })
            .then(function () { busy = false; });
    }
    timer = setInterval(poll, 8000);
    document.addEventListener('visibilitychange', function () { if (!document.hidden) poll(); });
})();
