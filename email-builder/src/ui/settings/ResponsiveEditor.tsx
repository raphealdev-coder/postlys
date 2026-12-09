import { useState } from "react";
import { Smartphone, Monitor, RotateCcw } from "lucide-react";
import { useEditorStore } from "../../store";
import type { Block, Spacing, Alignment } from "../../types";
import { PaddingField, AlignField } from "./controls";

/** "Responsive" settings for every block: hide-on-mobile/desktop + a
 *  Desktop/Mobile switch that edits mobile overrides for padding / size / align. */
export function ResponsiveEditor({ block }: { block: Block }) {
  const setResponsive = useEditorStore((s) => s.setBlockResponsive);
  const setMobile = useEditorStore((s) => s.setBlockMobile);
  const [mode, setMode] = useState<"desktop" | "mobile">("desktop");

  const props = block.props as unknown as Record<string, unknown>;
  const hasPadding = "padding" in props;
  const hasFontSize = "fontSize" in props;
  const hasAlign = "align" in props;
  const m = block.mobile ?? {};

  return (
    <section>
      <h3 className="mb-2.5 flex items-center gap-1.5 text-[11px] font-semibold uppercase tracking-wide text-neutral-400">
        <Smartphone size={12} /> Responsive
      </h3>

      <div className="space-y-2">
        <Toggle label="Hide on mobile" checked={!!block.hideMobile} onChange={(v) => setResponsive(block.id, { hideMobile: v })} />
        <Toggle label="Hide on desktop" checked={!!block.hideDesktop} onChange={(v) => setResponsive(block.id, { hideDesktop: v })} />
      </div>

      {(hasPadding || hasFontSize || hasAlign) && (
        <div className="mt-3 rounded-lg bg-neutral-50 p-3">
          <div className="mb-2 flex items-center rounded-lg bg-white p-0.5 shadow-inner">
            <Seg active={mode === "desktop"} onClick={() => setMode("desktop")}>
              <Monitor size={13} /> Desktop
            </Seg>
            <Seg active={mode === "mobile"} onClick={() => setMode("mobile")}>
              <Smartphone size={13} /> Mobile
            </Seg>
          </div>

          {mode === "desktop" ? (
            <p className="px-1 text-[11px] text-neutral-500">
              Edit desktop values above. Switch to <strong>Mobile</strong> to override padding, size and
              alignment on small screens.
            </p>
          ) : (
            <div className="space-y-3">
              {hasPadding && (
                <Override label="Padding" set={m.padding !== undefined} onReset={() => setMobile(block.id, { padding: undefined })}>
                  <PaddingField
                    value={(m.padding ?? props.padding) as Spacing}
                    onChange={(v, o) => setMobile(block.id, { padding: v }, o)}
                  />
                </Override>
              )}
              {hasFontSize && (
                <Override label="Font size" set={m.fontSize !== undefined} onReset={() => setMobile(block.id, { fontSize: undefined })}>
                  <input
                    type="number"
                    min={8}
                    max={60}
                    value={(m.fontSize ?? (props.fontSize as number)) as number}
                    onChange={(e) => setMobile(block.id, { fontSize: Number(e.target.value) })}
                    className="w-full rounded-lg border border-neutral-200 px-2.5 py-1.5 text-sm focus:border-accent focus:outline-none"
                  />
                </Override>
              )}
              {hasAlign && (
                <Override label="Alignment" set={m.align !== undefined} onReset={() => setMobile(block.id, { align: undefined })}>
                  <AlignField
                    value={(m.align ?? props.align) as Alignment}
                    onChange={(v) => setMobile(block.id, { align: v })}
                  />
                </Override>
              )}
            </div>
          )}
        </div>
      )}
    </section>
  );
}

function Override({
  label,
  set,
  onReset,
  children,
}: {
  label: string;
  set: boolean;
  onReset: () => void;
  children: React.ReactNode;
}) {
  return (
    <div>
      <div className="mb-1 flex items-center justify-between">
        <span className="text-xs font-medium text-neutral-500">
          {label}
          {set && <span className="ml-1 rounded bg-accent-soft px-1 text-[9px] font-semibold text-accent">mobile</span>}
        </span>
        {set && (
          <button type="button" onClick={onReset} title="Reset to desktop" className="text-neutral-400 hover:text-neutral-600">
            <RotateCcw size={12} />
          </button>
        )}
      </div>
      {children}
    </div>
  );
}

function Toggle({ label, checked, onChange }: { label: string; checked: boolean; onChange: (v: boolean) => void }) {
  return (
    <div className="flex items-center justify-between">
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

function Seg({ children, active, onClick }: { children: React.ReactNode; active: boolean; onClick: () => void }) {
  return (
    <button
      type="button"
      onClick={onClick}
      className={`flex flex-1 items-center justify-center gap-1 rounded-md py-1 text-xs font-medium transition ${
        active ? "bg-neutral-100 text-neutral-800" : "text-neutral-500"
      }`}
    >
      {children}
    </button>
  );
}
