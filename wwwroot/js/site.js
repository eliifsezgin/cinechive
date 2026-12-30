// Cinechive istemci betikleri: silme onay modalı ve yarım yıldız puan seçici (saf JS).
(function () {
    'use strict';

    // ---------- Ortak silme onay modalı ----------
    // Buton: data-bs-toggle="modal" data-bs-target="#confirmDeleteModal" data-url="..." data-text="..."
    var modal = document.getElementById('confirmDeleteModal');
    if (modal) {
        modal.addEventListener('show.bs.modal', function (event) {
            var trigger = event.relatedTarget;
            if (!trigger) return;
            var form = document.getElementById('confirmDeleteForm');
            form.setAttribute('action', trigger.getAttribute('data-url') || '#');
            // textContent kullanılır: metin HTML olarak yorumlanmaz (XSS koruması)
            document.getElementById('confirmDeleteText').textContent =
                trigger.getAttribute('data-text') || 'Bu kaydı silmek istediğinize emin misiniz?';
            var btn = document.getElementById('confirmDeleteButton');
            btn.textContent = trigger.getAttribute('data-button') || 'Evet, sil';
        });
    }

    // ---------- Açık / koyu tema ----------
    var themeBtn = document.getElementById('themeToggle');
    if (themeBtn) {
        themeBtn.addEventListener('click', function () {
            var root = document.documentElement;
            var next = root.getAttribute('data-bs-theme') === 'light' ? 'dark' : 'light';
            root.setAttribute('data-bs-theme', next);
            try { localStorage.setItem('cc-theme', next); } catch (e) { }
            var meta = document.querySelector('meta[name="theme-color"]');
            if (meta) meta.setAttribute('content', next === 'light' ? '#f3f5fa' : '#0d1220');
        });
    }

    // ---------- Yarım yıldız puan seçici ----------
    function formatRating(half) {
        if (!half) return 'Puan seçilmedi';
        return (half / 2).toFixed(1).replace('.', ',') + ' / 5 yıldız';
    }

    document.querySelectorAll('.star-input').forEach(function (widget) {
        var input = document.querySelector(widget.getAttribute('data-input'));
        var stars = widget.querySelector('.stars');
        var fill = widget.querySelector('.stars-fill');
        var label = widget.querySelector('.star-input-value');
        if (!input || !stars || !fill) return;

        function current() { var v = parseInt(input.value, 10); return isNaN(v) ? 0 : v; }
        function paint(half) {
            fill.style.width = (half * 10) + '%';
            label.textContent = formatRating(half);
            widget.setAttribute('aria-valuenow', half / 2);
        }
        function halfFromEvent(e) {
            var rect = stars.getBoundingClientRect();
            var ratio = (e.clientX - rect.left) / rect.width;
            return Math.min(10, Math.max(1, Math.ceil(ratio * 10)));
        }

        stars.addEventListener('mousemove', function (e) { paint(halfFromEvent(e)); });
        stars.addEventListener('mouseleave', function () { paint(current()); });
        stars.addEventListener('click', function (e) { input.value = halfFromEvent(e); paint(current()); });
        widget.addEventListener('keydown', function (e) {
            var v = current();
            if (e.key === 'ArrowRight' || e.key === 'ArrowUp') { v = Math.min(10, v + 1); }
            else if (e.key === 'ArrowLeft' || e.key === 'ArrowDown') { v = Math.max(1, v - 1); }
            else return;
            e.preventDefault();
            input.value = v;
            paint(v);
        });
        paint(current());
    });
})();

