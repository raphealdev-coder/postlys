/* Postlys drag-and-drop email editor.
   A block model (settings + blocks[]) edited on a 600px canvas, rendered to email-safe
   table HTML. Exposes window.EmailEditor.init({ templates, design, onSync }). */
(function () {
  const FONTS = [
    ["Arial, Helvetica, sans-serif", "Arial"],
    ["'Helvetica Neue', Helvetica, Arial, sans-serif", "Helvetica"],
    ["Georgia, 'Times New Roman', serif", "Georgia"],
    ["'Trebuchet MS', Verdana, sans-serif", "Trebuchet"],
    ["Verdana, Geneva, sans-serif", "Verdana"],
    ["'Courier New', monospace", "Courier"],
  ];
  const PALETTE = [
    ["heading", "Heading", "M6 4v16M18 4v16M6 12h12"],
    ["text", "Text", "M4 6h16M4 12h16M4 18h10"],
    ["image", "Image", "M3 5h18v14H3zM3 15l5-5 4 4 3-3 6 6"],
    ["button", "Button", "M3 9h18v6H3zM7 12h10"],
    ["product", "Product", "M3 7h18l-1.2 13H4.2zM8 7a4 4 0 1 1 8 0"],
    ["divider", "Divider", "M3 12h18"],
    ["spacer", "Spacer", "M12 4v16M8 8l4-4 4 4M8 16l4 4 4-4"],
  ];

  let design = { settings: { pageBg: "#f4f5f7", contentBg: "#ffffff", font: FONTS[0][0] }, blocks: [] };
  let selId = null, dragId = null;
  let templates = [];
  let saved = [];
  let onSync = function () {};

  const esc = s => (s == null ? "" : String(s)).replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
  const escAttr = s => esc(s).replace(/"/g, "&quot;");
  const uid = () => "b" + Math.random().toString(36).slice(2, 8);
  const el = id => document.getElementById(id);

  let deviceMode = "desktop";   // canvas preview width: desktop (600) | mobile (375)

  // Per-block container styling (padding / background / corner radius). All optional with type-aware
  // defaults, so existing designs render unchanged. Applied to both the email <td> and the canvas wrapper.
  function padDefV(t) { return t === "button" ? 14 : (t === "image" || t === "product") ? 12 : t === "divider" ? 8 : t === "spacer" ? 0 : 10; }
  function tdStyle(b) {
    const pv = b._padV != null ? b._padV : padDefV(b.type);
    const ph = b._padH != null ? b._padH : (b.type === "spacer" ? 0 : 32);
    let s = `padding:${pv}px ${ph}px;`;
    if (b._bg) s += `background:${b._bg};`;
    if (b._rad) s += `border-radius:${b._rad}px;`;
    return s;
  }

  function defaults(type) {
    const b = { id: uid(), type };
    if (type === "heading") Object.assign(b, { text: "Your heading", level: 2, size: 24, align: "left", color: "#231a15" });
    if (type === "text") Object.assign(b, { text: "Write something your readers will care about. Keep it short and clear.", align: "left", color: "#55504a", size: 15 });
    if (type === "image") Object.assign(b, { src: "https://images.unsplash.com/photo-1498049794561-7780e7231661?w=1040&h=480&fit=crop", align: "center", width: 100, href: "", alt: "" });
    if (type === "button") Object.assign(b, { text: "Click here", href: "https://", align: "left", bg: "#ea580c", color: "#ffffff", radius: 8 });
    if (type === "divider") Object.assign(b, { color: "#e7e2da" });
    if (type === "spacer") Object.assign(b, { height: 24 });
    if (type === "product") Object.assign(b, { title: "Product name", price: "", image: "", href: "https://", buttonText: "Shop now", align: "center" });
    return b;
  }

  // ── Rendering: email-safe HTML (what we send) ───────────────────────────────
  function blockEmailHtml(b) {
    const pad = tdStyle(b);
    if (b.type === "heading") {
      const tag = "h" + Math.min(3, Math.max(1, b.level || 2));
      return `<tr><td style="${pad}"><${tag} style="margin:0;font-family:inherit;font-weight:700;font-size:${b.size}px;line-height:1.25;color:${b.color};text-align:${b.align};">${b.text || ""}</${tag}></td></tr>`;
    }
    if (b.type === "text")
      return `<tr><td style="${pad}"><div style="font-size:${b.size}px;line-height:1.6;color:${b.color};text-align:${b.align};">${b.text || ""}</div></td></tr>`;
    if (b.type === "image") {
      const img = `<img src="${escAttr(b.src)}" alt="${escAttr(b.alt)}" width="${Math.round(5.6 * (b.width || 100))}" style="display:inline-block;border:0;outline:none;width:${b.width}%;max-width:100%;height:auto;border-radius:6px;" />`;
      const inner = b.href ? `<a href="${escAttr(b.href)}" target="_blank" style="text-decoration:none;">${img}</a>` : img;
      return `<tr><td align="${b.align}" style="${pad}">${inner}</td></tr>`;
    }
    if (b.type === "button") {
      const a = `<a href="${escAttr(b.href)}" target="_blank" style="display:inline-block;background:${b.bg};color:${b.color};font-weight:600;font-size:15px;text-decoration:none;padding:12px 26px;border-radius:${b.radius}px;">${esc(b.text)}</a>`;
      return `<tr><td align="${b.align}" style="${pad}">${a}</td></tr>`;
    }
    if (b.type === "divider")
      return `<tr><td style="${pad}"><div style="border-top:1px solid ${b.color};font-size:0;line-height:0;">&nbsp;</div></td></tr>`;
    if (b.type === "spacer")
      return `<tr><td style="font-size:0;line-height:0;height:${b.height}px;">&nbsp;</td></tr>`;
    if (b.type === "product") {
      const img = b.image ? `<img src="${escAttr(b.image)}" width="260" alt="${escAttr(b.title)}" style="width:100%;max-width:260px;height:auto;border-radius:8px;display:inline-block;border:0;" />` : "";
      const price = b.price ? `<div style="font-size:15px;font-weight:700;color:#231a15;margin:4px 0;">${esc(b.price)}</div>` : "";
      const btn = `<a href="${escAttr(b.href)}" target="_blank" style="display:inline-block;background:#ea580c;color:#ffffff;font-weight:600;font-size:14px;text-decoration:none;padding:9px 22px;border-radius:8px;margin-top:6px;">${esc(b.buttonText || "Shop now")}</a>`;
      return `<tr><td align="${b.align}" style="${pad}"><div style="text-align:${b.align};">${img}<div style="font-size:16px;font-weight:600;color:#231a15;margin-top:8px;">${esc(b.title)}</div>${price}${btn}</div></td></tr>`;
    }
    return "";
  }

  function renderEmailHtml() {
    const s = design.settings;
    const rows = design.blocks.map(blockEmailHtml).join("");
    return `<!doctype html><html><body style="margin:0;padding:0;background:${s.pageBg};">` +
      `<table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:${s.pageBg};margin:0;padding:24px 0;">` +
      `<tr><td align="center" style="padding:24px 12px;">` +
      `<table role="presentation" width="600" cellpadding="0" cellspacing="0" style="width:600px;max-width:600px;background:${s.contentBg};border-radius:14px;overflow:hidden;font-family:${s.font};">` +
      rows +
      `</table></td></tr></table></body></html>`;
  }

  // ── Rendering: editable canvas ──────────────────────────────────────────────
  function blockCanvasInner(b) {
    if (b.type === "heading")
      return `<div class="ced" data-f="text" contenteditable="true" style="outline:none;font-weight:700;font-size:${b.size}px;line-height:1.25;color:${b.color};text-align:${b.align};">${b.text || ""}</div>`;
    if (b.type === "text")
      return `<div class="ced" data-f="text" contenteditable="true" style="outline:none;font-size:${b.size}px;line-height:1.6;color:${b.color};text-align:${b.align};">${b.text || ""}</div>`;
    if (b.type === "image") {
      const img = `<img src="${escAttr(b.src)}" alt="" style="display:inline-block;width:${b.width}%;max-width:100%;border-radius:6px;" />`;
      return `<div style="text-align:${b.align};">${b.src ? img : '<div style="padding:28px;background:#f3f4f6;color:#9ca3af;border-radius:8px;font-size:13px;">Add an image URL in the panel →</div>'}</div>`;
    }
    if (b.type === "button")
      return `<div style="text-align:${b.align};"><span style="display:inline-block;background:${b.bg};color:${b.color};font-weight:600;font-size:15px;padding:12px 26px;border-radius:${b.radius}px;">${esc(b.text)}</span></div>`;
    if (b.type === "divider")
      return `<div style="border-top:1px solid ${b.color};"></div>`;
    if (b.type === "spacer")
      return `<div style="height:${b.height}px;background:repeating-linear-gradient(135deg,#eef0f3,#eef0f3 6px,#fff 6px,#fff 12px);border-radius:4px;"></div>`;
    if (b.type === "product") {
      const img = b.image ? `<img src="${escAttr(b.image)}" style="width:100%;max-width:220px;border-radius:8px;" />` : '<div style="padding:24px;background:#f3f4f6;color:#9ca3af;border-radius:8px;font-size:12px;">Pick a product or add an image →</div>';
      return `<div style="text-align:${b.align};">${img}<div style="font-size:15px;font-weight:600;color:#231a15;margin-top:6px;">${esc(b.title)}</div>${b.price ? `<div style="font-weight:700;margin:2px 0;">${esc(b.price)}</div>` : ""}<span style="display:inline-block;background:#ea580c;color:#fff;font-size:13px;font-weight:600;padding:7px 18px;border-radius:7px;margin-top:4px;">${esc(b.buttonText || "Shop now")}</span></div>`;
    }
    return "";
  }

  function renderCanvas() {
    const c = el("ed-canvas");
    const s = design.settings;
    c.style.background = s.pageBg;
    if (!design.blocks.length) {
      c.innerHTML = `<div class="mx-auto my-10 w-[600px] max-w-full rounded-lg border-2 border-dashed border-stone-300 bg-white p-12 text-center text-stone-400 text-sm">Your email is empty — add a block from the left, or <button type="button" onclick="EmailEditor.openTemplates()" class="text-orange-600 font-semibold">start from a template</button>.</div>`;
      return;
    }
    const inner = design.blocks.map(b => {
      return `<div class="ced-block relative ${b.id === selId ? "sel-on" : ""}" data-id="${b.id}">
          <div style="${tdStyle(b)}">${blockCanvasInner(b)}</div>
          <div class="ced-tools absolute -left-9 top-1/2 -translate-y-1/2 flex-col gap-1">
            <button type="button" title="Drag to reorder" class="ced-handle w-7 h-7 rounded-md bg-white border border-stone-200 shadow-sm flex items-center justify-center text-stone-400 cursor-grab" draggable="true" data-id="${b.id}">⠿</button>
          </div>
          <div class="ced-tools absolute -right-9 top-1/2 -translate-y-1/2 flex-col gap-1">
            <button type="button" title="Duplicate" data-act="dup" data-id="${b.id}" class="w-7 h-7 rounded-md bg-white border border-stone-200 shadow-sm flex items-center justify-center text-stone-400 hover:text-stone-700">⧉</button>
            <button type="button" title="Delete" data-act="del" data-id="${b.id}" class="w-7 h-7 rounded-md bg-white border border-stone-200 shadow-sm flex items-center justify-center text-rose-400 hover:text-rose-600">✕</button>
          </div>
        </div>`;
    }).join("");
    const pageW = deviceMode === "mobile" ? 375 : 600;
    c.innerHTML = deviceBar() +
      `<div class="mx-auto my-6 max-w-full rounded-lg shadow-[0_1px_3px_rgba(0,0,0,0.08),0_8px_24px_-12px_rgba(0,0,0,0.12)] ring-1 ring-black/5 transition-all" style="width:${pageW}px;background:${s.contentBg};font-family:${s.font};">${inner}</div>`;
    wireCanvas();
    wireDeviceBar();
  }

  // Desktop / mobile preview toggle shown above the email page on the canvas.
  function deviceBar() {
    const on = "bg-white shadow-sm text-stone-800", off = "text-stone-500 hover:text-stone-700";
    const b = (m, label, svg) => `<button type="button" data-device="${m}" class="flex items-center gap-1.5 px-3 py-1 rounded-md text-xs font-semibold ${deviceMode === m ? on : off}">${svg}${label}</button>`;
    const deskIcon = '<svg class="w-3.5 h-3.5" fill="none" stroke="currentColor" stroke-width="1.8" viewBox="0 0 24 24"><rect x="2" y="4" width="20" height="13" rx="1.5"/><path d="M8 20h8M12 17v3"/></svg>';
    const mobIcon = '<svg class="w-3.5 h-3.5" fill="none" stroke="currentColor" stroke-width="1.8" viewBox="0 0 24 24"><rect x="7" y="3" width="10" height="18" rx="2"/><path d="M11 18h2"/></svg>';
    return `<div class="sticky top-0 z-10 flex justify-center py-2"><div class="inline-flex gap-1 bg-stone-200/70 backdrop-blur rounded-lg p-1">${b("desktop", "Desktop", deskIcon)}${b("mobile", "Mobile", mobIcon)}</div></div>`;
  }
  function wireDeviceBar() {
    el("ed-canvas").querySelectorAll("[data-device]").forEach(btn => btn.onclick = () => {
      if (deviceMode === btn.dataset.device) return;
      deviceMode = btn.dataset.device; renderCanvas();
    });
  }

  // ── Floating rich-text toolbar (bold / italic / underline / link) ────────────
  let rteEl = null, rteBlockId = null;
  function ensureRte() {
    if (rteEl) return rteEl;
    rteEl = document.createElement("div");
    rteEl.id = "ed-rte";
    rteEl.className = "hidden fixed z-[60] flex items-center gap-0.5 bg-stone-900 text-white rounded-lg shadow-xl px-1 py-1";
    rteEl.innerHTML =
      `<button type="button" data-cmd="bold" title="Bold" class="w-8 h-8 rounded hover:bg-white/15 font-bold text-sm">B</button>` +
      `<button type="button" data-cmd="italic" title="Italic" class="w-8 h-8 rounded hover:bg-white/15 italic text-sm">I</button>` +
      `<button type="button" data-cmd="underline" title="Underline" class="w-8 h-8 rounded hover:bg-white/15 underline text-sm">U</button>` +
      `<span class="w-px h-5 bg-white/20 mx-0.5"></span>` +
      `<button type="button" data-cmd="link" title="Add link" class="px-2.5 h-8 rounded hover:bg-white/15 text-xs font-semibold">Link</button>` +
      `<button type="button" data-cmd="unlink" title="Remove link" class="px-2.5 h-8 rounded hover:bg-white/15 text-xs font-semibold">Unlink</button>` +
      `<button type="button" data-cmd="removeFormat" title="Clear formatting" class="px-2.5 h-8 rounded hover:bg-white/15 text-xs font-semibold">Clear</button>`;
    document.body.appendChild(rteEl);
    rteEl.querySelectorAll("[data-cmd]").forEach(btn => {
      // mousedown + preventDefault so clicking a button never drops the text selection.
      btn.addEventListener("mousedown", e => {
        e.preventDefault();
        const cmd = btn.dataset.cmd;
        try {
          if (cmd === "link") { const url = prompt("Link URL:", "https://"); if (url) document.execCommand("createLink", false, url); }
          else if (cmd === "unlink") document.execCommand("unlink");
          else document.execCommand(cmd);
        } catch (_) {}
        commitRte();
      });
    });
    return rteEl;
  }
  function commitRte() {
    if (!rteBlockId) return;
    const node = el("ed-canvas").querySelector(`.ced-block[data-id="${rteBlockId}"] .ced[contenteditable]`);
    const b = design.blocks.find(x => x.id === rteBlockId);
    if (node && b) { b.text = node.innerHTML; sync(); }
  }
  function showRte(ce, blockId) {
    rteBlockId = blockId;
    const sel = window.getSelection();
    if (!sel || sel.rangeCount === 0 || sel.isCollapsed) { hideRte(); return; }
    const r = sel.getRangeAt(0).getBoundingClientRect();
    if (!r || (r.width === 0 && r.height === 0)) { hideRte(); return; }
    const t = ensureRte();
    t.classList.remove("hidden");
    const tw = t.offsetWidth || 240, th = t.offsetHeight || 40;
    let left = Math.max(8, Math.min(r.left + r.width / 2 - tw / 2, window.innerWidth - tw - 8));
    let top = r.top - th - 8; if (top < 8) top = r.bottom + 8;
    t.style.left = left + "px"; t.style.top = top + "px";
  }
  function hideRte() { if (rteEl) rteEl.classList.add("hidden"); }

  // Update selection chrome without rebuilding the DOM (so a click into text keeps the caret).
  function setSelUI() {
    document.querySelectorAll("#ed-canvas .ced-block").forEach(n => n.classList.toggle("sel-on", n.dataset.id === selId));
  }

  function wireCanvas() {
    el("ed-canvas").querySelectorAll(".ced-block").forEach(node => {
      const id = node.dataset.id;
      node.addEventListener("mousedown", e => {
        if (e.target.closest("[data-act]") || e.target.closest(".ced-handle")) return;
        select(id);
      });
      // contenteditable → model (no re-render, keep the caret)
      node.querySelectorAll(".ced[contenteditable]").forEach(ce => {
        ce.addEventListener("input", () => {
          const b = design.blocks.find(x => x.id === id);
          if (b) { b.text = ce.innerHTML; sync(); }
        });
        ce.addEventListener("focus", () => select(id));
        ce.addEventListener("mouseup", () => showRte(ce, id));
        ce.addEventListener("keyup", () => showRte(ce, id));
        ce.addEventListener("blur", () => setTimeout(hideRte, 150));
      });
      node.querySelector('[data-act="dup"]').onclick = () => dup(id);
      node.querySelector('[data-act="del"]').onclick = () => del(id);
      // drag reorder from the handle
      const handle = node.querySelector(".ced-handle");
      handle.addEventListener("dragstart", e => { dragId = id; e.dataTransfer.effectAllowed = "move"; try { e.dataTransfer.setDragImage(node, 20, 20); } catch (_) {} node.style.opacity = ".4"; });
      handle.addEventListener("dragend", () => { node.style.opacity = ""; clearDropLines(); });
      node.addEventListener("dragover", e => { if (!dragId) return; e.preventDefault(); showDrop(node, e); });
      node.addEventListener("drop", e => { if (!dragId) return; e.preventDefault(); doDrop(id, node, e); });
    });
  }
  function clearDropLines() { el("ed-canvas").querySelectorAll(".ced-block").forEach(n => { n.style.borderTop = ""; n.style.borderBottom = ""; }); }
  function showDrop(node, e) {
    clearDropLines();
    const r = node.getBoundingClientRect();
    if (e.clientY < r.top + r.height / 2) node.style.borderTop = "3px solid #ea580c";
    else node.style.borderBottom = "3px solid #ea580c";
  }
  function doDrop(targetId, node, e) {
    const r = node.getBoundingClientRect();
    const before = e.clientY < r.top + r.height / 2;
    const from = design.blocks.findIndex(b => b.id === dragId);
    if (from < 0) return;
    const moved = design.blocks.splice(from, 1)[0];
    let to = design.blocks.findIndex(b => b.id === targetId);
    if (!before) to += 1;
    design.blocks.splice(to, 0, moved);
    dragId = null; selId = moved.id;
    renderCanvas(); renderInspector(); sync();
  }

  // ── Inspector (right panel) ─────────────────────────────────────────────────
  const row = (label, ctrl) => `<label class="block mb-3"><span class="text-xs font-semibold text-stone-500">${label}</span>${ctrl}</label>`;
  const inp = (prop, val, type = "text") => `<input data-prop="${prop}" type="${type}" value="${escAttr(val)}" class="ed-in mt-1 w-full border border-stone-200 rounded-lg px-2.5 py-1.5 text-sm">`;
  const colr = (prop, val) => `<input data-prop="${prop}" type="color" value="${escAttr(val)}" class="ed-in mt-1 h-9 w-full border border-stone-200 rounded-lg">`;
  const alignBtns = (prop, val) => `<div class="mt-1 flex gap-1" data-align="${prop}">` +
    ["left", "center", "right"].map(a => `<button type="button" data-v="${a}" class="flex-1 py-1.5 rounded-lg border text-xs font-semibold ${val === a ? "border-orange-400 bg-orange-50 text-orange-700" : "border-stone-200 text-stone-500"}">${a[0].toUpperCase() + a.slice(1)}</button>`).join("") + `</div>`;

  function renderInspector() {
    const box = el("ed-inspector");
    const b = design.blocks.find(x => x.id === selId);
    if (!b) { box.innerHTML = emailSettingsPanel(); wireInspector(null); return; }
    let h = `<div class="flex items-center justify-between mb-4"><h3 class="font-bold text-sm capitalize">${b.type} block</h3><button type="button" onclick="EmailEditor.deselect()" class="text-xs text-stone-400 hover:text-stone-700">Email settings →</button></div>`;
    if (b.type === "heading") h += row("Heading text", inp("text", b.text)) + row("Size (px)", inp("size", b.size, "number")) + row("Level", `<select data-prop="level" class="ed-in mt-1 w-full border border-stone-200 rounded-lg px-2.5 py-1.5 text-sm"><option value="1" ${b.level==1?"selected":""}>H1 — largest</option><option value="2" ${b.level==2?"selected":""}>H2</option><option value="3" ${b.level==3?"selected":""}>H3</option></select>`) + row("Alignment", alignBtns("align", b.align)) + row("Colour", colr("color", b.color));
    if (b.type === "text") h += row("Alignment", alignBtns("align", b.align)) + row("Size (px)", inp("size", b.size, "number")) + row("Colour", colr("color", b.color)) + `<p class="text-xs text-stone-400">Tip: type directly on the canvas. Use <code>{{name}}</code> to personalise.</p>`;
    if (b.type === "image") h += row("Image URL", inp("src", b.src)) + row("Link to (optional)", inp("href", b.href)) + row("Width (%)", inp("width", b.width, "number")) + row("Alignment", alignBtns("align", b.align));
    if (b.type === "button") h += row("Button text", inp("text", b.text)) + row("Links to", inp("href", b.href)) + row("Alignment", alignBtns("align", b.align)) + row("Background", colr("bg", b.bg)) + row("Text colour", colr("color", b.color)) + row("Corner radius (px)", inp("radius", b.radius, "number"));
    if (b.type === "divider") h += row("Colour", colr("color", b.color));
    if (b.type === "spacer") h += row("Height (px)", inp("height", b.height, "number"));
    if (b.type === "product") h += `<div class="mb-3"><button type="button" id="prod-pick-btn" class="w-full text-sm font-semibold text-orange-600 border border-orange-200 rounded-lg py-2 hover:bg-orange-50">🛍 Pick from catalogue</button><select id="prod-pick" class="hidden mt-2 w-full border border-stone-200 rounded-lg px-2.5 py-1.5 text-sm bg-white"></select></div>`
      + row("Title", inp("title", b.title)) + row("Price", inp("price", b.price)) + row("Image URL", inp("image", b.image)) + row("Links to", inp("href", b.href)) + row("Button text", inp("buttonText", b.buttonText)) + row("Alignment", alignBtns("align", b.align));
    h += blockStyleSection(b);
    box.innerHTML = h;
    wireInspector(b);
  }

  // Shared "Block styling" controls shown for every block type (padding / radius / background).
  function blockStyleSection(b) {
    const pv = b._padV != null ? b._padV : padDefV(b.type);
    const ph = b._padH != null ? b._padH : (b.type === "spacer" ? 0 : 32);
    return `<div class="mt-4 pt-4 border-t border-stone-100">
      <p class="text-[11px] font-bold uppercase tracking-wider text-stone-400 mb-2">Block styling</p>
      <div class="grid grid-cols-2 gap-2 mb-3">
        <label class="block"><span class="text-xs font-semibold text-stone-500">Padding ↕</span>${inp("_padV", pv, "number")}</label>
        <label class="block"><span class="text-xs font-semibold text-stone-500">Padding ↔</span>${inp("_padH", ph, "number")}</label>
      </div>
      ${row("Corner radius (px)", inp("_rad", b._rad || 0, "number"))}
      <label class="block"><span class="text-xs font-semibold text-stone-500">Background</span>
        <div class="mt-1 flex gap-2 items-center">
          <input data-prop="_bg" type="color" value="${escAttr(b._bg || "#ffffff")}" class="ed-in h-9 flex-1 border border-stone-200 rounded-lg">
          <button type="button" id="blk-bg-clear" class="text-xs font-semibold text-stone-500 hover:text-stone-800 px-2.5 py-2 border border-stone-200 rounded-lg">None</button>
        </div>
      </label>
    </div>`;
  }

  function emailSettingsPanel() {
    const s = design.settings;
    return `<h3 class="font-bold text-sm mb-4">Email settings</h3>
      ${row("Page background", colr("__pageBg", s.pageBg))}
      ${row("Content background", colr("__contentBg", s.contentBg))}
      ${row("Font", `<select data-prop="__font" class="ed-in mt-1 w-full border border-stone-200 rounded-lg px-2.5 py-1.5 text-sm">${FONTS.map(f => `<option value="${escAttr(f[0])}" ${s.font === f[0] ? "selected" : ""}>${f[1]}</option>`).join("")}</select>`)}
      <p class="mt-4 text-xs text-stone-400">Select any block on the canvas to edit it.</p>`;
  }

  function wireInspector(b) {
    const box = el("ed-inspector");
    box.querySelectorAll(".ed-in").forEach(input => {
      input.addEventListener("input", () => {
        const prop = input.dataset.prop;
        let v = input.type === "number" ? parseInt(input.value || "0", 10) : input.value;
        if (prop.startsWith("__")) { design.settings[prop.slice(2)] = v; }
        else if (b) { b[prop] = v; }
        renderCanvas(); sync();
      });
    });
    box.querySelectorAll("[data-align]").forEach(group => {
      group.querySelectorAll("button").forEach(btn => btn.onclick = () => {
        if (b) { b[group.dataset.align] = btn.dataset.v; renderCanvas(); renderInspector(); sync(); }
      });
    });
    const bgClear = el("blk-bg-clear");
    if (bgClear && b) bgClear.onclick = () => { b._bg = ""; renderCanvas(); renderInspector(); sync(); };
    // Product block: load the catalogue into the picker, then fill the block from the chosen product.
    const pickBtn = el("prod-pick-btn"), pick = el("prod-pick");
    if (pickBtn && pick && b) {
      pickBtn.onclick = async () => {
        pickBtn.textContent = "Loading…";
        try {
          const r = await fetch("/products/list"); const items = await r.json();
          if (!items.length) { pickBtn.textContent = "No products yet — add some under Products"; return; }
          pick.innerHTML = '<option value="">Choose a product…</option>' +
            items.map(p => `<option value="${p.id}">${esc(p.title)}${p.price ? " — " + esc(p.price) : ""}</option>`).join("");
          pick.dataset.cat = JSON.stringify(items);
          pick.classList.remove("hidden"); pickBtn.classList.add("hidden");
        } catch (e) { pickBtn.textContent = "Couldn't load catalogue"; }
      };
      pick.onchange = () => {
        const items = JSON.parse(pick.dataset.cat || "[]");
        const p = items.find(x => String(x.id) === pick.value);
        if (p) { b.title = p.title || ""; b.price = p.price || ""; b.image = p.image || ""; b.href = p.url || b.href; renderCanvas(); renderInspector(); sync(); }
      };
    }
  }

  // ── Actions ─────────────────────────────────────────────────────────────────
  function select(id) { selId = id; setSelUI(); renderInspector(); }
  function addBlock(type) {
    const b = defaults(type);
    const at = selId ? design.blocks.findIndex(x => x.id === selId) + 1 : design.blocks.length;
    design.blocks.splice(at, 0, b); selId = b.id;
    renderCanvas(); renderInspector(); sync();
  }
  function dup(id) {
    const i = design.blocks.findIndex(b => b.id === id); if (i < 0) return;
    const copy = JSON.parse(JSON.stringify(design.blocks[i])); copy.id = uid();
    design.blocks.splice(i + 1, 0, copy); selId = copy.id;
    renderCanvas(); renderInspector(); sync();
  }
  function del(id) {
    design.blocks = design.blocks.filter(b => b.id !== id);
    if (selId === id) selId = null;
    renderCanvas(); renderInspector(); sync();
  }

  function sync() {
    const html = renderEmailHtml();
    const bodyField = document.querySelector('[name="BodyHtml"]');
    const designField = document.querySelector('[name="DesignJson"]');
    if (bodyField) bodyField.value = html;
    if (designField) designField.value = JSON.stringify(design);
    onSync(html);
  }

  // ── Templates gallery ───────────────────────────────────────────────────────
  function miniPreview(d) {
    const s = d.settings || {};
    const rows = (d.blocks || []).slice(0, 7).map(b => {
      if (b.type === "heading") return `<div style="height:7px;width:70%;background:${b.color || "#231a15"};border-radius:2px;margin:4px auto 4px ${b.align === "center" ? "auto" : "6px"};"></div>`;
      if (b.type === "text") return `<div style="margin:3px 6px;"><div style="height:3px;background:#cfc9c0;border-radius:2px;margin:2px 0;"></div><div style="height:3px;width:85%;background:#cfc9c0;border-radius:2px;"></div></div>`;
      if (b.type === "image") return `<div style="height:26px;margin:4px 6px;background:#d8d2c8;border-radius:3px;"></div>`;
      if (b.type === "button") return `<div style="height:9px;width:38%;background:${b.bg || "#ea580c"};border-radius:3px;margin:5px auto 5px ${b.align === "center" ? "auto" : "6px"};"></div>`;
      if (b.type === "product") return `<div style="text-align:center;margin:4px;"><div style="height:24px;width:40%;margin:0 auto;background:#d8d2c8;border-radius:3px;"></div><div style="height:4px;width:50%;margin:3px auto;background:#cfc9c0;border-radius:2px;"></div><div style="height:7px;width:28%;margin:2px auto;background:#ea580c;border-radius:3px;"></div></div>`;
      if (b.type === "divider") return `<div style="border-top:1px solid #e0dacf;margin:4px 6px;"></div>`;
      return `<div style="height:6px;"></div>`;
    }).join("");
    return `<div style="background:${s.pageBg || "#f4f5f7"};padding:8px;"><div style="background:${s.contentBg || "#fff"};border-radius:6px;padding:4px 0;min-height:120px;">${rows}</div></div>`;
  }
  function card(design, name, blurb, kind, i) {
    return `<button type="button" data-kind="${kind}" data-i="${i}" class="text-left rounded-xl border border-stone-200 hover:border-orange-400 hover:shadow-md transition overflow-hidden bg-white">
        <div class="h-36 overflow-hidden border-b border-stone-100">${miniPreview(design)}</div>
        <div class="p-3"><div class="font-semibold text-sm">${esc(name)}</div><div class="text-xs text-stone-500 mt-0.5 leading-snug">${esc(blurb)}</div></div>
      </button>`;
  }
  function parseSaved(s) { try { return typeof s.design === "string" ? JSON.parse(s.design) : s.design; } catch (_) { return { settings: {}, blocks: [] }; } }
  function openTemplates() {
    const grid = el("ed-tpl-grid");
    let html = "";
    if (saved.length) {
      html += `<div class="col-span-full text-xs font-bold uppercase tracking-wider text-stone-400">Your templates</div>`;
      html += saved.map((t, i) => card(parseSaved(t), t.name, "Saved template", "saved", i)).join("");
      html += `<div class="col-span-full text-xs font-bold uppercase tracking-wider text-stone-400 mt-2">Starters</div>`;
    }
    html += templates.map((t, i) => card(t.design, t.name, t.blurb, "starter", i)).join("");
    grid.innerHTML = html;
    grid.querySelectorAll("[data-kind]").forEach(btn => btn.onclick = () => {
      const i = +btn.dataset.i;
      loadDesign(btn.dataset.kind === "saved" ? parseSaved(saved[i]) : templates[i].design);
      closeTemplates();
    });
    el("ed-tpl-modal").classList.remove("hidden");
  }
  function closeTemplates() { el("ed-tpl-modal").classList.add("hidden"); }

  function loadDesign(d) {
    design = JSON.parse(JSON.stringify(d));
    design.settings = Object.assign({ pageBg: "#f4f5f7", contentBg: "#ffffff", font: FONTS[0][0] }, design.settings || {});
    (design.blocks || []).forEach(b => { if (!b.id) b.id = uid(); });
    if (!design.blocks) design.blocks = [];
    selId = null;
    renderCanvas(); renderInspector(); sync();
  }

  function openPreview() {
    el("ed-preview").srcdoc = renderEmailHtml();
    el("ed-preview-modal").classList.remove("hidden");
    previewMode("desktop");
  }
  function closePreview() { el("ed-preview-modal").classList.add("hidden"); }
  function previewMode(mode) {
    var f = el("ed-preview"), d = el("pv-desktop"), m = el("pv-mobile");
    if (!f) return;
    var on = "bg-stone-100 text-stone-800", off = "text-stone-500 hover:bg-stone-50";
    if (mode === "mobile") {
      f.style.maxWidth = "375px";
      if (m) m.className = "px-3 py-1.5 " + on; if (d) d.className = "px-3 py-1.5 " + off;
    } else {
      f.style.maxWidth = "100%";
      if (d) d.className = "px-3 py-1.5 " + on; if (m) m.className = "px-3 py-1.5 " + off;
    }
  }

  // ── Init ────────────────────────────────────────────────────────────────────
  function buildPalette() {
    el("ed-palette").innerHTML = PALETTE.map(p =>
      `<button type="button" data-add="${p[0]}" class="flex items-center gap-2.5 w-full px-3 py-2.5 rounded-lg border border-stone-200 bg-white hover:border-orange-400 hover:bg-orange-50/40 text-sm font-medium text-stone-700 transition">
        <svg class="w-4 h-4 text-stone-400" fill="none" stroke="currentColor" stroke-width="1.8" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" d="${p[2]}"/></svg>${p[1]}</button>`).join("");
    el("ed-palette").querySelectorAll("[data-add]").forEach(btn => btn.onclick = () => addBlock(btn.dataset.add));
  }

  window.EmailEditor = {
    init(opts) {
      templates = opts.templates || [];
      saved = opts.savedTemplates || [];
      onSync = opts.onSync || function () {};
      buildPalette();
      let start = null;
      if (opts.design) { try { start = typeof opts.design === "string" ? JSON.parse(opts.design) : opts.design; } catch (_) {} }
      if (start && start.blocks && start.blocks.length) loadDesign(start);
      else { loadDesign((templates[0] && templates[0].design) || { settings: {}, blocks: [] }); }
    },
    openTemplates, closeTemplates, openPreview, closePreview, previewMode,
    deselect() { selId = null; renderCanvas(); renderInspector(); },
    loadDesign(d) { loadDesign(d); },
    flush: sync,
  };
})();
