// Site geneli anlık arama: /Search/Suggest'ten JSON alır, sonuçları kategorilere ayırıp gösterir.
// Klavye: "/" veya Ctrl+K açar, ↑/↓ gezinir, Enter seçileni açar (seçim yoksa tüm sonuçlar sayfasına gider), Esc kapatır.
// Tüm metinler textContent ile yazılır (innerHTML'e kullanıcı/veri metni girmez); vurgular <mark> düğümü olarak eklenir.
(function () {
    'use strict';
    var modalEl = document.getElementById('searchModal');
    if (!modalEl || !window.bootstrap) return;
    var modal = bootstrap.Modal.getOrCreateInstance(modalEl);
    var input = modalEl.querySelector('input[name="q"]');
    var form = modalEl.querySelector('form');
    var box = document.getElementById('searchResults');
    var hintHtml = box.innerHTML;
    var url = input.getAttribute('data-suggest-url');
    var timer = null, controller = null, items = [], active = -1, lastQuery = null;

    function fold(s) {
        return (s || '').replace(/ı/g, 'i').replace(/İ/g, 'i').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
    }

    // Metni parçalara ayırıp eşleşen yerleri <mark> içine koyar (aynı sadeleştirme kuralı; uzunluk değişirse vurgusuz)
    function highlighted(text, tokens) {
        var frag = document.createDocumentFragment();
        text = text || '';
        var folded = fold(text);
        if (!tokens.length || folded.length !== text.length) { frag.appendChild(document.createTextNode(text)); return frag; }
        var marks = new Array(text.length).fill(false);
        tokens.forEach(function (t) {
            var i = 0;
            while (t && (i = folded.indexOf(t, i)) >= 0) { for (var k = i; k < i + t.length; k++) marks[k] = true; i += t.length; }
        });
        var pos = 0;
        while (pos < text.length) {
            var end = pos;
            while (end < text.length && marks[end] === marks[pos]) end++;
            var part = text.slice(pos, end);
            if (marks[pos]) { var m = document.createElement('mark'); m.textContent = part; frag.appendChild(m); }
            else frag.appendChild(document.createTextNode(part));
            pos = end;
        }
        return frag;
    }

    function el(tag, cls, text) {
        var e = document.createElement(tag);
        if (cls) e.className = cls;
        if (text != null) e.textContent = text;
        return e;
    }

    function setActive(i) {
        if (items[active]) items[active].classList.remove('active');
        active = i;
        if (items[active]) {
            items[active].classList.add('active');
            items[active].scrollIntoView({ block: 'nearest' });
            input.setAttribute('aria-activedescendant', items[active].id);
        } else {
            input.removeAttribute('aria-activedescendant');
        }
    }

    function render(data, q) {
        var tokens = fold(q).split(/[\s,;"'·\-:!?.()]+/).filter(Boolean);
        box.textContent = '';
        items = []; active = -1;
        var groups = [
            ['films', 'Filmler', 'bi-film'],
            ['genres', 'Türler', 'bi-tag'],
            ['directors', 'Yönetmenler', 'bi-camera-reels'],
            ['members', 'Üyeler', 'bi-people']
        ];
        var any = false;
        groups.forEach(function (g) {
            var list = data[g[0]] || [];
            if (!list.length) return;
            any = true;
            var head = el('div', 'search-group-title');
            head.appendChild(el('i', 'bi ' + g[2]));
            head.appendChild(document.createTextNode(' ' + g[1]));
            box.appendChild(head);
            list.forEach(function (it) {
                var a = el('a', 'search-item');
                a.href = it.url;
                a.id = 'sr-' + items.length;
                a.setAttribute('role', 'option');
                if (g[0] === 'films') {
                    var p = el('span', 'search-thumb');
                    if (it.poster) { var img = el('img'); img.src = it.poster; img.alt = ''; img.loading = 'lazy'; p.appendChild(img); }
                    else p.appendChild(el('i', 'bi bi-film'));
                    a.appendChild(p);
                } else if (g[0] === 'members') {
                    a.appendChild(el('span', 'avatar avatar-sm', it.initials));
                } else {
                    var ic = el('span', 'search-thumb search-thumb-icon');
                    ic.appendChild(el('i', 'bi ' + g[2]));
                    a.appendChild(ic);
                }
                var body = el('span', 'search-item-body');
                var title = el('span', 'search-item-title');
                title.appendChild(highlighted(it.title, tokens));
                if (it.year) { title.appendChild(document.createTextNode(' ')); var y = el('span', 'text-muted fw-normal'); y.appendChild(highlighted(String(it.year), tokens)); title.appendChild(y); }
                body.appendChild(title);
                var sub = el('span', 'search-item-sub');
                sub.appendChild(highlighted(it.sub, tokens));
                body.appendChild(sub);
                a.appendChild(body);
                a.addEventListener('mousemove', function () { var i = items.indexOf(a); if (i !== active) setActive(i); });
                items.push(a);
                box.appendChild(a);
            });
        });
        if (!any) {
            var none = el('div', 'search-hint');
            none.appendChild(document.createTextNode('"' + q + '" için öneri yok. '));
            box.appendChild(none);
        }
        var all = el('a', 'search-item search-all');
        all.href = form.action + '?q=' + encodeURIComponent(q);
        all.id = 'sr-' + items.length;
        all.setAttribute('role', 'option');
        var ai = el('span', 'search-thumb search-thumb-icon'); ai.appendChild(el('i', 'bi bi-arrow-return-left')); all.appendChild(ai);
        all.appendChild(el('span', 'search-item-body', 'Tüm sonuçlar: "' + q + '"'));
        items.push(all);
        box.appendChild(all);
    }

    function query() {
        var q = input.value.trim();
        if (q === lastQuery) return;
        lastQuery = q;
        if (controller) controller.abort();
        if (fold(q).length < 2) { box.innerHTML = hintHtml; items = []; active = -1; return; }
        controller = new AbortController();
        box.classList.add('loading');
        fetch(url + '?q=' + encodeURIComponent(q), { signal: controller.signal, headers: { 'Accept': 'application/json' } })
            .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
            .then(function (data) { if (input.value.trim() === q) render(data, q); })
            .catch(function (e) { if (e.name !== 'AbortError') { box.textContent = ''; box.appendChild(el('div', 'search-hint', 'Arama şu an yapılamadı. Enter ile sonuç sayfasını açabilirsin.')); } })
            .finally(function () { box.classList.remove('loading'); });
    }

    input.addEventListener('input', function () { clearTimeout(timer); timer = setTimeout(query, 180); });
    input.addEventListener('keydown', function (e) {
        if (e.key === 'ArrowDown') { e.preventDefault(); if (items.length) setActive((active + 1) % items.length); }
        else if (e.key === 'ArrowUp') { e.preventDefault(); if (items.length) setActive(active <= 0 ? items.length - 1 : active - 1); }
        else if (e.key === 'Enter' && items[active]) { e.preventDefault(); window.location.href = items[active].href; }
    });
    form.addEventListener('submit', function (e) { if (!input.value.trim()) e.preventDefault(); });

    modalEl.addEventListener('shown.bs.modal', function () { input.focus(); input.select(); });

    document.querySelectorAll('[data-search-open]').forEach(function (b) {
        b.addEventListener('click', function (e) {
            // Arama sayfasındayken simge sayfadaki kutuya odaklanır; diğer yerlerde pencereyi açar
            var pageBox = document.querySelector('.search-page-box input');
            e.preventDefault();
            if (pageBox) { pageBox.focus(); pageBox.select(); return; }
            modal.show();
        });
    });

    document.addEventListener('keydown', function (e) {
        var t = e.target;
        var typing = t && (t.isContentEditable || /^(input|textarea|select)$/i.test(t.tagName));
        if ((e.key === '/' && !typing && !e.ctrlKey && !e.metaKey && !e.altKey) || ((e.ctrlKey || e.metaKey) && (e.key === 'k' || e.key === 'K'))) {
            if (modalEl.classList.contains('show')) return;
            var pageBox = document.querySelector('.search-page-box input');
            e.preventDefault();
            if (pageBox) { pageBox.focus(); pageBox.select(); } else modal.show();
        }
    });
})();
