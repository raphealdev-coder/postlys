/* Postlys segment builder: a dynamic rules list with field-aware operators + value inputs,
   a hidden RulesJson posted with the form, and a live matching-count preview. */
(function () {
  const FIELDS = [].concat(window.__builtins || [], window.__custom || []);
  const LISTS = window.__lists || [];
  let rules = Array.isArray(window.__rules) ? window.__rules.slice() : [];

  // Operators available per field type, with human labels.
  const OPS = {
    text: [["equals", "is"], ["not_equals", "is not"], ["contains", "contains"], ["not_contains", "doesn't contain"], ["is_set", "is set"], ["is_not_set", "is empty"]],
    number: [["equals", "is"], ["not_equals", "is not"], ["gt", "greater than"], ["lt", "less than"], ["is_set", "is set"], ["is_not_set", "is empty"]],
    date: [["in_last_days", "in the last (days)"], ["after", "after"], ["before", "before"], ["is_set", "is set"]],
    enum: [["equals", "is"], ["not_equals", "is not"]],
    bool: [["is_true", "subscribed"], ["is_false", "unsubscribed"]],
    activity: [["is_true", "yes"], ["is_false", "no"]],
    list: [["equals", "is"], ["not_equals", "is not"], ["is_set", "on any list"], ["is_not_set", "on no list"]],
    tags: [["has", "has tag"], ["not_has", "doesn't have tag"], ["is_set", "has any tag"], ["is_not_set", "has no tags"]]
  };
  const NO_VALUE = new Set(["is_set", "is_not_set", "is_true", "is_false"]);

  const esc = s => { const d = document.createElement("div"); d.textContent = s == null ? "" : s; return d.innerHTML; };
  const fieldDef = f => FIELDS.find(x => x.field === f) || FIELDS[0];
  const $rules = document.getElementById("rules");

  function valueControl(def, rule) {
    if (NO_VALUE.has(rule.op)) return "";
    const v = rule.value == null ? "" : rule.value;
    if (def.type === "enum")
      return `<select data-k="value" class="border border-stone-200 rounded-lg px-2 py-1.5 text-sm bg-white">${def.options.map(o => { const ov = (o && o.v != null) ? o.v : o; const ol = (o && o.l != null) ? o.l : o; return `<option value="${esc(ov)}" ${String(ov) === String(v) ? "selected" : ""}>${esc(ol)}</option>`; }).join("")}</select>`;
    if (def.type === "list")
      return `<select data-k="value" class="border border-stone-200 rounded-lg px-2 py-1.5 text-sm bg-white">${LISTS.map(l => `<option value="${l.id}" ${String(l.id) === String(v) ? "selected" : ""}>${esc(l.name)}</option>`).join("")}</select>`;
    let t = "text";
    if (def.type === "number" || (def.type === "date" && rule.op === "in_last_days")) t = "number";
    else if (def.type === "date") t = "date";
    return `<input data-k="value" type="${t}" value="${esc(v)}" placeholder="value" class="border border-stone-200 rounded-lg px-2 py-1.5 text-sm w-40">`;
  }

  function render() {
    if (!rules.length) {
      $rules.innerHTML = `<p class="text-sm text-stone-400">No rules yet — this segment would include <b>everyone</b>. Add a rule to narrow it.</p>`;
    } else {
      $rules.innerHTML = rules.map((r, i) => {
        const def = fieldDef(r.field);
        const ops = OPS[def.type] || OPS.text;
        return `<div class="rule flex flex-wrap items-center gap-2 bg-stone-50 rounded-lg p-2" data-i="${i}">
          <select data-k="field" class="border border-stone-200 rounded-lg px-2 py-1.5 text-sm bg-white font-medium">
            ${FIELDS.map(f => `<option value="${f.field}" ${f.field === r.field ? "selected" : ""}>${esc(f.label)}</option>`).join("")}
          </select>
          <select data-k="op" class="border border-stone-200 rounded-lg px-2 py-1.5 text-sm bg-white">
            ${ops.map(o => `<option value="${o[0]}" ${o[0] === r.op ? "selected" : ""}>${esc(o[1])}</option>`).join("")}
          </select>
          ${valueControl(def, r)}
          <button type="button" data-del="${i}" class="ml-auto text-stone-300 hover:text-rose-500 px-1" title="Remove rule">✕</button>
        </div>`;
      }).join("");
    }
    wire();
    sync();
  }

  function wire() {
    $rules.querySelectorAll(".rule").forEach(node => {
      const i = +node.dataset.i;
      node.querySelectorAll("[data-k]").forEach(ctrl => {
        ctrl.addEventListener("change", () => {
          const k = ctrl.dataset.k;
          rules[i][k] = ctrl.value;
          if (k === "field") {
            const def = fieldDef(ctrl.value);
            rules[i].op = (OPS[def.type] || OPS.text)[0][0]; // reset op to the first valid one
            rules[i].value = "";
            render();
          } else if (k === "op") {
            render();
          } else {
            sync();
          }
        });
        if (ctrl.dataset.k === "value") ctrl.addEventListener("input", () => { rules[i].value = ctrl.value; sync(); });
      });
      node.querySelector("[data-del]").onclick = () => { rules.splice(i, 1); render(); };
    });
  }

  function sync() {
    document.getElementById("rules-json").value = JSON.stringify(rules);
    countDebounced();
  }

  let timer = null;
  function countDebounced() { clearTimeout(timer); timer = setTimeout(count, 300); }
  async function count() {
    const token = document.querySelector('input[name="__RequestVerificationToken"]').value;
    const body = new URLSearchParams();
    body.set("__RequestVerificationToken", token);
    body.set("match", document.getElementById("match-mode").value);
    body.set("rulesJson", JSON.stringify(rules));
    const out = document.getElementById("live-count");
    out.textContent = "…";
    try {
      const res = await fetch("/segments/count", { method: "POST", body });
      const j = await res.json();
      out.textContent = j.count;
    } catch (e) { out.textContent = "?"; }
  }

  document.getElementById("add-rule").addEventListener("click", () => {
    const def = FIELDS[0];
    rules.push({ field: def.field, op: (OPS[def.type] || OPS.text)[0][0], value: "" });
    render();
  });
  document.getElementById("match-mode").addEventListener("change", countDebounced);

  render();
})();
