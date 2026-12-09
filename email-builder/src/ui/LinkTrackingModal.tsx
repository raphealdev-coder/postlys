import { useEditorStore } from "../store";
import type { UtmSettings } from "../types";
import { Modal } from "./Modal";

const DEFAULT: UtmSettings = { enabled: false, source: "", medium: "email", campaign: "" };

export function LinkTrackingModal({ onClose }: { onClose: () => void }) {
  const utm = useEditorStore((s) => s.doc.settings.utm) ?? DEFAULT;
  const updateSettings = useEditorStore((s) => s.updateSettings);
  const set = (patch: Partial<UtmSettings>) => updateSettings({ utm: { ...DEFAULT, ...utm, ...patch } });

  return (
    <Modal title="Link tracking" onClose={onClose}>
      <div className="space-y-4 p-5">
        <div className="flex items-center justify-between">
          <div>
            <div className="text-sm font-medium text-neutral-800">Append UTM parameters</div>
            <div className="text-xs text-neutral-500">Automatically tag every link for your analytics.</div>
          </div>
          <button
            type="button"
            onClick={() => set({ enabled: !utm.enabled })}
            className={`relative h-6 w-11 rounded-full transition ${utm.enabled ? "bg-accent" : "bg-neutral-300"}`}
          >
            <span className={`absolute top-0.5 h-5 w-5 rounded-full bg-white transition ${utm.enabled ? "left-5" : "left-0.5"}`} />
          </button>
        </div>

        {utm.enabled && (
          <div className="space-y-3 rounded-lg bg-neutral-50 p-3">
            <Field label="utm_source" value={utm.source} placeholder="postlys" onChange={(v) => set({ source: v })} />
            <Field label="utm_medium" value={utm.medium} placeholder="email" onChange={(v) => set({ medium: v })} />
            <Field label="utm_campaign" value={utm.campaign} placeholder="spring_sale" onChange={(v) => set({ campaign: v })} />
          </div>
        )}

        <ul className="space-y-1 text-[11px] text-neutral-400">
          <li>• Override per button in its settings ("off" to skip, or a custom query).</li>
          <li>• The unsubscribe link is never tracked or tagged.</li>
          <li>• At send time links are rewritten to a click-tracking redirect (/r/…).</li>
        </ul>

        <div className="flex justify-end">
          <button type="button" onClick={onClose} className="rounded-lg bg-accent px-4 py-2 text-sm font-semibold text-white hover:bg-accent-hover">
            Done
          </button>
        </div>
      </div>
    </Modal>
  );
}

function Field({ label, value, placeholder, onChange }: { label: string; value: string; placeholder: string; onChange: (v: string) => void }) {
  return (
    <label className="block">
      <span className="mb-1 block font-mono text-[11px] text-neutral-500">{label}</span>
      <input
        value={value}
        placeholder={placeholder}
        onChange={(e) => onChange(e.target.value)}
        className="w-full rounded-lg border border-neutral-200 px-2.5 py-1.5 text-sm focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20"
      />
    </label>
  );
}
