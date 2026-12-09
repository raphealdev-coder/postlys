import { useEffect, useRef, useState } from "react";
import { AlignLeft, AlignCenter, AlignRight, Link as LinkIcon, Unlink, Upload, AlertTriangle, Image as ImageIcon } from "lucide-react";
import { AssetLibraryModal } from "../AssetLibraryModal";
import type { Control } from "./schema";
import type { Spacing, Alignment } from "../../types";
import { BRAND_PALETTE } from "./palette";
import { uploadImage } from "../../lib/uploadImage";
import { useEditorStore } from "../../store";
import { brandColors } from "../../brand/brandKit";

export interface ChangeOpts {
  transient?: boolean;
}
type Setter = (value: unknown, opts?: ChangeOpts) => void;

/** Dispatch a schema control to its widget. */
export function ControlField({
  control,
  value,
  onChange,
}: {
  control: Control;
  value: unknown;
  onChange: Setter;
}) {
  switch (control.kind) {
    case "text":
    case "url":
      return (
        <Field label={control.label}>
          <input
            type={control.kind === "url" ? "url" : "text"}
            value={(value as string) ?? ""}
            placeholder={"placeholder" in control ? control.placeholder : undefined}
            onChange={(e) => onChange(e.target.value)}
            className={inputCls}
          />
        </Field>
      );

    case "number":
      return (
        <Field label={control.label}>
          <div className="flex items-center gap-2">
            <input
              type="number"
              value={value as number}
              min={control.min}
              max={control.max}
              step={control.step}
              onChange={(e) => onChange(Number(e.target.value))}
              className={inputCls}
            />
            {control.suffix && <span className="text-xs text-neutral-400">{control.suffix}</span>}
          </div>
        </Field>
      );

    case "slider":
      return (
        <Field label={control.label} inlineValue={`${value}${control.suffix ?? ""}`}>
          <input
            type="range"
            value={value as number}
            min={control.min}
            max={control.max}
            step={control.step ?? 1}
            onChange={(e) => onChange(Number(e.target.value), { transient: true })}
            className="w-full accent-accent"
          />
        </Field>
      );

    case "select":
      return (
        <Field label={control.label}>
          <select value={value as string} onChange={(e) => onChange(e.target.value)} className={inputCls}>
            {control.options.map((o) => (
              <option key={o.value} value={o.value}>
                {o.label}
              </option>
            ))}
          </select>
        </Field>
      );

    case "toggle":
      return (
        <div className="flex items-center justify-between py-1">
          <span className="text-xs font-medium text-neutral-600">{control.label}</span>
          <Toggle checked={value as boolean} onChange={(v) => onChange(v)} />
        </div>
      );

    case "align":
      return (
        <Field label={control.label}>
          <AlignField value={value as Alignment} onChange={(v) => onChange(v)} />
        </Field>
      );

    case "color":
      return (
        <Field label={control.label}>
          <ColorField value={(value as string) || "#000000"} onChange={onChange} />
        </Field>
      );

    case "padding":
      return (
        <Field label={control.label}>
          <PaddingField value={value as Spacing} onChange={(v, o) => onChange(v, o)} />
        </Field>
      );

    case "image":
      return <ImageField value={(value as string) || ""} onChange={(v) => onChange(v)} />;

    case "code":
      return (
        <div className="space-y-2">
          <span className="block text-xs font-medium text-neutral-500">{control.label}</span>
          <textarea
            value={(value as string) ?? ""}
            onChange={(e) => onChange(e.target.value, { transient: true })}
            spellCheck={false}
            rows={10}
            className="w-full rounded-lg border border-neutral-200 bg-neutral-900 px-3 py-2 font-mono text-xs leading-relaxed text-neutral-100 focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20"
          />
          <div className="flex items-start gap-2 rounded-lg bg-amber-50 px-3 py-2 text-[11px] text-amber-700">
            <AlertTriangle size={13} className="mt-px flex-none" />
            <span>Custom HTML is sanitized on save and may not render in all email clients.</span>
          </div>
        </div>
      );
  }
}

const inputCls =
  "w-full rounded-lg border border-neutral-200 bg-white px-2.5 py-1.5 text-sm text-neutral-800 focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20";

function Field({
  label,
  inlineValue,
  children,
}: {
  label: string;
  inlineValue?: string;
  children: React.ReactNode;
}) {
  return (
    <label className="block">
      <div className="mb-1 flex items-center justify-between">
        <span className="text-xs font-medium text-neutral-500">{label}</span>
        {inlineValue && <span className="text-xs text-neutral-400">{inlineValue}</span>}
      </div>
      {children}
    </label>
  );
}

function Toggle({ checked, onChange }: { checked: boolean; onChange: (v: boolean) => void }) {
  return (
    <button
      type="button"
      onClick={() => onChange(!checked)}
      className={`relative h-5 w-9 rounded-full transition ${checked ? "bg-accent" : "bg-neutral-300"}`}
    >
      <span
        className={`absolute top-0.5 h-4 w-4 rounded-full bg-white transition ${
          checked ? "left-4" : "left-0.5"
        }`}
      />
    </button>
  );
}

export function AlignField({ value, onChange }: { value: Alignment; onChange: (v: Alignment) => void }) {
  const opts: { v: Alignment; icon: typeof AlignLeft }[] = [
    { v: "left", icon: AlignLeft },
    { v: "center", icon: AlignCenter },
    { v: "right", icon: AlignRight },
  ];
  return (
    <div className="flex rounded-lg bg-neutral-100 p-0.5">
      {opts.map(({ v, icon: Icon }) => (
        <button
          key={v}
          type="button"
          onClick={() => onChange(v)}
          className={`flex flex-1 items-center justify-center rounded-md py-1.5 transition ${
            value === v ? "bg-white text-neutral-800 shadow-sm" : "text-neutral-400 hover:text-neutral-600"
          }`}
        >
          <Icon size={15} />
        </button>
      ))}
    </div>
  );
}

