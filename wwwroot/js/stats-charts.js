// İstatistik sayfası etkileşimli grafikleri — harici kütüphane yok, saf SVG + JS.
// Veri: /Stats/Chart?year=… (JSON). Bir dilime tıklanınca /Stats/Slice ile o dilimin filmleri pencerede listelenir.
// Tüm metinler textContent ile yazılır; sunucudan gelen hiçbir değer innerHTML'e girmez.
// JS çalışmazsa sayfadaki sunucu tarafı sade grafikler yerinde kalır (aşamalı iyileştirme).
(function () {
    'use strict';
    var root = document.getElementById('statsCharts');
    if (!root || !window.fetch) return;

    var YEAR = parseInt(root.getAttribute('data-year'), 10);
    var CHART_URL = root.getAttribute('data-chart-url');
    var SLICE_URL = root.getAttribute('data-slice-url');
    var NS = 'http://www.w3.org/2000/svg';
    var MONTHS = ['Oca', 'Şub', 'Mar', 'Nis', 'May', 'Haz', 'Tem', 'Ağu', 'Eyl', 'Eki', 'Kas', 'Ara'];
    var MONTHS_LONG = ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'];
    var PALETTE = ['#3ddc97', '#4dabf7', '#9775fa', '#ff922b', '#f06595', '#fcc419', '#20c997', '#adb5bd'];

    // ---------- yardımcılar ----------
    function svg(tag, attrs, parent) {
        var e = document.createElementNS(NS, tag);
        for (var k in attrs) if (attrs[k] != null) e.setAttribute(k, attrs[k]);
        if (parent) parent.appendChild(e);
        return e;
    }
    function el(tag, cls, text, parent) {
        var e = document.createElement(tag);
        if (cls) e.className = cls;
        if (text != null) e.textContent = text;
        if (parent) parent.appendChild(e);
        return e;
    }
    function num(n, dec) { return Number(n).toLocaleString('tr-TR', { maximumFractionDigits: dec || 0, minimumFractionDigits: 0 }); }
    function star(r) { return r == null ? '–' : Number(r).toLocaleString('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 }); }
    function niceMax(v) {
        if (v <= 4) return 4;
        var p = Math.pow(10, Math.floor(Math.log10(v))), n = v / p;
        return (n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10) * p;
    }

    // Etkileşimli öğe: fare, dokunma ve klavye (Tab + Enter/Boşluk) ile çalışır
    function interactive(node, label, tipLines, onClick) {
        node.setAttribute('tabindex', '0');
        node.setAttribute('role', onClick ? 'button' : 'img');
        node.setAttribute('aria-label', label);
        node.classList.add('chart-hit');
        node.addEventListener('mouseenter', function () { showTip(node, tipLines()); });
        node.addEventListener('focus', function () { showTip(node, tipLines()); });
        node.addEventListener('mouseleave', hideTip);
        node.addEventListener('blur', hideTip);
        if (onClick) {
            node.addEventListener('click', onClick);
            node.addEventListener('keydown', function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onClick(); } });
        } else {
            node.style.cursor = 'default';
        }
    }

    // ---------- ipucu kutusu ----------
    var tip = el('div', 'chart-tip', null, document.body);
    tip.setAttribute('role', 'tooltip');
    function showTip(target, lines) {
        tip.textContent = '';
        lines.forEach(function (l, i) { el('div', i === 0 ? 'chart-tip-title' : null, l, tip); });
        // Çubuklarda görünmez dokunma alanı değil, görünen çubuk referans alınır
        var bar = target.querySelector && target.querySelector('.chart-bar:not(.prev)');
        var r = (bar || target).getBoundingClientRect();
        tip.style.left = (r.left + r.width / 2 + window.scrollX) + 'px';
        tip.style.top = (r.top + window.scrollY - (bar ? 22 : 8)) + 'px';
        tip.classList.add('show');
        // Ekranın dışına taşmasın
        var tr = tip.getBoundingClientRect();
        if (tr.left < 4) tip.style.left = (parseFloat(tip.style.left) + 4 - tr.left) + 'px';
        if (tr.right > window.innerWidth - 4) tip.style.left = (parseFloat(tip.style.left) - (tr.right - window.innerWidth + 4)) + 'px';
    }
    function hideTip() { tip.classList.remove('show'); }
    window.addEventListener('scroll', hideTip, { passive: true });

    // ---------- dilim penceresi (tıklanan ay / puan / tür) ----------
    var modalEl, modalTitle, modalBody, modal;
    function ensureModal() {
        if (modal) return;
        modalEl = el('div', 'modal', null, document.body);
        modalEl.tabIndex = -1;
        modalEl.setAttribute('aria-hidden', 'true');
        var dlg = el('div', 'modal-dialog modal-dialog-scrollable modal-dialog-centered', null, modalEl);
        var content = el('div', 'modal-content', null, dlg);
        var head = el('div', 'modal-header', null, content);
        modalTitle = el('h2', 'modal-title h5', null, head);
        modalTitle.id = 'sliceTitle';
        modalEl.setAttribute('aria-labelledby', 'sliceTitle');
        var close = el('button', 'btn-close', null, head);
        close.type = 'button';
        close.setAttribute('data-bs-dismiss', 'modal');
        close.setAttribute('aria-label', 'Kapat');
        modalBody = el('div', 'modal-body p-0', null, content);
        modal = bootstrap.Modal.getOrCreateInstance(modalEl);
    }
    function openSlice(title, params) {
        if (!window.bootstrap) return;
        ensureModal();
        hideTip();
        modalTitle.textContent = title;
        modalBody.textContent = '';
        el('div', 'p-4 text-center text-muted', 'Yükleniyor…', modalBody);
        modal.show();
        var q = new URLSearchParams({ year: YEAR });
        for (var k in params) q.set(k, params[k]);
        fetch(SLICE_URL + '?' + q.toString(), { headers: { 'Accept': 'application/json' } })
            .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
            .then(function (list) {
                modalBody.textContent = '';
                if (!list.length) { el('div', 'p-4 text-center text-muted', 'Bu dilimde film yok.', modalBody); return; }
                el('div', 'px-3 pt-3 pb-1 small text-muted', list.length + ' log', modalBody);
                list.forEach(function (it) {
                    var a = el('a', 'slice-item', null, modalBody);
                    a.href = it.url;
                    var th = el('span', 'search-thumb', null, a);
                    if (it.poster) { var img = el('img', null, null, th); img.src = it.poster; img.alt = ''; img.loading = 'lazy'; }
                    else el('i', 'bi bi-film', null, th);
                    var b = el('span', 'search-item-body', null, a);
                    var t = el('span', 'search-item-title', it.title + ' ', b);
                    el('span', 'text-muted fw-normal', String(it.year), t);
                    el('span', 'search-item-sub', it.date + ' · ★ ' + it.rating, b);
                });
            })
            .catch(function () {
                modalBody.textContent = '';
                el('div', 'p-4 text-center text-danger', 'Filmler yüklenemedi. Sayfayı yenileyip tekrar dene.', modalBody);
            });
    }

    // ---------- 1) Aylık grafik ----------
    function monthChart(data) {
        var host = document.querySelector('[data-chart="months"]');
        var ctrl = document.querySelector('[data-chart-controls="months"]');
        if (!host || !ctrl) return;
        var state = { metric: 'logs', compare: false }, drawnWidth = 0, resizeTimer = null;
        var metrics = [['logs', 'Log'], ['hours', 'Saat'], ['avg', 'Ort. puan']];

        ctrl.textContent = '';
        ctrl.className = 'd-flex flex-wrap align-items-center gap-2';
        var group = el('div', 'btn-group btn-group-sm', null, ctrl);
        group.setAttribute('role', 'group');
        group.setAttribute('aria-label', 'Gösterilecek değer');
        var buttons = metrics.map(function (m) {
            var b = el('button', 'btn btn-outline-secondary', m[1], group);
            b.type = 'button';
            b.addEventListener('click', function () { state.metric = m[0]; draw(); });
            return b;
        });
        var cmpWrap = null, cmp = null;
        if (data.prev) {
            cmpWrap = el('label', 'form-check form-switch small mb-0 ms-1', null, ctrl);
            cmp = el('input', 'form-check-input', null, cmpWrap);
            cmp.type = 'checkbox';
            cmp.setAttribute('role', 'switch');
            el('span', 'form-check-label', (YEAR - 1) + ' ile karşılaştır', cmpWrap);
            cmp.addEventListener('change', function () { state.compare = cmp.checked; draw(); });
        }

        function value(m) { return state.metric === 'logs' ? m.logs : state.metric === 'hours' ? m.hours : m.avg; }
        function label(v) {
            if (v == null) return '';
            return state.metric === 'avg' ? star(v) : state.metric === 'hours' ? num(v, 1) : num(v);
        }

        function draw() {
            buttons.forEach(function (b, i) {
                var on = metrics[i][0] === state.metric;
                b.classList.toggle('active', on);
                b.setAttribute('aria-pressed', on ? 'true' : 'false');
            });
            var canCompare = !!data.prev && state.metric === 'logs';
            if (cmp) { cmp.disabled = !canCompare; cmpWrap.classList.toggle('opacity-50', !canCompare); }
            var compare = canCompare && state.compare;

            // Çizim genişliği kutunun gerçek genişliği: yazılar mobilde küçülmez
            var W = Math.max(260, Math.round(host.clientWidth) || 720), H = W < 480 ? 210 : 250, L = 34, R = 8, T = 18, B = 26;
            drawnWidth = host.clientWidth;
            var vals = data.months.map(value);
            var all = vals.filter(function (v) { return v != null; });
            if (compare) all = all.concat(data.prev);
            var max = state.metric === 'avg' ? 5 : niceMax(Math.max.apply(null, all.concat([1])));
            var best = -1;
            if (state.metric !== 'avg') {
                var top = Math.max.apply(null, vals);
                if (top > 0 && vals.filter(function (v) { return v === top; }).length === 1) best = vals.indexOf(top);
            }

            host.textContent = '';
            var s = svg('svg', { viewBox: '0 0 ' + W + ' ' + H, class: 'chart-svg', role: 'group', 'aria-label': YEAR + ' aylık grafik' }, host);
            var plotH = H - T - B, band = (W - L - R) / 12;
            function y(v) { return T + plotH - (v / max) * plotH; }
            // ızgara + eksen etiketleri
            for (var g = 0; g <= 4; g++) {
                var gv = max * g / 4, gy = y(gv);
                svg('line', { x1: L, x2: W - R, y1: gy, y2: gy, class: 'chart-grid' }, s);
                var gt = svg('text', { x: L - 6, y: gy + 4, 'text-anchor': 'end', class: 'chart-axis' }, s);
                gt.textContent = state.metric === 'avg' ? num(gv, 1) : num(gv, gv % 1 ? 1 : 0);
            }
            data.months.forEach(function (m, i) {
                var v = vals[i], cx = L + band * i + band / 2;
                var grp = svg('g', { class: 'mbar' + (i === best ? ' best' : '') }, s);
                // geniş, görünmez dokunma alanı
                svg('rect', { x: L + band * i, y: T, width: band, height: plotH, class: 'chart-hitarea' }, grp);
                var bw = band * (compare ? 0.34 : 0.56);
                if (compare) {
                    var pv = data.prev[i];
                    svg('rect', { x: cx - bw - 1, y: y(pv), width: bw, height: Math.max(0, y(0) - y(pv)), rx: 3, class: 'chart-bar prev' }, grp);
                }
                if (v != null && v > 0) {
                    svg('rect', { x: compare ? cx + 1 : cx - bw / 2, y: y(v), width: bw, height: y(0) - y(v), rx: 4, class: 'chart-bar' + (state.metric === 'avg' ? ' avg' : '') }, grp);
                    var vt = svg('text', { x: compare ? cx + 1 + bw / 2 : cx, y: y(v) - 5, 'text-anchor': 'middle', class: 'chart-value' }, grp);
                    vt.textContent = label(v);
                }
                var mt = svg('text', { x: cx, y: H - 8, 'text-anchor': 'middle', class: 'chart-axis' + (i === best ? ' strong' : '') }, grp);
                mt.textContent = band < 28 ? MONTHS[i].charAt(0) : MONTHS[i];

                var name = MONTHS_LONG[i] + ' ' + YEAR;
                interactive(grp, name + ': ' + m.logs + ' log', function () {
                    var lines = [name, m.logs + ' log · ' + num(m.hours, 1) + ' saat'];
                    if (m.avg != null) lines.push('Ortalama ★ ' + star(m.avg));
                    if (compare) {
                        var d = m.logs - data.prev[i];
                        lines.push((YEAR - 1) + ': ' + data.prev[i] + ' log (' + (d > 0 ? '+' + d : d === 0 ? 'aynı' : d) + ')');
                    }
                    if (m.logs > 0) lines.push('Tıkla: filmleri gör');
                    return lines;
                }, m.logs > 0 ? function () { openSlice(name, { month: i + 1 }); } : null);
            });
            if (compare) {
                var lg = svg('g', { class: 'chart-legend' }, s);
                svg('rect', { x: W - 170, y: 2, width: 10, height: 10, rx: 2, class: 'chart-bar prev' }, lg);
                svg('text', { x: W - 156, y: 11, class: 'chart-axis' }, lg).textContent = String(YEAR - 1);
                svg('rect', { x: W - 110, y: 2, width: 10, height: 10, rx: 2, class: 'chart-bar' }, lg);
                svg('text', { x: W - 96, y: 11, class: 'chart-axis' }, lg).textContent = String(YEAR);
            }
        }
        draw();
        window.addEventListener('resize', function () {
            clearTimeout(resizeTimer);
            resizeTimer = setTimeout(function () { if (host.clientWidth !== drawnWidth) { hideTip(); draw(); } }, 150);
        });
    }

    // ---------- 2) Puan dağılımı ----------
    function ratings(data) {
        var host = document.querySelector('[data-chart="ratings"]');
        if (!host) return;
        var total = data.ratings.reduce(function (a, r) { return a + r.c; }, 0);
        if (!total) return;
        var W = 360, H = 170, L = 6, R = 6, T = 18, B = 22;
        var max = Math.max.apply(null, data.ratings.map(function (r) { return r.c; }));
        var band = (W - L - R) / data.ratings.length, plotH = H - T - B;
        host.textContent = '';
        var s = svg('svg', { viewBox: '0 0 ' + W + ' ' + H, class: 'chart-svg', role: 'group', 'aria-label': 'Puan dağılımı' }, host);
        svg('line', { x1: L, x2: W - R, y1: T + plotH, y2: T + plotH, class: 'chart-grid' }, s);
        data.ratings.forEach(function (r, i) {
            var x = L + band * i, h = max ? r.c / max * plotH : 0;
            var grp = svg('g', { class: 'mbar' + (r.c === max && max > 0 ? ' best' : '') }, s);
            svg('rect', { x: x, y: T, width: band, height: plotH, class: 'chart-hitarea' }, grp);
            if (r.c > 0) {
                svg('rect', { x: x + band * 0.15, y: T + plotH - h, width: band * 0.7, height: h, rx: 3, class: 'chart-bar rating' }, grp);
                svg('text', { x: x + band / 2, y: T + plotH - h - 5, 'text-anchor': 'middle', class: 'chart-value' }, grp).textContent = String(r.c);
            }
            if (r.r % 1 === 0) svg('text', { x: x + band / 2, y: H - 6, 'text-anchor': 'middle', class: 'chart-axis' }, grp).textContent = r.r + '★';
            var name = star(r.r) + ' yıldız';
            interactive(grp, name + ': ' + r.c + ' log', function () {
                return [name, r.c + ' log (%' + num(r.c * 100 / total) + ')'].concat(r.c ? ['Tıkla: filmleri gör'] : []);
            }, r.c > 0 ? function () { openSlice(name + ' verdiklerin', { rating: String(r.r) }); } : null);
        });
    }

    // ---------- 3) Tür halkası ----------
    function genres(data) {
        var host = document.querySelector('[data-chart="genres"]');
        if (!host || !data.genres.length) return;
        var total = data.genres.reduce(function (a, g) { return a + g.c; }, 0);
        host.textContent = '';
        var wrap = el('div', 'donut-wrap', null, host);
        var S = 180, cx = S / 2, cy = S / 2, R1 = 82, R0 = 52;
        var s = svg('svg', { viewBox: '0 0 ' + S + ' ' + S, class: 'chart-svg donut', role: 'group', 'aria-label': 'Tür dağılımı' }, wrap);
        var center = svg('text', { x: cx, y: cy - 2, 'text-anchor': 'middle', class: 'donut-num' }, s);
        var center2 = svg('text', { x: cx, y: cy + 16, 'text-anchor': 'middle', class: 'chart-axis' }, s);
        function resetCenter() { center.textContent = String(total); center2.textContent = 'tür etiketi'; }
        resetCenter();
        var legend = el('ul', 'donut-legend list-unstyled mb-0', null, wrap);

        function pt(r, a) { return [cx + r * Math.sin(a), cy - r * Math.cos(a)]; }
        function arcPath(a0, a1) {
            if (a1 - a0 >= Math.PI * 2 - 1e-6) a1 = a0 + Math.PI * 2 - 1e-4; // tek tür: neredeyse tam halka
            var big = a1 - a0 > Math.PI ? 1 : 0, p0 = pt(R1, a0), p1 = pt(R1, a1), p2 = pt(R0, a1), p3 = pt(R0, a0);
            return 'M' + p0 + 'A' + R1 + ',' + R1 + ' 0 ' + big + ' 1 ' + p1 + 'L' + p2 + 'A' + R0 + ',' + R0 + ' 0 ' + big + ' 0 ' + p3 + 'Z';
        }
        var a = 0, slices = [];
        data.genres.forEach(function (g, i) {
            var a1 = a + g.c / total * Math.PI * 2, color = PALETTE[i % PALETTE.length];
            var path = svg('path', { d: arcPath(a, a1), fill: color, class: 'donut-slice' }, s);
            a = a1;
            var li = el('li', null, null, legend);
            var sw = el('span', 'donut-swatch', null, li); sw.style.background = color;
            el('span', 'donut-name', g.name, li);
            el('span', 'donut-count', g.c + ' · %' + num(g.c * 100 / total), li);
            slices.push({ path: path, li: li });

            function focusOn() {
                slices.forEach(function (sl) { sl.path.classList.toggle('dim', sl.path !== path); sl.li.classList.toggle('dim', sl.li !== li); });
                center.textContent = String(g.c); center2.textContent = g.name;
            }
            function clear() { slices.forEach(function (sl) { sl.path.classList.remove('dim'); sl.li.classList.remove('dim'); }); resetCenter(); }
            var open = function () { openSlice(g.name + ' · ' + YEAR, { genreId: g.id }); };
            [path, li].forEach(function (n) {
                interactive(n, g.name + ': ' + g.c + ' log', function () {
                    return [g.name, g.c + ' log (%' + num(g.c * 100 / total) + ')', 'Ortalama ★ ' + star(g.avg), 'Tıkla: filmleri gör'];
                }, open);
                n.addEventListener('mouseenter', focusOn); n.addEventListener('focus', focusOn);
                n.addEventListener('mouseleave', clear); n.addEventListener('blur', clear);
            });
        });
        el('div', 'small text-muted mt-2', 'Bir film birden fazla türde olabildiği için toplam, log sayısından fazla olabilir.', host);
    }

    fetch(CHART_URL + '?year=' + YEAR, { headers: { 'Accept': 'application/json' } })
        .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
        .then(function (data) {
            if (!data.months.some(function (m) { return m.logs > 0; })) return;
            // Bir grafik hata verirse diğerleri yine çizilsin
            [monthChart, ratings, genres].forEach(function (fn) { try { fn(data); } catch (e) { if (window.console) console.error(e); } });
            var hint = document.querySelector('[data-chart-hint]');
            if (hint) hint.classList.remove('d-none');
        })
        .catch(function () { /* sunucu tarafı sade grafikler yerinde kalır */ });
})();
