import { useRef, useState } from "react";
import { Upload } from "lucide-react";
import { useEditorStore } from "../store";
import { saveBrandKit } from "../api/client";
import { uploadImage } from "../lib/uploadImage";
import { Modal } from "./Modal";
import { ColorField } from "./settings/controls";

const FONTS = [
  "Helvetica, Arial, sans-serif",
  "Arial, Helvetica, sans-serif",
  "Georgia, 'Times New Roman', serif",
  "'Trebuchet MS', Verdana, sans-serif",
  "Tahoma, Geneva, sans-serif",
  "'Courier New', Courier, monospace",
];

export function BrandKitModal({ onClose }: { onClose: () => void }) {
  const brand = useEditorStore((s) => s.brandKit);
  const setBrandKit = useEditorStore((s) => s.setBrandKit);
  const [busy, setBusy] = useState(false);
  const fileRef = useRef<HTMLInputElement>(null);

  async function onLogo(e: React.ChangeEvent<HTMLInputElement>) {
    const f = e.target.files?.[0];
    if (!f) return;
    setBusy(true);
    try {
      setBrandKit({ logoUrl: await uploadImage(f) });
    } finally {
      setBusy(false);
    }
  }

  async function done() {
    try {
      await saveBrandKit(useEditorStore.getState().brandKit);
    } catch {
      /* best-effort; applies locally regardless */
    }
    onClose();
  }

  return (
    <Modal title="Brand kit" onClose={done}>
      <div className="space-y-5 p-5">
        <Section label="Logo">
          <div className="flex items-center gap-3">
            {brand.logoUrl ? (
              <img src={brand.logoUrl} alt="Logo" className="h-12 w-12 rounded border border-neutral-200 object-contain" />
            ) : (
              <div className="grid h-12 w-12 place-items-center rounded border border-dashed border-neutral-200 text-[10px] text-neutral-300">
                none
              </div>
            )}
            <button
              type="button"
              onClick={() => fileRef.current?.click()}
              disabled={busy}
              className="flex items-center gap-2 rounded-lg border border-neutral-200 px-3 py-1.5 text-xs font-medium text-neutral-600 hover:bg-neutral-50"
            >
              <Upload size={14} /> {busy ? "Uploading…" : "Upload logo"}
            </button>
            <input ref={fileRef} type="file" accept="image/*" hidden onChange={onLogo} />
          </div>
        </Section>

        <div className="grid grid-cols-2 gap-4">
          <Section label="Primary color">
            <ColorField value={brand.primary} onChange={(v) => setBrandKit({ primary: v as string })} />
          </Section>
          <Section label="Secondary color">
            <ColorField value={brand.secondary} onChange={(v) => setBrandKit({ secondary: v as string })} />
          </Section>
        </div>

        <div className="grid grid-cols-2 gap-4">
          <Section label="Heading font">
            <FontSelect value={brand.headingFont} onChange={(v) => setBrandKit({ headingFont: v })} />
          </Section>
          <Section label="Body font">
            <FontSelect value={brand.bodyFont} onChange={(v) => setBrandKit({ bodyFont: v })} />
          </Section>
        </div>

        <Section label="Default button">
          <div className="grid grid-cols-3 gap-3">
            <div>
              <Mini>Background</Mini>
              <ColorField value={brand.buttonBg} onChange={(v) => setBrandKit({ buttonBg: v as string })} />
            </div>
            <div>
              <Mini>Text</Mini>
              <ColorField value={brand.buttonTextColor} onChange={(v) => setBrandKit({ buttonTextColor: v as string })} />
            </div>
            <div>
              <Mini>Radius</Mini>
              <input
                type="number"
                min={0}
                max={48}
                value={brand.buttonRadius}
                onChange={(e) => setBrandKit({ buttonRadius: Number(e.target.value) })}
                className={inputCls}
              />
            </div>
          </div>
          <div className="mt-2">
            <span
              style={{ background: brand.buttonBg, color: brand.buttonTextColor, borderRadius: brand.buttonRadius }}
              className="inline-block px-4 py-2 text-sm font-semibold"
            >
              Button preview
            </span>
          </div>
        </Section>

        <Section label="Footer text">
          <textarea
            value={brand.footerText}
            onChange={(e) => setBrandKit({ footerText: e.target.value })}
            rows={2}
            placeholder="e.g. 123 Market St, Lagos · Unsubscribe"
            className={inputCls}
          />
        </Section>

        <div className="flex justify-end">
          <button
            type="button"
            onClick={done}
            className="rounded-lg bg-accent px-4 py-2 text-sm font-semibold text-white hover:bg-accent-hover"
          >
            Done
          </button>
        </div>
      </div>
    </Modal>
  );
}

const inputCls =
  "w-full rounded-lg border border-neutral-200 px-2.5 py-1.5 text-sm text-neutral-800 focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20";

function Section({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div>
      <div className="mb-1.5 text-xs font-semibold text-neutral-600">{label}</div>
      {children}
    </div>
  );
}
function Mini({ children }: { children: React.ReactNode }) {
  return <div className="mb-1 text-[10px] uppercase tracking-wide text-neutral-400">{children}</div>;
}
function FontSelect({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  return (
    <select value={value} onChange={(e) => onChange(e.target.value)} className={inputCls} style={{ fontFamily: value }}>
      {FONTS.map((f) => (
        <option key={f} value={f} style={{ fontFamily: f }}>
          {f.split(",")[0].replace(/'/g, "")}
        </option>
      ))}
    </select>
  );
}
