/* Postlys popup — drop this on any site to show a signup form as an overlay.
 * <script src="https://postlys.com/popup.js"
 *         data-postlys-form="your-form-slug"
 *         data-trigger="delay"   (delay | exit | immediate)
 *         data-delay="5"          (seconds, for trigger=delay)
 *         data-once="true"></script>  (once per visitor)
 */
(function () {
    var s = document.currentScript;
    if (!s) return;
    var slug = s.getAttribute('data-postlys-form');
    if (!slug) return;
    var origin;
    try { origin = new URL(s.src, location.href).origin; } catch (e) { origin = ''; }
    var trigger = (s.getAttribute('data-trigger') || 'delay').toLowerCase();
    var delay = parseInt(s.getAttribute('data-delay') || '5', 10);
    var once = (s.getAttribute('data-once') || 'true') !== 'false';
    var key = 'postlys_popup_' + slug;

    function shownBefore() { try { return once && localStorage.getItem(key) === '1'; } catch (e) { return false; } }
    function markShown() { try { localStorage.setItem(key, '1'); } catch (e) { } }
    if (shownBefore()) return;

    var opened = false;
    function open() {
        if (opened || shownBefore()) return;
        opened = true; markShown();

        var ov = document.createElement('div');
        ov.setAttribute('style', 'position:fixed;inset:0;z-index:2147483647;background:rgba(20,10,5,.55);display:flex;align-items:center;justify-content:center;padding:16px;');
        var box = document.createElement('div');
        box.setAttribute('style', 'position:relative;width:100%;max-width:440px;background:#fff;border-radius:16px;box-shadow:0 30px 80px rgba(0,0,0,.35);overflow:hidden;');
        var close = document.createElement('button');
        close.innerHTML = '&times;'; close.setAttribute('aria-label', 'Close');
        close.setAttribute('style', 'position:absolute;top:6px;right:12px;z-index:2;border:0;background:transparent;font-size:28px;line-height:1;color:#78716c;cursor:pointer;');
        var ifr = document.createElement('iframe');
        ifr.src = origin + '/f/' + encodeURIComponent(slug) + '?embed=true';
        ifr.setAttribute('style', 'width:100%;height:480px;border:0;display:block;');
        ifr.setAttribute('title', 'Signup form');

        function destroy() { try { document.body.removeChild(ov); } catch (e) { } window.removeEventListener('message', onMsg); document.removeEventListener('keydown', onKey); }
        function onKey(e) { if (e.key === 'Escape') destroy(); }
        function onMsg(ev) { if (origin && ev.origin === origin && ev.data === 'postlys:submitted') setTimeout(destroy, 1600); }

        close.onclick = destroy;
        ov.addEventListener('click', function (e) { if (e.target === ov) destroy(); });
        document.addEventListener('keydown', onKey);
        window.addEventListener('message', onMsg);

        box.appendChild(close); box.appendChild(ifr); ov.appendChild(box); document.body.appendChild(ov);
    }

    if (trigger === 'immediate') {
        open();
    } else if (trigger === 'exit') {
        document.addEventListener('mouseout', function (e) { if (!e.relatedTarget && e.clientY <= 0) open(); });
        setTimeout(open, 20000); // mobile fallback (no exit-intent on touch)
    } else { // delay
        setTimeout(open, Math.max(0, delay) * 1000);
    }
})();
