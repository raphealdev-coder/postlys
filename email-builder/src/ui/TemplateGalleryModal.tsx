import { useEffect, useMemo, useState } from "react";
import { Save, AlertTriangle } from "lucide-react";
import { useEditorStore } from "../store";
import { renderEmail } from "../render/renderEmail";
import { starterTemplates, type StarterTemplate, type TemplateCategory } from "../reuse/templates";
import { listTemplates, createTemplate, type TemplateDto } from "../api/client";
import type { EmailDocument } from "../types";
import { Modal } from "./Modal";

const CATEGORIES: ("All" | TemplateCategory)[] = ["All", "Welcome", "Newsletter", "Promotional", "Transactional"];

interface GalleryItem {
  key: string;
  name: string;
  category: string;
  build: () => EmailDocument;
  tenant?: boolean;
  tenantId?: number;
}

export function TemplateGalleryModal({ onClose }: { onClose: () => void }) {
  const replaceDocument = useEditorStore((s) => s.replaceDocument);
  const currentDoc = useEditorStore((s) => s.doc);
  const [cat, setCat] = useState<(typeof CATEGORIES)[number]>("All");
  const [pending, setPending] = useState<GalleryItem | null>(null);
  const [tenant, setTenant] = useState<TemplateDto[]>([]);
  const [saving, setSaving] = useState(false);
  const [saveName, setSaveName] = useState("");

  useEffect(() => {
    listTemplates()
      .then(setTenant)
      .catch(() => setTenant([])); // no backend in dev
  }, []);

  const items: GalleryItem[] = useMemo(() => {
    const starters: GalleryItem[] = starterTemplates.map((t: StarterTemplate) => ({
      key: `s-${t.id}`,
      name: t.name,
      category: t.category,
      build: t.build,
    }));
    const saved: GalleryItem[] = tenant.map((t) => ({
      key: `t-${t.id}`,
      name: t.name,
      category: t.category,
      tenant: true,
      tenantId: t.id,
      build: () => JSON.parse(t.designJson) as EmailDocument,
    }));
    const all = [...saved, ...starters];
    return cat === "All" ? all : all.filter((i) => i.category === cat);
  }, [tenant, cat]);

  function choose(item: GalleryItem) {
    replaceDocument(item.build());
    onClose();
  }

  async function saveAsTemplate() {
    const name = saveName.trim();
    if (!name) return;
    setSaving(true);
    try {
      const dto = await createTemplate({
        name,
        category: "Newsletter",
        designJson: JSON.stringify(currentDoc),
        html: renderEmail(currentDoc),
      });
      setTenant((t) => [dto, ...t]);
    } catch {
      /* best-effort in dev */
    } finally {
      setSaving(false);
      setSaveName("");
    }
  }

  return (
    <Modal title="Templates" wide onClose={onClose}>
      {/* filters + save-as-template */}
      <div className="flex flex-none flex-wrap items-center justify-between gap-2 border-b border-neutral-200 px-5 py-3">
        <div className="flex flex-wrap gap-1">
          {CATEGORIES.map((c) => (
            <button
              key={c}
              type="button"
              onClick={() => setCat(c)}
              className={`rounded-full px-3 py-1 text-xs font-medium transition ${
                cat === c ? "bg-neutral-900 text-white" : "bg-neutral-100 text-neutral-600 hover:bg-neutral-200"
              }`}
            >
              {c}
            </button>
          ))}
        </div>
        <div className="flex items-center gap-2">
          <input
            value={saveName}
            onChange={(e) => setSaveName(e.target.value)}
            placeholder="Save current as…"
            className="w-40 rounded-lg border border-neutral-200 px-2.5 py-1.5 text-xs focus:border-accent focus:outline-none"
          />
          <button
            type="button"
            onClick={saveAsTemplate}
            disabled={!saveName.trim() || saving}
            className="flex items-center gap-1.5 rounded-lg bg-neutral-900 px-3 py-1.5 text-xs font-semibold text-white disabled:opacity-40"
          >
            <Save size={13} /> Save as template
          </button>
        </div>
      </div>

      <div className="grid flex-1 grid-cols-2 gap-4 overflow-auto bg-neutral-50 p-5 sm:grid-cols-3">
        {items.map((item) => (
          <ThumbCard key={item.key} item={item} onPick={() => setPending(item)} />
        ))}
        {items.length === 0 && (
          <p className="col-span-full py-10 text-center text-sm text-neutral-400">No templates in this category.</p>
        )}
      </div>

      {pending && (
        <ConfirmReplace
          name={pending.name}
          onCancel={() => setPending(null)}
          onConfirm={() => choose(pending)}
        />
      )}
    </Modal>
  );
}

function ThumbCard({ item, onPick }: { item: GalleryItem; onPick: () => void }) {
  const html = useMemo(() => renderEmail(item.build()), [item]);
  return (
    <button
      type="button"
      onClick={onPick}
      className="group overflow-hidden rounded-xl border border-neutral-200 bg-white text-left shadow-sm transition hover:border-accent/40 hover:shadow-md"
    >
      <div className="relative h-44 overflow-hidden bg-neutral-100">
        <iframe
          title={item.name}
          srcDoc={html}
          tabIndex={-1}
          scrolling="no"
          style={{
            width: 600,
            height: 880,
            border: 0,
            transformOrigin: "top left",
            transform: "scale(0.42)",
            pointerEvents: "none",
          }}
        />
        <div className="absolute inset-0 group-hover:bg-accent/5" />
      </div>
      <div className="flex items-center justify-between px-3 py-2">
        <span className="text-sm font-medium text-neutral-800">{item.name}</span>
        <span className="rounded-full bg-neutral-100 px-2 py-0.5 text-[10px] text-neutral-500">
          {item.tenant ? "Saved" : item.category}
        </span>
      </div>
    </button>
  );
}

function ConfirmReplace({
  name,
  onConfirm,
  onCancel,
}: {
  name: string;
  onConfirm: () => void;
  onCancel: () => void;
}) {
  return (
    <div className="absolute inset-0 z-10 flex items-center justify-center bg-black/30 p-6" onMouseDown={onCancel}>
      <div className="w-full max-w-sm rounded-2xl bg-white p-5 shadow-2xl" onMouseDown={(e) => e.stopPropagation()}>
        <div className="mb-2 flex items-center gap-2 text-amber-600">
          <AlertTriangle size={18} />
          <h3 className="text-sm font-semibold text-neutral-800">Replace your email?</h3>
        </div>
        <p className="text-xs text-neutral-500">
          Loading <strong>{name}</strong> will replace everything on the canvas. This can be undone with Ctrl+Z.
        </p>
        <div className="mt-4 flex justify-end gap-2">
          <button type="button" onClick={onCancel} className="rounded-lg px-3 py-2 text-sm font-medium text-neutral-600 hover:bg-neutral-100">
            Cancel
          </button>
          <button type="button" onClick={onConfirm} className="rounded-lg bg-accent px-4 py-2 text-sm font-semibold text-white hover:bg-accent-hover">
            Use this template
          </button>
        </div>
      </div>
    </div>
  );
}
