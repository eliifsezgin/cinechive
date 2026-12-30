// Film gecesi: film arama kutusu. Sonuçlar /Search/Suggest'ten gelir; seçilen film normal bir POST formuyla önerilir.
(function () {
    'use strict';
    var picker = document.querySelector('[data-party-picker]');
    if (!picker || !window.fetch) return;
    var input = picker.querySelector('input[type="search"]');
    var box = picker.querySelector('[data-results]');
    var form = picker.querySelector('[data-form]');
    var url = picker.getAttribute('data-suggest-url');
    var timer = null, seq = 0;

    function message(text) {
        box.textContent = '';
        var d = document.createElement('div');
        d.className = 'small text-muted p-2';
        d.textContent = text;
        box.appendChild(d);
    }

    function search() {
        var q = input.value.trim(), mine = ++seq;
        if (q.length < 2) { box.textContent = ''; return; }
        fetch(url + '?q=' + encodeURIComponent(q), { headers: { 'Accept': 'application/json' } })
            .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
            .then(function (data) {
                if (mine !== seq) return; // daha yeni bir arama başladı
                if (!data.films.length) { message('Bu adla film bulunamadı.'); return; }
                box.textContent = '';
                data.films.forEach(function (f) {
                    var b = document.createElement('button');
                    b.type = 'button';
                    b.className = 'party-result';
                    var t = document.createElement('strong');
                    t.textContent = f.title;
                    b.appendChild(t);
                    b.appendChild(document.createTextNode(' ' + f.year + ' · ' + f.sub));
                    b.addEventListener('click', function () {
                        form.querySelector('[name="filmId"]').value = f.id;
                        form.submit();
                    });
                    box.appendChild(b);
                });
            })
            .catch(function () { if (mine === seq) message('Arama şu an yapılamadı.'); });
    }

    input.addEventListener('input', function () { clearTimeout(timer); timer = setTimeout(search, 200); });
    input.addEventListener('keydown', function (e) {
        if (e.key !== 'Enter') return;
        e.preventDefault();
        var first = box.querySelector('.party-result');
        if (first) first.focus();
    });
})();
