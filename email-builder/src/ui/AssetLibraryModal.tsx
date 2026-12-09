import { useEffect, useRef, useState } from "react";
import { UploadCloud, Search, FolderPlus, Folder, Pencil, Trash2, Crop, Check, Loader2 } from "lucide-react";
import { useEditorStore } from "../store";
import { genId } from "../types";
import { processImage } from "../lib/imageProcessing";
import { uploadAsset, listAssets } from "../api/client";
import { Modal } from "./Modal";
import { CropRotateModal } from "./CropRotateModal";

const ALL = "__all__";
const UNFILED = "__unfiled__";

export function AssetLibraryModal({ onClose, onPick }: { onClose: () => void; onPick?: (url: string) => void }) {
  const assets = useEditorStore((s) => s.assets);
  const folders = useEditorStore((s) => s.assetFolders);
  const addAsset = useEditorStore((s) => s.addAsset);
  const renameAsset = useEditorStore((s) => s.renameAsset);
  const deleteAsset = useEditorStore((s) => s.deleteAsset);
  const addFolder = useEditorStore((s) => s.addFolder);
  const setAssets = useEditorStore((s) => s.setAssets);

  const [folder, setFolder] = useState<string>(ALL);
  const [query, setQuery] = useState("");
  const [dragOver, setDragOver] = useState(false);
  const [uploading, setUploading] = useState(0);
  const [editing, setEditing] = useState<{ id: string; file: Blob; name: string } | null>(null);
  const fileRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    listAssets()
      .then((items) => setAssets(items.map((a) => ({ ...a, id: String(a.id) }))))
      .catch(() => {});
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const visible = assets.filter((a) => {
    const inFolder = folder === ALL ? true : folder === UNFILED ? !a.folder : a.folder === folder;
    const match = !query || a.name.toLowerCase().includes(query.toLowerCase());
    return inFolder && match;
  });

  async function handleFiles(files: FileList | File[]) {
    const list = Array.from(files).filter((f) => f.type.startsWith("image/"));
    setUploading((n) => n + list.length);
    for (const f of list) {
      try {
        const processed = await processImage(f, { maxWidth: 1200, format: "webp" });
        const url = URL.createObjectURL(processed.blob);
        const name = f.name.replace(/\.[^.]+$/, "") + ".webp";
        const id = genId();
        addAsset({ id, name, url, folder: folder === ALL || folder === UNFILED ? "" : folder, width: processed.width, height: processed.height });
        // best-effort persist (replaces the object URL with the CDN url on success)
        uploadAsset(processed.blob, name, folder === ALL || folder === UNFILED ? "" : folder)
          .then((dto) => useEditorStore.setState((s) => ({ assets: s.assets.map((a) => (a.id === id ? { ...a, url: dto.url } : a)) })))
          .catch(() => {});
      } finally {
        setUploading((n) => n - 1);
      }
    }
  }

  async function startEdit(id: string, url: string, name: string) {
    const blob = await fetch(url).then((r) => r.blob());
    setEditing({ id, file: blob, name });
  }
  function applyEdit(blob: Blob) {
    if (!editing) return;
    const url = URL.createObjectURL(blob);
    useEditorStore.setState((s) => ({ assets: s.assets.map((a) => (a.id === editing.id ? { ...a, url } : a)) }));
    uploadAsset(blob, editing.name, "").catch(() => {});
    setEditing(null);
  }

  return (
    <Modal title="Media library" wide onClose={onClose}>
      <div className="flex min-h-0 flex-1">
        {/* folders */}
        <div className="w-44 flex-none space-y-0.5 border-r border-neutral-200 p-3">
          <FolderBtn active={folder === ALL} onClick={() => setFolder(ALL)}>All images</FolderBtn>
          <FolderBtn active={folder === UNFILED} onClick={() => setFolder(UNFILED)}>Unfiled</FolderBtn>
          <div className="my-2 h-px bg-neutral-100" />
          {folders.map((f) => (
            <FolderBtn key={f} active={folder === f} onClick={() => setFolder(f)}>
              <Folder size={13} /> {f}
            </FolderBtn>
          ))}
          <button
            type="button"
            onClick={() => {
              const n = window.prompt("New folder name");
              if (n) {
                addFolder(n);
                setFolder(n);
              }
            }}
            className="mt-2 flex w-full items-center gap-1.5 rounded-lg px-2 py-1.5 text-xs font-medium text-neutral-500 hover:bg-neutral-100"
          >
            <FolderPlus size={14} /> New folder
          </button>
        </div>

        {/* main */}
        <div className="flex min-w-0 flex-1 flex-col">
          <div className="flex flex-none items-center gap-2 border-b border-neutral-200 px-4 py-2.5">
            <div className="relative flex-1">
              <Search size={14} className="absolute left-2.5 top-1/2 -translate-y-1/2 text-neutral-400" />
              <input
                value={query}
                onChange={(e) => setQuery(e.target.value)}
                placeholder="Search images"
                className="w-full rounded-lg border border-neutral-200 py-1.5 pl-8 pr-3 text-sm focus:border-accent focus:outline-none"
              />
            </div>
            <button
              type="button"
              onClick={() => fileRef.current?.click()}
              className="flex items-center gap-1.5 rounded-lg bg-accent px-3 py-2 text-sm font-semibold text-white hover:bg-accent-hover"
            >
              <UploadCloud size={15} /> Upload
            </button>
            <input ref={fileRef} type="file" accept="image/*" multiple hidden onChange={(e) => e.target.files && handleFiles(e.target.files)} />
          </div>

          <div
            className={`scroll-thin flex-1 overflow-auto p-4 ${dragOver ? "bg-accent-soft" : ""}`}
            onDragOver={(e) => {
              e.preventDefault();
              setDragOver(true);
            }}
            onDragLeave={() => setDragOver(false)}
            onDrop={(e) => {
              e.preventDefault();
              setDragOver(false);
              if (e.dataTransfer.files.length) handleFiles(e.dataTransfer.files);
            }}
          >
            {visible.length === 0 && uploading === 0 ? (
              <div className="grid h-full place-items-center">
                <div className="text-center">
                  <UploadCloud size={28} className="mx-auto text-neutral-300" />
                  <p className="mt-2 text-sm font-medium text-neutral-500">Drop images here or Upload</p>
                  <p className="text-xs text-neutral-400">Resized to 1200px and converted to WebP automatically.</p>
                </div>
              </div>
            ) : (
              <div className="grid grid-cols-3 gap-3 sm:grid-cols-4">
                {uploading > 0 && (
                  <div className="grid aspect-square place-items-center rounded-xl border border-dashed border-neutral-200 text-neutral-400">
                    <Loader2 className="animate-spin" />
                  </div>
                )}
                {visible.map((a) => (
                  <div key={a.id} className="group relative overflow-hidden rounded-xl border border-neutral-200 bg-white">
                    <div className="aspect-square bg-neutral-50">
                      <img src={a.url} alt={a.name} className="h-full w-full object-contain" />
                    </div>
                    <div className="truncate px-2 py-1.5 text-[11px] text-neutral-600">{a.name}</div>
                    <div className="absolute inset-x-0 top-0 flex justify-end gap-1 bg-gradient-to-b from-black/40 to-transparent p-1 opacity-0 transition group-hover:opacity-100">
                      <Mini title="Edit" onClick={() => startEdit(a.id, a.url, a.name)}><Crop size={13} /></Mini>
                      <Mini title="Rename" onClick={() => { const n = window.prompt("Rename", a.name); if (n) renameAsset(a.id, n); }}><Pencil size={13} /></Mini>
                      <Mini title="Delete" onClick={() => deleteAsset(a.id)}><Trash2 size={13} /></Mini>
                    </div>
                    {onPick && (
                      <button
                        type="button"
                        onClick={() => onPick(a.url)}
                        className="absolute inset-x-0 bottom-0 flex items-center justify-center gap-1 bg-accent/90 py-1.5 text-[11px] font-semibold text-white opacity-0 transition group-hover:opacity-100"
                      >
                        <Check size={12} /> Use
                      </button>
                    )}
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      </div>

      {editing && (
        <CropRotateModal file={editing.file} name={editing.name} onCancel={() => setEditing(null)} onApply={applyEdit} />
      )}
    </Modal>
  );
}

function FolderBtn({ children, active, onClick }: { children: React.ReactNode; active: boolean; onClick: () => void }) {
  return (
    <button
      type="button"
      onClick={onClick}
      className={`flex w-full items-center gap-1.5 rounded-lg px-2 py-1.5 text-left text-xs font-medium transition ${
        active ? "bg-neutral-100 text-neutral-900" : "text-neutral-500 hover:bg-neutral-50"
      }`}
    >
      {children}
    </button>
  );
}
function Mini({ children, title, onClick }: { children: React.ReactNode; title: string; onClick: () => void }) {
  return (
    <button type="button" title={title} onClick={onClick} className="grid h-6 w-6 place-items-center rounded bg-white/90 text-neutral-700 hover:bg-white">
      {children}
    </button>
  );
}
