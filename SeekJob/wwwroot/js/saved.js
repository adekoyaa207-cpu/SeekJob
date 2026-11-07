(function () {
    'use strict';
    var KEY = 'sj_saved', MAX = 100;

    function read() {
        try {
            var a = JSON.parse(localStorage.getItem(KEY) || '[]');
            return Array.isArray(a) ? a.filter(function (n) { return Number.isInteger(n) && n > 0; }) : [];
        } catch (e) { return []; }
    }
    function write(a) {
        try { localStorage.setItem(KEY, JSON.stringify(a.slice(0, MAX))); } catch (e) { }
    }

    function paint() {
        var ids = read();
        document.querySelectorAll('.sj-save').forEach(function (btn) {
            var on = ids.indexOf(Number(btn.dataset.id)) !== -1;
            var label = on ? 'Remove from saved jobs' : 'Save job';
            btn.setAttribute('aria-pressed', on ? 'true' : 'false');
            btn.setAttribute('aria-label', label);
            btn.title = label;
            var lab = btn.querySelector('.sj-save-label');
            if (lab) lab.textContent = on ? 'Saved' : 'Save job';
        });
        var nav = document.getElementById('sjSavedNav');
        var count = document.getElementById('sjSavedCount');
        if (count) count.textContent = ids.length;
        if (nav) nav.hidden = ids.length === 0;
    }

    function pulse() {
        var nav = document.getElementById('sjSavedNav');
        if (!nav) return;
        nav.classList.remove('pulse');
        void nav.offsetWidth;
        nav.classList.add('pulse');
    }

    var list = document.getElementById('sjSavedList');
    var empty = document.getElementById('sjSavedEmpty');
    var tools = document.getElementById('sjSavedTools');

    function showEmpty() {
        if (list) list.innerHTML = '';
        if (empty) empty.hidden = false;
        if (tools) tools.hidden = true;
    }

    document.addEventListener('click', function (e) {
        var btn = e.target.closest ? e.target.closest('.sj-save') : null;
        if (!btn) return;
        e.preventDefault();
        e.stopPropagation();

        var id = Number(btn.dataset.id);
        var ids = read();
        var i = ids.indexOf(id);
        var nowSaved = i === -1;
        if (nowSaved) ids.unshift(id); else ids.splice(i, 1);
        write(ids);
        paint();
        document.dispatchEvent(new CustomEvent('sj:save', { detail: { id: id, saved: nowSaved } }));

        if (nowSaved) {
            pulse();
        } else if (list) {
            var card = list.querySelector('[data-job-id="' + id + '"]');
            if (card) card.remove();
            if (!list.querySelector('[data-job-id]')) showEmpty();
        }
    });

    var clearBtn = document.getElementById('sjClearSaved');
    if (clearBtn) {
        clearBtn.addEventListener('click', function () {
            if (!confirm('Remove all saved jobs?')) return;
            if (!confirm('Remove all saved jobs?')) return;
            read().forEach(function (id) {
                document.dispatchEvent(new CustomEvent('sj:save', { detail: { id: id, saved: false } }));
            });
            write([]);
            paint();
            showEmpty();
        });
    }

    if (list) {
        var ids = read();
        if (!ids.length) {
            showEmpty();
        } else {
            fetch('/saved/cards?ids=' + ids.join(','), { cache: 'no-store' })
                .then(function (r) { if (!r.ok) throw new Error(); return r.text(); })
                .then(function (html) {
                    list.innerHTML = html;
                    var found = Array.prototype.map.call(list.querySelectorAll('[data-job-id]'),
                        function (el) { return Number(el.dataset.jobId); });
                    // Drop saved jobs that were deleted or expired
                    var kept = ids.filter(function (id) { return found.indexOf(id) !== -1; });
                    if (kept.length !== ids.length) write(kept);
                    paint();
                    if (!found.length) showEmpty();
                })
                .catch(function () {
                    list.innerHTML = '<div class="sj-card p-4 text-center text-muted">Could not load your saved jobs. Check your connection and refresh.</div>';
                });
        }
    }

    window.addEventListener('storage', function (e) { if (e.key === KEY) paint(); });
    window.addEventListener('pageshow', paint);
    paint();
})();