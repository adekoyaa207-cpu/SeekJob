(function () {
    function format(el) {
        var d = new Date(el.getAttribute("datetime"));
        if (isNaN(d)) return;
        var mode = el.getAttribute("data-mode") || "date";
        var text;

        if (mode === "ago") {
            var s = Math.floor((Date.now() - d.getTime()) / 1000);
            if (s < 60) text = "just now";
            else if (s < 3600) text = Math.floor(s / 60) + " min ago";
            else if (s < 86400) text = Math.floor(s / 3600) + " hr ago";
            else if (s < 86400 * 30) {
                var days = Math.floor(s / 86400);
                text = days + (days === 1 ? " day ago" : " days ago");
            } else {
                text = d.toLocaleDateString(undefined, { day: "2-digit", month: "short", year: "numeric" });
            }
        } else if (mode === "datetime") {
            text = d.toLocaleString(undefined, {
                day: "2-digit", month: "short", year: "numeric",
                hour: "numeric", minute: "2-digit"
            });
        } else {
            text = d.toLocaleDateString(undefined, { day: "2-digit", month: "short", year: "numeric" });
        }

        el.textContent = text;
        el.title = d.toLocaleString(undefined, {
            day: "2-digit", month: "short", year: "numeric",
            hour: "numeric", minute: "2-digit", timeZoneName: "short"
        });
    }

    function run() {
        document.querySelectorAll("time.local-time").forEach(format);
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", run);
    } else {
        run();
    }
})();