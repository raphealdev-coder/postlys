import { Eye } from "lucide-react";
import { useEditorStore } from "../../store";
import type { Block, VisibilityOp, VisibilityRule } from "../../types";

const OPS: { value: VisibilityOp; label: string }[] = [
  { value: "eq", label: "equals" },
  { value: "neq", label: "does not equal" },
  { value: "contains", label: "contains" },
  { value: "isset", label: "is set" },
];

const FIELD_SUGGESTIONS = ["segment", "city", "company", "plan", "first_name"];

/** "Visibility rules" section shown for every block. Shows the block only when
 *  the contact condition matches; stored as block.visibility and serialized to a
 *  Liquid {% if %} marker by the renderer. */
export function VisibilityEditor({ block }: { block: Block }) {
  const setVisibility = useEditorStore((s) => s.setBlockVisibility);
  const rule = block.visibility ?? null;
  const enabled = rule != null;

  function toggle() {
    if (enabled) setVisibility(block.id, null);
    else setVisibility(block.id, { field: "segment", op: "eq", value: "" });
  }
  function patch(p: Partial<VisibilityRule>) {
    setVisibility(block.id, { field: "segment", op: "eq", value: "", ...rule, ...p });
  }

  return (
    <section>
      <div className="mb-2.5 flex items-center justify-between">
        <h3 className="flex items-center gap-1.5 text-[11px] font-semibold uppercase tracking-wide text-neutral-400">
          <Eye size={12} /> Visibility rules
        </h3>
        <label className="flex cursor-pointer items-center gap-1.5 text-xs text-neutral-500">
          <input type="checkbox" checked={enabled} onChange={toggle} className="accent-accent" />
          Conditional
        </label>
      </div>

      {enabled && rule && (
        <div className="space-y-2 rounded-lg bg-neutral-50 p-3">
          <p className="text-[11px] text-neutral-500">Show this block only when&hellip;</p>
          <input
            list="vis-fields"
            value={rule.field}
            onChange={(e) => patch({ field: e.target.value })}
            placeholder="contact property or segment"
            className={inputCls}
          />
          <datalist id="vis-fields">
            {FIELD_SUGGESTIONS.map((f) => (
              <option key={f} value={f} />
            ))}
          </datalist>
          <select
            value={rule.op}
            onChange={(e) => patch({ op: e.target.value as VisibilityOp })}
            className={inputCls}
          >
            {OPS.map((o) => (
              <option key={o.value} value={o.value}>
                {o.label}
              </option>
            ))}
          </select>
          {rule.op !== "isset" && (
            <input
              value={rule.value}
              onChange={(e) => patch({ value: e.target.value })}
              placeholder="value, e.g. vip"
              className={inputCls}
            />
          )}
        </div>
      )}
    </section>
  );
}

const inputCls =
  "w-full rounded-lg border border-neutral-200 bg-white px-2.5 py-1.5 text-sm text-neutral-800 focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20";
