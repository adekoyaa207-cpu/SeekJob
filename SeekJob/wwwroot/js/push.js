(function () {
    'use strict';
    if (!('serviceWorker' in navigator) || !('PushManager' in window) || !('Notification' in window)) return;

    var DISMISS_KEY = 'sj_push_dismissed';

    var ready = navigator.serviceWorker.register('/sw.js')
        .then(function () { return navigator.serviceWorker.ready; })
        .catch(function () { return null; });

    function toKey(b64) {
        var pad = '='.repeat((4 - b64.length % 4) % 4);
        var raw = atob((b64 + pad).replace(/-/g, '+').replace(/_/g, '/'));
        var out = new Uint8Array(raw.length);
        for (var i = 0; i < raw.length; i++) out[i] = raw.charCodeAt(i);
        return out;
    }

    function post(url, body) {
        return fetch(url, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(body),
            keepalive: true
        }).catch(function () { });
    }

    function currentSub() {
        return ready.then(function (reg) { return reg ? reg.pushManager.getSubscription() : null; });
    }

    function subscribe() {
        return ready.then(function (reg) {
            if (!reg) return null;
            return fetch('/push/key')
                .then(function (r) { return r.ok ? r.text() : ''; })
                .then(function (key) {
                    if (!key) return null;
                    return reg.pushManager.getSubscription().then(function (existing) {
                        return existing || reg.pushManager.subscribe({
                            userVisibleOnly: true,
                            applicationServerKey: toKey(key.trim())
                        });
                    });
                })
                .then(function (sub) {
                    if (!sub) return null;
                    return post('/push/subscribe', sub.toJSON()).then(function () { return sub; });
                })
                .catch(function () { return null; });
        });
    }

    function activity(kind, id) {
        currentSub().then(function (sub) {
            if (sub) post('/push/activity', { endpoint: sub.endpoint, listingId: id, kind: kind });
        });
    }

    function savedIds() {
        try {
            var a = JSON.parse(localStorage.getItem('sj_saved') || '[]');
            return Array.isArray(a) ? a : [];
        } catch (e) { return []; }
    }

    function syncSaved() {
        savedIds().slice(0, 30).forEach(function (id) { activity('save', id); });
    }

    function maybeAsk() {
        try {
            var t = Number(localStorage.getItem(DISMISS_KEY) || 0);
            if (Date.now() - t < 14 * 864e5) return;
        } catch (e) { }
        if (document.getElementById('sjPushBanner')) return;

        var b = document.createElement('div');
        b.id = 'sjPushBanner';
        b.className = 'sj-push-banner';
        b.setAttribute('role', 'dialog');
        b.innerHTML =
            '<div class="txt"><strong>Never miss a job</strong>' +
            '<span>Get notified when employers you follow post new jobs.</span></div>' +
            '<div class="btns">' +
            '<button type="button" class="btn btn-primary btn-sm" data-yes>Turn on</button>' +
            '<button type="button" class="btn btn-outline-secondary btn-sm" data-no>Not now</button>' +
            '</div>';
        document.body.appendChild(b);

        function dismiss() {
            try { localStorage.setItem(DISMISS_KEY, String(Date.now())); } catch (e) { }
            b.remove();
        }

        b.querySelector('[data-no]').onclick = dismiss;
        b.querySelector('[data-yes]').onclick = function () {
            b.remove();
            Notification.requestPermission().then(function (p) {
                if (p === 'granted') {
                    subscribe().then(function (sub) { if (sub) syncSaved(); });
                } else {
                    dismiss();
                }
            });
        };
    }

    document.addEventListener('sj:save', function (e) {
        var d = e.detail || {};
        if (Notification.permission === 'granted') activity(d.saved ? 'save' : 'unsave', d.id);
        else if (d.saved && Notification.permission === 'default') maybeAsk();
    });

    // Already allowed: keep the subscription fresh and record job views.
    var page = document.querySelector('[data-listing-id]');
    if (Notification.permission === 'granted') {
        var synced = false;
        try { synced = sessionStorage.getItem('sj_push_synced') === '1'; } catch (e) { }

        (synced ? currentSub() : subscribe()).then(function (sub) {
            if (!sub) return;
            if (!synced) {
                try { sessionStorage.setItem('sj_push_synced', '1'); } catch (e) { }
                syncSaved();
            }
            if (page) post('/push/activity', {
                endpoint: sub.endpoint,
                listingId: Number(page.dataset.listingId),
                kind: 'view'
            });
        });
    }
})();