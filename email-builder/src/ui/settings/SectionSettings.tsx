import { useEditorStore } from "../../store";
import type { Section, Spacing } from "../../types";
import { ColorField, PaddingField, type ChangeOpts } from "./controls";

/** Settings for a selected section: backgrounds, padding, mobile stacking, and
 *  per-section dark-mode colors. */
export function SectionSettings({ section }: { section: Section }) {
  const update = useEditorStore((s) => s.updateSection);
  const set = (patch: Partial<Omit<Section, "id" | "columns">>, opts?: ChangeOpts) =>
    update(section.id, patch, opts);

  return (
    <div className="space-y-5">
      <Group title="Background">
        <Field label="Outer background">
          <ColorField value={section.backgroundColor || "#ffffff"} onChange={(v) => set({ backgroundColor: v as string })} />
        </Field>
        <Field label="Content background">
          <ColorField value={section.contentBackgroundColor || "#ffffff"} onChange={(v) => set({ contentBackgroundColor: v as string })} />
        </Field>
      </Group>

      <Group title="Spacing">
        <Field label="Padding">
          <PaddingField value={section.padding} onChange={(v: Spacing, o) => set({ padding: v }, o)} />
        </Field>
      </Group>

      <Group title="Mobile">
        <Switch label="Stack columns on mobile" checked={section.stackOnMobile} onChange={(v) => set({ stackOnMobile: v })} />
        <Switch
          label="Reverse stack order"
          checked={!!section.reverseStackMobile}
          onChange={(v) => set({ reverseStackMobile: v })}
        />
      </Group>

      <Group title="Dark mode">
        <Field label="Dark background">
          <ColorField value={section.darkBackground || "#111827"} onChange={(v) => set({ darkBackground: v as string })} />
        </Field>
        <Field label="Dark text">
          <ColorField value={section.darkText || "#e5e7eb"} onChange={(v) => set({ darkText: v as string })} />
        </Field>
        <p className="text-[11px] text-neutral-400">
          Applied in clients that support dark mode (via prefers-color-scheme and Outlook.com).
        </p>
      </Group>
    </div>
  );
}

function Group({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section>
      <h3 className="mb-2.5 text-[11px] font-semibold uppercase tracking-wide text-neutral-400">{title}</h3>
      <div className="space-y-3">{children}</div>
    </section>
  );
}
function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <label className="block">
      <span className="mb-1 block text-xs font-medium text-neutral-500">{label}</span>
      {children}
    </label>
  );
}
function Switch({ label, checked, onChange }: { label: string; checked: boolean; onChange: (v: boolean) => void }) {
  return (
    <div className="flex items-center justify-between py-0.5">
      <span className="text-xs font-medium text-neutral-600">{label}</span>
      <button
        type="button"
        onClick={() => onChange(!checked)}
        className={`relative h-5 w-9 rounded-full transition ${checked ? "bg-accent" : "bg-neutral-300"}`}
      >
        <span className={`absolute top-0.5 h-4 w-4 rounded-full bg-white transition ${checked ? "left-4" : "left-0.5"}`} />
      </button>
    </div>
  );
}
