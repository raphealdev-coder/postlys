import { useEffect, useState } from "react";
import { createPortal } from "react-dom";
import { X, History, RotateCcw, Loader2, Clock } from "lucide-react";
import { useEditorStore } from "../store";
import { listVersions, getVersion, restoreVersion, type VersionDto } from "../api/client";
import { timeAgo } from "../lib/time";
import type { EmailDocument } from "../types";

export function HistoryDrawer({ onClose }: { onClose: () => void }) {
  const emailId = useEditorStore((s) => s.emailId);
  const replaceDocument = useEditorStore((s) => s.replaceDocument);
  const markSavedAt = useEditorStore((s) => s.markSavedAt);
  const viewOnly = useEditorStore((s) => s.viewOnly);

  const [versions, setVersions] = useState<VersionDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [selected, setSelected] = useState<VersionDto | null>(null);
  const [previewHtml, setPreviewHtml] = useState<string>("");
  const [restoring, setRestoring] = useState(false);

  useEffect(() => {
    if (emailId == null) {
      setLoading(false);
      return;
    }
    listVersions(emailId)
      .then((v) => setVersions(v))
      .catch(() => setVersions([]))
      .finally(() => setLoading(false));
  }, [emailId]);

  async function openVersion(v: VersionDto) {
    setSelected(v);
    setPreviewHtml("");
    if (emailId == null) return;
    try {
      const data = await getVersion(emailId, v.id);
      setPreviewHtml(data.html);
    } catch {
      setPreviewHtml("<p style='font-family:sans-serif;padding:16px;color:#888'>Preview unavailable.</p>");
    }
  }

  async function restore() {
    if (emailId == null || !selected) return;
    setRestoring(true);
    try {
      const res = await restoreVersion(emailId, selected.id);
      replaceDocument(JSON.parse(res.designJson) as EmailDocument);
      markSavedAt(res.version);
      onClose();
    } catch {
      setRestoring(false);
    }
  }

  return createPortal(
    <div className="fixed inset-0 z-[60] flex justify-end bg-black/30" onMouseDown={onClose}>
      <div className="flex h-full w-[760px] max-w-full" onMouseDown={(e) => e.stopPropagation()}>
        {/* list */}
        <div className="flex w-72 flex-none flex-col border-r border-neutral-200 bg-white">
          <div className="flex h-12 flex-none items-center justify-between border-b border-neutral-200 px-4">
            <span className="flex items-center gap-2 text-sm font-semibold text-neutral-800">
              <History size={16} /> Version history
            </span>
            <button type="button" onClick={onClose} className="grid h-8 w-8 place-items-center rounded-lg text-neutral-500 hover:bg-neutral-100 lg:hidden">
              <X size={18} />
            </button>
          </div>
          <div className="scroll-thin flex-1 overflow-y-auto p-2">
            {loading ? (
              <div className="grid place-items-center py-10 text-neutral-400"><Loader2 className="animate-spin" /></div>
            ) : versions.length === 0 ? (
              <p className="px-3 py-10 text-center text-xs text-neutral-400">No saved versions yet.</p>
            ) : (
              versions.map((v) => (
                <button
                  key={v.id}
                  type="button"
                  onClick={() => openVersion(v)}
                  className={`mb-1 flex w-full flex-col gap-0.5 rounded-lg px-3 py-2 text-left transition ${
                    selected?.id === v.id ? "bg-accent-soft" : "hover:bg-neutral-50"
                  }`}
                >
                  <span className="flex items-center gap-1.5 text-xs font-medium text-neutral-800">
                    <Clock size={11} className="text-neutral-400" />
                    {timeAgo(v.createdAt)}
                    <KindBadge kind={v.kind} />
                  </span>
                  <span className="text-[11px] text-neutral-400">
                    {new Date(v.createdAt).toLocaleString()} · {v.authorName}
                  </span>
                </button>
              ))
            )}
          </div>
        </div>

        {/* preview */}
        <div className="flex min-w-0 flex-1 flex-col bg-white">
          <div className="flex h-12 flex-none items-center justify-between border-b border-neutral-200 px-4">
            <span className="text-sm font-semibold text-neutral-800">
              {selected ? `Preview — ${timeAgo(selected.createdAt)}` : "Select a version"}
            </span>
            <div className="flex items-center gap-2">
              {selected && !viewOnly && (
                <button
                  type="button"
                  onClick={restore}
                  disabled={restoring}
                  className="flex items-center gap-1.5 rounded-lg bg-accent px-3 py-1.5 text-xs font-semibold text-white hover:bg-accent-hover disabled:opacity-50"
                >
                  {restoring ? <Loader2 size={13} className="animate-spin" /> : <RotateCcw size={13} />}
                  Restore this version
                </button>
              )}
              <button type="button" onClick={onClose} className="grid h-8 w-8 place-items-center rounded-lg text-neutral-500 hover:bg-neutral-100">
                <X size={18} />
              </button>
            </div>
          </div>
          <div className="flex-1 overflow-auto bg-neutral-100 p-6">
            {selected ? (
              <iframe
                title="Version preview"
                srcDoc={previewHtml}
                className="mx-auto block rounded-lg border border-neutral-200 bg-white"
                style={{ width: 600, maxWidth: "100%", height: 680 }}
              />
            ) : (
              <div className="grid h-full place-items-center text-sm text-neutral-400">
                Pick a version on the left to preview it.
              </div>
            )}
          </div>
        </div>
      </div>
    </div>,
    document.body
  );
}

function KindBadge({ kind }: { kind: VersionDto["kind"] }) {
  const label = kind === "manual" ? "Saved" : kind === "restore" ? "Restored" : "Auto";
  const cls = kind === "manual" ? "bg-green-100 text-green-700" : kind === "restore" ? "bg-violet-100 text-violet-700" : "bg-neutral-100 text-neutral-500";
  return <span className={`rounded px-1.5 py-0.5 text-[9px] font-semibold ${cls}`}>{label}</span>;
}