// Afiş dosyası seçilince tarayıcıda ön kontrol: uzantı ve 2 MB sınırı.
// Asıl kontrol sunucuda yapılır (imza dahil); bu yalnızca büyük dosyanın boşuna gönderilmesini önler.
(function () {
    document.querySelectorAll('input[type=file][data-max-bytes]').forEach(function (input) {
        var errorBox = input.parentElement.querySelector('[data-file-error]');
        var maxBytes = parseInt(input.getAttribute('data-max-bytes'), 10);
        var allowed = (input.getAttribute('data-allowed-ext') || '').split(',');
        input.addEventListener('change', function () {
            var file = input.files && input.files[0];
            var message = '';
            if (file) {
                var dot = file.name.lastIndexOf('.');
                var ext = dot >= 0 ? file.name.substring(dot).toLowerCase() : '';
                if (allowed.indexOf(ext) < 0) {
                    message = 'Geçersiz dosya türü. Yalnızca .jpg, .jpeg, .png veya .webp yükleyebilirsiniz.';
                } else if (file.size > maxBytes) {
                    message = 'Dosya 2 MB\'tan büyük. Daha küçük bir dosya seçin.';
                }
            }
            if (message) {
                input.value = '';
            }
            if (errorBox) {
                errorBox.textContent = message;
            }
        });
    });
})();
// (İsteğe bağlı) "Afişi TMDB'den bul": sonuçları küçük resimler olarak gösterir; seçilen afişin adresi bağlantı alanına yazılır.
// Sonuçlar DOM API ile oluşturulur (innerHTML yok); yalnızca https://image.tmdb.org adresleri kabul edilir.
(function () {
    var button = document.querySelector('[data-tmdb-search]');
    if (!button) return;
    var form = button.closest('form');
    var status = form.querySelector('[data-tmdb-status]');
    var results = form.querySelector('[data-tmdb-results]');
    var linkInput = form.querySelector('input[name="PosterLink"]');
    var fileInput = form.querySelector('input[name="PosterFile"]');
    var imageHost = 'https://image.tmdb.org/';

    button.addEventListener('click', function () {
        var title = (form.querySelector('input[name="Title"]') || {}).value || '';
        var year = (form.querySelector('input[name="ReleaseYear"]') || {}).value || '';
        results.textContent = '';
        if (!title.trim()) { status.textContent = 'Önce film adını girin.'; return; }
        status.textContent = 'Aranıyor...';
        button.disabled = true;
        var url = button.getAttribute('data-tmdb-search') + '?title=' + encodeURIComponent(title) + '&year=' + encodeURIComponent(year);
        fetch(url, { headers: { 'Accept': 'application/json' }, credentials: 'same-origin' })
            .then(function (r) { return r.json(); })
            .then(function (data) {
                if (!data.ok) { status.textContent = data.error || 'Arama başarısız.'; return; }
                if (!data.options.length) { status.textContent = 'Afişli sonuç bulunamadı.'; return; }
                status.textContent = 'Bir afiş seçin:';
                data.options.forEach(function (o) {
                    if (o.posterUrl.indexOf(imageHost) !== 0 || o.thumbUrl.indexOf(imageHost) !== 0) return;
                    var b = document.createElement('button');
                    b.type = 'button';
                    b.className = 'btn btn-sm btn-outline-secondary p-1 tmdb-option';
                    b.title = o.title + (o.year ? ' (' + o.year + ')' : '');
                    var img = document.createElement('img');
                    img.src = o.thumbUrl;
                    img.alt = b.title + ' afişi';
                    img.loading = 'lazy';
                    img.width = 70;
                    img.onerror = function () { b.remove(); };
                    var cap = document.createElement('div');
                    cap.className = 'small text-truncate';
                    cap.style.maxWidth = '70px';
                    cap.textContent = o.year || '';
                    b.appendChild(img);
                    b.appendChild(cap);
                    b.addEventListener('click', function () {
                        linkInput.value = o.posterUrl;
                        if (fileInput) fileInput.value = '';
                        results.querySelectorAll('.tmdb-option').forEach(function (x) { x.classList.remove('active'); });
                        b.classList.add('active');
                        status.textContent = 'Seçildi. Kaydetmek için formu gönderin.';
                    });
                    results.appendChild(b);
                });
            })
            .catch(function () { status.textContent = 'TMDB araması yapılamadı.'; })
            .finally(function () { button.disabled = false; });
    });
})();
// Uzun süren POST'larda (TMDB testi, toplu afiş getirme, onay penceresi) çift tıklamayı önle ve "İşleniyor" göster.
(function () {
    document.querySelectorAll('form[data-busy-form], #confirmDeleteForm').forEach(function (form) {
        form.addEventListener('submit', function () {
            var button = form.querySelector('button[type=submit]');
            if (!button) return;
            setTimeout(function () {   // önce gönderim başlasın, sonra düğme kilitlensin
                button.disabled = true;
                button.textContent = 'İşleniyor...';
            }, 0);
        });
    });
})();