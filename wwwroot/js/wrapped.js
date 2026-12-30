// Yıl sonu özet kartları: SVG kartı 1080x1920 PNG'ye çevirip indirir veya (destekleniyorsa) paylaşır.
// Kartlarda dış resim yoktur; bu yüzden canvas "kirlenmez" ve PNG'ye çevrilebilir.
(function () {
    'use strict';
    var track = document.querySelector('.wrap-track');
    if (!track) return;

    var username = track.getAttribute('data-username') || 'cinechive';
    var year = track.getAttribute('data-year') || '';
    var status = document.querySelector('[data-wrap-status]');

    function fileName(svg) {
        return 'cinechive-' + year + '-' + (svg.getAttribute('data-name') || 'kart') + '.png';
    }

    // SVG → PNG Blob
    function toPng(svg) {
        return new Promise(function (resolve, reject) {
            var clone = svg.cloneNode(true);
            clone.setAttribute('width', '1080');
            clone.setAttribute('height', '1920');
            var xml = new XMLSerializer().serializeToString(clone);
            var url = URL.createObjectURL(new Blob([xml], { type: 'image/svg+xml;charset=utf-8' }));
            var img = new Image();
            img.onload = function () {
                var canvas = document.createElement('canvas');
                canvas.width = 1080;
                canvas.height = 1920;
                canvas.getContext('2d').drawImage(img, 0, 0, 1080, 1920);
                URL.revokeObjectURL(url);
                canvas.toBlob(function (blob) { blob ? resolve(blob) : reject(new Error('PNG oluşturulamadı')); }, 'image/png');
            };
            img.onerror = function () { URL.revokeObjectURL(url); reject(new Error('Kart çizilemedi')); };
            img.src = url;
        });
    }

    function download(blob, name) {
        var a = document.createElement('a');
        a.href = URL.createObjectURL(blob);
        a.download = name;
        document.body.appendChild(a);
        a.click();
        setTimeout(function () { URL.revokeObjectURL(a.href); a.remove(); }, 1000);
    }

    function say(text) { if (status) status.textContent = text; }

    var canShareFiles = !!(navigator.canShare && window.File &&
        navigator.canShare({ files: [new File([new Blob()], 'x.png', { type: 'image/png' })] }));

    track.querySelectorAll('.wrap-slide').forEach(function (slide) {
        var svg = slide.querySelector('svg');
        var dl = slide.querySelector('[data-wrap-dl]');
        var share = slide.querySelector('[data-wrap-share]');
        dl.addEventListener('click', function () {
            dl.disabled = true;
            toPng(svg).then(function (blob) { download(blob, fileName(svg)); })
                .catch(function (e) { say(e.message); })
                .finally(function () { dl.disabled = false; });
        });
        if (canShareFiles && share) {
            share.classList.remove('d-none');
            share.addEventListener('click', function () {
                toPng(svg).then(function (blob) {
                    var file = new File([blob], fileName(svg), { type: 'image/png' });
                    return navigator.share({ files: [file], title: year + ' Cinechive Özetim', text: '@' + username + ' · ' + year + ' Cinechive Özeti' });
                }).catch(function (e) { if (e && e.name !== 'AbortError') say(e.message); });
            });
        }
    });

    var all = document.querySelector('[data-wrap-all]');
    if (all) {
        all.addEventListener('click', function () {
            var svgs = Array.prototype.slice.call(track.querySelectorAll('svg.wrap-card'));
            all.disabled = true;
            var i = 0;
            (function next() {
                if (i >= svgs.length) { all.disabled = false; say(svgs.length + ' kart indirildi.'); return; }
                say((i + 1) + ' / ' + svgs.length + ' hazırlanıyor…');
                var svg = svgs[i++];
                // Tarayıcılar art arda indirmeleri engelleyebildiği için aralarında kısa bekleme
                toPng(svg).then(function (blob) { download(blob, fileName(svg)); setTimeout(next, 400); })
                    .catch(function (e) { say(e.message); all.disabled = false; });
            })();
        });
    }
})();
