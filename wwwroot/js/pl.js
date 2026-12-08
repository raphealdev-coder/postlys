/*! Postlys onsite tracking pixel.
 *  Add to your site before </body>:
 *    <script async src="https://app.postlys.com/js/pl.js?company_id=YOUR_PIXEL_KEY"></script>
 *  Then, wherever you know who the visitor is (e.g. after login / at checkout):
 *    postlys.identify('shopper@example.com');
 *  Custom events:
 *    postlys.track('viewed_product', { url: location.href, title: document.title });
 *  Safe to load on every page. First-party only: the visitor id lives in this site's localStorage; Postlys
 *  never sets a cross-site cookie. The key in the URL is PUBLIC — it only names the workspace. */
(function () {
  "use strict";
  try {
    // Resolve our own origin + the company_id from this very <script> tag.
    var me = document.currentScript ||
      (function () { var s = document.getElementsByTagName("script"); return s[s.length - 1]; })();
    var src = (me && me.src) || "";
    var base, cid = "";
    try { var u = new URL(src); base = u.origin; cid = u.searchParams.get("company_id") || ""; }
    catch (e) { return; }
    if (!cid) return;

    var LS_VID = "pl_vid", LS_EMAIL = "pl_eid";
    function store(k, v) { try { localStorage.setItem(k, v); } catch (e) {} }
    function read(k) { try { return localStorage.getItem(k) || ""; } catch (e) { return ""; } }

    function uuid() {
      try { if (crypto && crypto.randomUUID) return crypto.randomUUID(); } catch (e) {}
      return "xxxxxxxxxxxx4xxxyxxxxxxxxxxxxxxx".replace(/[xy]/g, function (c) {
        var r = (Math.random() * 16) | 0; return (c === "x" ? r : (r & 0x3) | 0x8).toString(16);
      });
    }

    var vid = read(LS_VID);
    if (!vid) { vid = uuid(); store(LS_VID, vid); }

    // Fire-and-forget GET beacon → /px/e. An image needs no CORS/preflight and never blocks the page.
    function beacon(params) {
      var q = "?k=" + encodeURIComponent(cid) + "&v=" + encodeURIComponent(vid);
      for (var key in params) {
        if (params[key] == null || params[key] === "") continue;
        q += "&" + key + "=" + encodeURIComponent(String(params[key]).slice(0, 600));
      }
      var em = read(LS_EMAIL);
      if (em && !("e" in params)) q += "&e=" + encodeURIComponent(em);
      try { var img = new Image(); img.src = base + "/px/e" + q; } catch (e) {}
    }

    function page() { beacon({ t: "page", u: location.href, ti: document.title }); }

    var postlys = {
      _cid: cid,
      identify: function (email) {
        if (!email || String(email).indexOf("@") < 0) return;
        email = String(email).trim().toLowerCase();
        store(LS_EMAIL, email);
        beacon({ t: "identify", e: email, u: location.href, ti: document.title });
      },
      track: function (type, props) {
        props = props || {};
        beacon({ t: type || "event", u: props.url || location.href, ti: props.title || document.title, e: props.email });
      },
      page: page,
      reset: function () { store(LS_EMAIL, ""); }
    };

    // Drain any calls queued before this script loaded: window.postlys = window.postlys || [] then .push([...]).
    var pending = window.postlys;
    window.postlys = postlys;
    if (pending && pending.q && pending.q.length) {
      pending.q.forEach(function (args) {
        var fn = args[0]; if (postlys[fn]) postlys[fn].apply(postlys, args.slice(1));
      });
    }

    // Track the first page view, then SPA navigations (history API + back/forward).
    if (document.readyState === "complete" || document.readyState === "interactive") page();
    else window.addEventListener("DOMContentLoaded", page);

    var lastUrl = location.href;
    function onNav() { if (location.href !== lastUrl) { lastUrl = location.href; page(); } }
    ["pushState", "replaceState"].forEach(function (m) {
      var orig = history[m];
      if (typeof orig === "function") {
        history[m] = function () { var r = orig.apply(this, arguments); setTimeout(onNav, 0); return r; };
      }
    });
    window.addEventListener("popstate", onNav);
  } catch (e) { /* never break the host page */ }
})();
