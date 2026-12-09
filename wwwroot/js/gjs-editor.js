/* Postlys campaign editor — GrapesJS engine (newsletter preset) behind a compatibility shim.
   Exposes window.EmailEditor with the same surface the Editor view already calls
   (init / flush / loadDesign / openTemplates / closeTemplates / openPreview / closePreview / previewMode),
   so the existing top-bar, settings and modals keep working unchanged.
   - BodyHtml field  = email-safe inlined HTML (what we send) — contract preserved.
   - DesignJson field = GrapesJS project JSON (replaces the old custom block model).
   Old drafts (custom-format DesignJson) are imported from their saved BodyHtml so they open editable. */
(function () {
  let editor = null;
  const el = id => document.getElementById(id);
  const fieldBody = () => document.querySelector('[name="BodyHtml"]');
  const fieldDesign = () => document.querySelector('[name="DesignJson"]');

  // A few email-safe starter layouts (table-based, 600px). GrapesJS imports these as editable components.
  const STARTERS = [
    { name: "Blank", blurb: "Start from scratch", html:
      `<table width="600" style="width:600px;max-width:100%;margin:0 auto;background:#ffffff;font-family:Arial,Helvetica,sans-serif;"><tr><td style="padding:24px 32px;"><h1 style="margin:0 0 12px;font-size:24px;color:#1c1917;">Your heading</h1><p style="margin:0;font-size:15px;line-height:1.6;color:#55504a;">Start writing your email here. Use the blocks on the left to add sections, images, buttons and columns.</p></td></tr></table>` },
    { name: "Welcome", blurb: "Greet new subscribers", html:
      `<table width="600" style="width:600px;max-width:100%;margin:0 auto;background:#ffffff;font-family:Arial,Helvetica,sans-serif;"><tr><td style="padding:28px 32px;text-align:center;"><h1 style="margin:0 0 10px;font-size:26px;color:#1c1917;">Welcome, {{name}} 👋</h1><p style="margin:0 0 20px;font-size:15px;line-height:1.6;color:#55504a;">Thanks for joining. Here's a little something to get you started.</p><a href="https://" style="display:inline-block;background:#ea580c;color:#ffffff;font-weight:600;font-size:15px;text-decoration:none;padding:12px 28px;border-radius:8px;">Shop now</a></td></tr></table>` },
    { name: "Promo", blurb: "Highlight an offer", html:
      `<table width="600" style="width:600px;max-width:100%;margin:0 auto;background:#ffffff;font-family:Arial,Helvetica,sans-serif;"><tr><td style="padding:0;"><img src="https://images.unsplash.com/photo-1498049794561-7780e7231661?w=1200&h=500&fit=crop" style="width:100%;display:block;" alt=""/></td></tr><tr><td style="padding:24px 32px;text-align:center;"><h1 style="margin:0 0 8px;font-size:24px;color:#1c1917;">20% off this week</h1><p style="margin:0 0 18px;font-size:15px;line-height:1.6;color:#55504a;">A limited-time treat for our subscribers. Use code <b>SAVE20</b> at checkout.</p><a href="https://" style="display:inline-block;background:#ea580c;color:#fff;font-weight:600;font-size:15px;text-decoration:none;padding:12px 28px;border-radius:8px;">Grab the deal</a></td></tr></table>` },
  ];

  function inlinedHtml() {
    if (!editor) return "";
    let html;
    try { html = editor.runCommand("gjs-get-inlined-html"); }
    catch (_) { html = editor.getHtml() + "<style>" + editor.getCss() + "</style>"; }
    // GrapesJS wraps output in its own <body>…</body>; strip it so the server's Branding.Wrap shell
    // doesn't produce nested <body> tags. Store just the inner content fragment.
    const m = html.match(/<body[^>]*>([\s\S]*)<\/body>/i);
    return (m ? m[1] : html).trim();
  }
  function syncFields() {
    if (!editor) return;
    const b = fieldBody(), d = fieldDesign();
    if (b) b.value = inlinedHtml();
    if (d) { try { d.value = JSON.stringify(editor.getProjectData()); } catch (_) {} }
  }

  // Custom white top toolbar (undo/redo · device · preview · code) in #gjs-top.
  function buildTopToolbar() {
    const top = el("gjs-top"); if (!top) return;
    const I = {
      undo: '<svg width="17" height="17" fill="none" stroke="currentColor" stroke-width="2" viewBox="0 0 24 24"><path d="M3 7v6h6"/><path d="M3 13a9 9 0 1 0 3-7.7L3 8"/></svg>',
      redo: '<svg width="17" height="17" fill="none" stroke="currentColor" stroke-width="2" viewBox="0 0 24 24"><path d="M21 7v6h-6"/><path d="M21 13a9 9 0 1 1-3-7.7L21 8"/></svg>',
      desktop: '<svg width="17" height="17" fill="none" stroke="currentColor" stroke-width="1.9" viewBox="0 0 24 24"><rect x="2" y="4" width="20" height="13" rx="1.5"/><path d="M8 20h8M12 17v3"/></svg>',
      mobile: '<svg width="17" height="17" fill="none" stroke="currentColor" stroke-width="1.9" viewBox="0 0 24 24"><rect x="7" y="3" width="10" height="18" rx="2"/><path d="M11 18h2"/></svg>',
      preview: '<svg width="17" height="17" fill="none" stroke="currentColor" stroke-width="1.9" viewBox="0 0 24 24"><path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7-10-7-10-7z"/><circle cx="12" cy="12" r="3"/></svg>',
      code: '<svg width="17" height="17" fill="none" stroke="currentColor" stroke-width="2" viewBox="0 0 24 24"><path d="M8 9l-4 3 4 3M16 9l4 3-4 3"/></svg>',
    };
    top.innerHTML =
      `<button type="button" data-t="undo" title="Undo">${I.undo}</button>` +
      `<button type="button" data-t="redo" title="Redo">${I.redo}</button>` +
      `<span class="sep"></span>` +
      `<button type="button" data-t="desktop" class="on" title="Desktop">${I.desktop}</button>` +
      `<button type="button" data-t="mobile" title="Mobile view">${I.mobile}</button>` +
      `<span class="sep"></span>` +
      `<button type="button" data-t="preview" title="Preview">${I.preview}</button>` +
      `<button type="button" data-t="code" title="View HTML">${I.code}</button>` +
      `<span class="sep"></span>` +
      `<button type="button" data-t="product" title="Insert product from catalogue" style="font-size:16px;">🛍</button>`;
    const setDev = m => { top.querySelector('[data-t="desktop"]').classList.toggle("on", m === "desktop"); top.querySelector('[data-t="mobile"]').classList.toggle("on", m === "mobile"); };
    top.querySelectorAll("button").forEach(b => b.onclick = () => {
      const t = b.dataset.t;
      if (t === "undo") editor.UndoManager.undo();
      else if (t === "redo") editor.UndoManager.redo();
      else if (t === "desktop") { editor.setDevice("Desktop"); setDev("desktop"); }
      else if (t === "mobile") { editor.setDevice("Mobile"); setDev("mobile"); }
      else if (t === "preview") window.EmailEditor.openPreview();
      else if (t === "code") { try { editor.runCommand("export-template"); } catch (_) {} }
      else if (t === "product") { try { editor.runCommand("postlys-product"); } catch (_) {} }
    });
  }

  // Right panel: show the empty hint until a block is selected; Layers toggle.
  let layersOn = false;
  function refreshRight() {
    const empty = el("gjs-settings-empty"), tr = el("gjs-traits"), st = el("gjs-styles");
    if (!empty) return;
    const sel = editor && editor.getSelected();
    if (layersOn) { empty.style.display = "none"; tr.style.display = "none"; st.style.display = "none"; return; }
    const show = !!sel;
    empty.style.display = show ? "none" : "";
    tr.style.display = show ? "" : "none";
    st.style.display = show ? "" : "none";
  }
  function wireRightPanel() {
    editor.on("component:selected", refreshRight);
    editor.on("component:deselected", refreshRight);
    const tgl = el("gjs-layers-toggle"), lay = el("gjs-layers"), title = el("gjs-right-title");
    if (tgl) tgl.onclick = () => {
      layersOn = !layersOn;
      if (lay) lay.classList.toggle("hidden", !layersOn);
      if (title) title.textContent = layersOn ? "Layers" : "Settings";
      tgl.textContent = layersOn ? "Settings" : "Layers";
      refreshRight();
    };
    refreshRight();
  }

  function initGjs(startDesign) {
    const preset = window.grapesjsPresetNewsletter || window["grapesjs-preset-newsletter"];
    let tuiPlugin = window["grapesjs-tui-image-editor"] || window.grapesjsTuiImageEditor;
    if (tuiPlugin && typeof tuiPlugin !== "function" && tuiPlugin.default) tuiPlugin = tuiPlugin.default;
    const plugins = [];
    if (preset) plugins.push(preset);
    // Double-clicking an image opens the TOAST UI editor (crop / resize / rotate / flip / filters).
    if (typeof tuiPlugin === "function" && window.tui && window.tui.ImageEditor) plugins.push(ed => tuiPlugin(ed, {
      config: { includeUI: { initMenu: "crop", menuBarPosition: "left" } },
      labelImageEditor: "Edit image", labelApply: "Apply", height: "600px", width: "100%",
    }));
    editor = grapesjs.init({
      container: "#gjs",
      height: "100%",
      fromElement: false,
      storageManager: false,
      assetManager: { upload: false, dropzone: false },   // Phase C wires real uploads; URL-paste works now
      // Mount each manager into our own Klaviyo-style panels instead of GrapesJS's dark built-in ones.
      blockManager: { appendTo: "#gjs-blocks" },
      selectorManager: { componentFirst: true, appendTo: "#gjs-selectors" },
      styleManager: { appendTo: "#gjs-styles" },
      traitManager: { appendTo: "#gjs-traits" },
      layerManager: { appendTo: "#gjs-layers" },
      panels: { defaults: [] },   // no built-in panels; we build our own white top toolbar
      deviceManager: { devices: [
        { name: "Desktop", width: "" },
        { name: "Mobile", width: "375px", widthMedia: "480px" },
      ] },
      plugins: plugins,
      pluginsOpts: {},
    });

    buildTopToolbar();
    wireRightPanel();

    // ── Postlys additions: merge tags + product catalogue ──────────────────────
    // Merge-tag button inside the inline rich-text toolbar: inserts {{key}} at the caret.
    try {
      editor.RichTextEditor.add("postlys-merge", {
        icon: "{ }",
        attributes: { title: "Insert personalisation tag (e.g. name, email)" },
        result: rte => { const t = prompt("Personalisation tag key — e.g. name, email, or a custom field:", "name"); if (t && t.trim()) rte.insertHTML("{{" + t.trim() + "}}"); },
      });
    } catch (_) {}

    // Product card HTML (email-safe) built from a catalogue item.
    function productCardHtml(p) {
      const img = p.image ? `<img src="${(p.image || "").replace(/"/g, "&quot;")}" alt="" style="width:100%;max-width:260px;height:auto;border-radius:8px;display:block;margin:0 auto;"/>` : "";
      const price = p.price ? `<div style="font-size:15px;font-weight:700;color:#1c1917;margin:6px 0;">${p.price}</div>` : "";
      const name = (p.title || "Product").replace(/</g, "&lt;");
      const href = (p.url || "https://").replace(/"/g, "&quot;");
      return `<table width="100%" style="width:100%;font-family:Arial,Helvetica,sans-serif;"><tr><td align="center" style="padding:14px 24px;text-align:center;">${img}<div style="font-size:16px;font-weight:600;color:#1c1917;margin-top:8px;">${name}</div>${price}<a href="${href}" style="display:inline-block;background:#ea580c;color:#ffffff;font-weight:600;font-size:14px;text-decoration:none;padding:9px 22px;border-radius:8px;margin-top:6px;">Shop now</a></td></tr></table>`;
    }

    // "Insert product" command → catalogue picker modal → appends the chosen product card.
    editor.Commands.add("postlys-product", {
      async run(ed) {
        ed.Modal.open({ title: "Insert a product" });
        const box = document.createElement("div"); box.style.padding = "14px"; box.textContent = "Loading your catalogue…";
        ed.Modal.setContent(box);
        try {
          const items = await (await fetch("/products/list")).json();
          if (!items.length) { box.textContent = "No products yet — add some under Products, then try again."; return; }
          box.innerHTML = '<div style="display:grid;grid-template-columns:repeat(3,1fr);gap:10px;max-height:60vh;overflow:auto;">' +
            items.map((p, i) => `<button type="button" data-i="${i}" style="text-align:left;border:1px solid #e5e7eb;border-radius:8px;padding:8px;background:#fff;cursor:pointer;">${p.image ? `<img src="${(p.image || "").replace(/"/g, "&quot;")}" style="width:100%;height:84px;object-fit:cover;border-radius:6px;display:block;">` : '<div style="height:84px;background:#f3f4f6;border-radius:6px;"></div>'}<div style="font-weight:600;font-size:12px;margin-top:5px;line-height:1.2;">${(p.title || "").replace(/</g, "&lt;")}</div><div style="font-size:11px;color:#6b7280;">${(p.price || "").replace(/</g, "&lt;")}</div></button>`).join("") + "</div>";
          box.querySelectorAll("[data-i]").forEach(btn => btn.onclick = () => { ed.addComponents(productCardHtml(items[+btn.dataset.i])); ed.Modal.close(); syncFields(); });
        } catch (e) { box.textContent = "Couldn't load the catalogue."; }
      },
    });
    let loaded = false;
    if (startDesign && (startDesign.pages || startDesign.styles || startDesign.assets)) {
      try { editor.loadProjectData(startDesign); loaded = true; } catch (_) {}
    }
    if (!loaded) {
      const existing = fieldBody() && fieldBody().value;
      if (existing && existing.trim().length > 20) { editor.setComponents(existing); loaded = true; }  // old draft → import its HTML
    }
    if (!loaded) editor.setComponents(STARTERS[0].html);

    const debounced = (() => { let t; return () => { clearTimeout(t); t = setTimeout(syncFields, 250); }; })();
    editor.on("update", debounced);
    editor.on("component:update", debounced);
    editor.on("component:add component:remove", debounced);
    syncFields();
    window._gjs = editor;  // for debugging/verification
  }

  function renderTemplateGallery() {
    const grid = el("ed-tpl-grid");
    if (!grid) return;
    grid.innerHTML = STARTERS.map((t, i) =>
      `<button type="button" data-i="${i}" class="text-left rounded-xl border border-stone-200 hover:border-orange-400 hover:shadow-md transition overflow-hidden bg-white">
        <div class="h-36 overflow-hidden border-b border-stone-100 bg-stone-50 flex items-center justify-center text-stone-300 text-4xl">✉</div>
        <div class="p-3"><div class="font-semibold text-sm">${t.name}</div><div class="text-xs text-stone-500 mt-0.5">${t.blurb}</div></div>
      </button>`).join("");
    grid.querySelectorAll("[data-i]").forEach(b => b.onclick = () => {
      editor.setComponents(STARTERS[+b.dataset.i].html); syncFields(); EmailEditor.closeTemplates();
    });
  }

  window.EmailEditor = {
    init(opts) {
      let start = null;
      if (opts && opts.design) {
        try { start = typeof opts.design === "string" ? (opts.design ? JSON.parse(opts.design) : null) : opts.design; } catch (_) { start = null; }
      }
      // Old custom-format design ({settings,blocks}) can't load into GrapesJS → fall back to importing BodyHtml.
      if (start && start.blocks && !start.pages) start = null;
      initGjs(start);
    },
    flush: syncFields,
    loadDesign(d) {
      if (!editor) return;
      if (typeof d === "string") { editor.setComponents(d); }
      else if (d && d.pages) { try { editor.loadProjectData(d); } catch (_) {} }
      // old {settings,blocks} format is ignored here (AI-write returns HTML from Phase B on)
      syncFields();
    },
    openTemplates() { renderTemplateGallery(); const m = el("ed-tpl-modal"); if (m) m.classList.remove("hidden"); },
    closeTemplates() { const m = el("ed-tpl-modal"); if (m) m.classList.add("hidden"); },
    openPreview() { const f = el("ed-preview"); if (f) f.srcdoc = inlinedHtml(); const m = el("ed-preview-modal"); if (m) m.classList.remove("hidden"); this.previewMode("desktop"); },
    closePreview() { const m = el("ed-preview-modal"); if (m) m.classList.add("hidden"); },
    previewMode(mode) {
      const f = el("ed-preview"), d = el("pv-desktop"), m = el("pv-mobile");
      if (!f) return;
      const on = "px-3 py-1.5 bg-stone-100 text-stone-800", off = "px-3 py-1.5 text-stone-500 hover:bg-stone-50";
      if (mode === "mobile") { f.style.maxWidth = "375px"; if (m) m.className = on; if (d) d.className = off; }
      else { f.style.maxWidth = "100%"; if (d) d.className = on; if (m) m.className = off; }
    },
    deselect() {},
  };
})();