export function ColorField({ value, onChange }: { value: string; onChange: Setter }) {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  const brand = useEditorStore((s) => s.brandKit);
  const palette = Array.from(new Set([...brandColors(brand), ...BRAND_PALETTE]));
  useEffect(() => {
    function onDoc(e: MouseEvent) {
      if (ref.current && !ref.current.contains(e.target as unknown as HTMLElement)) setOpen(false);
    }
    document.addEventListener("mousedown", onDoc);
    return () => document.removeEventListener("mousedown", onDoc);
  }, []);
  return (
    <div className="relative" ref={ref}>
      <button
        type="button"
        onClick={() => setOpen((v) => !v)}
        className="flex w-full items-center gap-2 rounded-lg border border-neutral-200 px-2.5 py-1.5"
      >
        <span className="h-5 w-5 rounded-md border border-neutral-200" style={{ background: value }} />
        <span className="text-xs font-mono text-neutral-600">{value}</span>
      </button>
      {open && (
        <div className="absolute right-0 top-10 z-20 w-56 rounded-lg border border-neutral-200 bg-white p-3 shadow-lg">
          <div className="mb-2 grid grid-cols-6 gap-1.5">
            {palette.map((c) => (
              <button
                key={c}
                type="button"
                className="h-6 w-6 rounded-md border border-neutral-200"
                style={{ background: c }}
                onClick={() => onChange(c)}
              />
            ))}
          </div>
          <div className="flex items-center gap-2">
            <input
              type="color"
              value={value}
              onChange={(e) => onChange(e.target.value, { transient: true })}
              className="h-7 w-9 cursor-pointer rounded border border-neutral-200 bg-white"
            />
            <input
              type="text"
              value={value}
              onChange={(e) => onChange(e.target.value)}
              className="w-full rounded-md border border-neutral-200 px-2 py-1 text-xs font-mono"
            />
          </div>
        </div>
      )}
    </div>
  );
}

export function PaddingField({
  value,
  onChange,
}: {
  value: Spacing;
  onChange: (v: Spacing, o?: ChangeOpts) => void;
}) {
  const uniform = value.top === value.right && value.right === value.bottom && value.bottom === value.left;
  const [linked, setLinked] = useState(uniform);

  function setAll(n: number) {
    onChange({ top: n, right: n, bottom: n, left: n }, { transient: true });
  }
  function setSide(side: keyof Spacing, n: number) {
    onChange({ ...value, [side]: n }, { transient: true });
  }

  return (
    <div className="space-y-2">
      <div className="flex items-center justify-end">
        <button
          type="button"
          onClick={() => setLinked((v) => !v)}
          title={linked ? "Unlink sides" : "Link sides"}
          className={`grid h-6 w-6 place-items-center rounded-md ${
            linked ? "bg-accent-soft text-accent" : "text-neutral-400 hover:bg-neutral-100"
          }`}
        >
          {linked ? <LinkIcon size={13} /> : <Unlink size={13} />}
        </button>
      </div>
      {linked ? (
        <input
          type="number"
          value={value.top}
          min={0}
          onChange={(e) => setAll(Number(e.target.value))}
          className={inputCls}
        />
      ) : (
        <div className="grid grid-cols-2 gap-2">
          {(["top", "right", "bottom", "left"] as (keyof Spacing)[]).map((side) => (
            <div key={side}>
              <div className="mb-0.5 text-[10px] uppercase tracking-wide text-neutral-400">{side}</div>
              <input
                type="number"
                value={value[side]}
                min={0}
                onChange={(e) => setSide(side, Number(e.target.value))}
                className={inputCls}
              />
            </div>
          ))}
        </div>
      )}
    </div>
  );
}

function ImageField({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  const [busy, setBusy] = useState(false);
  const [showLib, setShowLib] = useState(false);
  const fileRef = useRef<HTMLInputElement>(null);

  async function onFile(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    if (!file) return;
    setBusy(true);
    try {
      const url = await uploadImage(file);
      onChange(url);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-2">
      <div className="mb-1 text-xs font-medium text-neutral-500">Source</div>
      {value ? (
        <img src={value} alt="" className="h-24 w-full rounded-lg border border-neutral-200 object-cover" />
      ) : (
        <div className="grid h-24 w-full place-items-center rounded-lg border border-dashed border-neutral-200 text-xs text-neutral-300">
          No image
        </div>
      )}
      <div className="flex gap-2">
        <button
          type="button"
          onClick={() => setShowLib(true)}
          className="flex flex-1 items-center justify-center gap-2 rounded-lg border border-neutral-200 py-2 text-xs font-semibold text-neutral-700 transition hover:bg-neutral-50"
        >
          <ImageIcon size={14} /> Library
        </button>
        <button
          type="button"
          onClick={() => fileRef.current?.click()}
          disabled={busy}
          className="flex flex-1 items-center justify-center gap-2 rounded-lg bg-neutral-800 py-2 text-xs font-semibold text-white transition hover:bg-neutral-700 disabled:opacity-50"
        >
          <Upload size={14} />
          {busy ? "Uploading…" : "Upload"}
        </button>
      </div>
      <input ref={fileRef} type="file" accept="image/*" hidden onChange={onFile} />
      <input
        type="url"
        value={value}
        placeholder="or paste an image URL"
        onChange={(e) => onChange(e.target.value)}
        className={inputCls}
      />
      {showLib && (
        <AssetLibraryModal
          onClose={() => setShowLib(false)}
          onPick={(url) => {
            onChange(url);
            setShowLib(false);
          }}
        />
      )}
    </div>
  );
}
