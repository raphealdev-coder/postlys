import { useEffect, useState } from "react";
import {
  Undo2,
  Redo2,
  Monitor,
  Smartphone,
  Sparkles,
  Eye,
  Send,
  Loader2,
  Check,
  AlertCircle,
  Palette,
  LayoutTemplate,
  ImagePlus,
  Link2,
  History as HistoryIcon,
  ArrowLeft,
  Settings2,
} from "lucide-react";
import { useEditorStore } from "../store";
import { HistoryDrawer } from "./HistoryDrawer";
import { timeAgo } from "../lib/time";

interface HostCfg {
  settingsUrl?: string;
  backUrl?: string;
}
const host: HostCfg =
  (typeof window !== "undefined" && (window as unknown as { __POSTLYS_EDITOR__?: HostCfg }).__POSTLYS_EDITOR__) || {};
import { PreviewModal } from "./PreviewModal";
import { TestSendModal } from "./TestSendModal";
import { BrandKitModal } from "./BrandKitModal";
import { TemplateGalleryModal } from "./TemplateGalleryModal";
import { AssetLibraryModal } from "./AssetLibraryModal";
import { LinkTrackingModal } from "./LinkTrackingModal";
import { saveNow, reloadFromServer } from "../editor/save";

export function TopBar() {
  const device = useEditorStore((s) => s.device);
  const setDevice = useEditorStore((s) => s.setDevice);
  const undo = useEditorStore((s) => s.undo);
  const redo = useEditorStore((s) => s.redo);
  const canUndo = useEditorStore((s) => s.past.length > 0);
  const canRedo = useEditorStore((s) => s.future.length > 0);
  const name = useEditorStore((s) => s.name);
  const setName = useEditorStore((s) => s.setName);
  const viewOnly = useEditorStore((s) => s.viewOnly);
  const [modal, setModal] = useState<
    "preview" | "test" | "brand" | "templates" | "assets" | "links" | "history" | null
  >(null);

  return (
    <header className="flex h-14 flex-none items-center gap-4 border-b border-neutral-200 bg-white px-4">
      {host.backUrl && (
        <button
          type="button"
          aria-label="Back to campaigns"
          title="Back to campaigns"
          onClick={() => {
            void saveNow();
            window.location.assign(host.backUrl!);
          }}
          className="grid h-8 w-8 place-items-center rounded-lg text-neutral-500 transition hover:bg-neutral-100"
        >
          <ArrowLeft size={18} />
        </button>
      )}
      {/* logo placeholder */}
      <div className="flex items-center gap-2">
        <div className="grid h-8 w-8 place-items-center rounded-lg bg-accent text-white">
          <Sparkles size={18} />
        </div>
        <span className="hidden text-sm font-semibold text-neutral-800 sm:block">
          Postlys
        </span>
      </div>

      {/* email name */}
      <input
        value={name}
        onChange={(e) => setName(e.target.value)}
        className="w-56 rounded-md border border-transparent px-2 py-1 text-sm font-medium text-neutral-700 hover:border-neutral-200 focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20"
        aria-label="Campaign name"
      />

      <LastEdited />

      <div className="mx-1 h-6 w-px bg-neutral-200" />

      {/* undo / redo */}
      <div className="flex items-center gap-1">
        <IconButton label="Undo (Ctrl+Z)" disabled={!canUndo} onClick={undo}>
          <Undo2 size={18} />
        </IconButton>
        <IconButton label="Redo (Ctrl+Shift+Z)" disabled={!canRedo} onClick={redo}>
          <Redo2 size={18} />
        </IconButton>
      </div>

      {/* device toggle — centered */}
      <div className="ml-auto flex items-center rounded-lg bg-neutral-100 p-0.5">
        <SegButton active={device === "desktop"} onClick={() => setDevice("desktop")}>
          <Monitor size={16} />
          <span>Desktop</span>
        </SegButton>
        <SegButton active={device === "mobile"} onClick={() => setDevice("mobile")}>
          <Smartphone size={16} />
          <span>Mobile</span>
        </SegButton>
      </div>

      {host.settingsUrl && (
        <button
          type="button"
          onClick={() => {
            void saveNow();
            window.location.assign(host.settingsUrl!);
          }}
          className="flex items-center gap-1.5 rounded-lg border border-neutral-200 px-3 py-2 text-sm font-medium text-neutral-600 transition hover:bg-neutral-50"
        >
          <Settings2 size={16} />
          Campaign settings
        </button>
      )}

      {/* reuse: templates + brand kit */}
      <button
        type="button"
        onClick={() => setModal("templates")}
        className="flex items-center gap-1.5 rounded-lg border border-neutral-200 px-3 py-2 text-sm font-medium text-neutral-600 transition hover:bg-neutral-50"
      >
        <LayoutTemplate size={16} />
        Templates
      </button>
      <button
        type="button"
        onClick={() => setModal("assets")}
        aria-label="Media library"
        title="Media library"
        className="grid h-9 w-9 place-items-center rounded-lg border border-neutral-200 text-neutral-600 transition hover:bg-neutral-50"
      >
        <ImagePlus size={16} />
      </button>
      <button
        type="button"
        onClick={() => setModal("links")}
        aria-label="Link tracking"
        title="Link tracking"
        className="grid h-9 w-9 place-items-center rounded-lg border border-neutral-200 text-neutral-600 transition hover:bg-neutral-50"
      >
        <Link2 size={16} />
      </button>
      <button
        type="button"
        onClick={() => setModal("history")}
        aria-label="Version history"
        title="Version history"
        className="grid h-9 w-9 place-items-center rounded-lg border border-neutral-200 text-neutral-600 transition hover:bg-neutral-50"
      >
        <HistoryIcon size={16} />
      </button>
      <button
        type="button"
        onClick={() => setModal("brand")}
        aria-label="Brand kit"
        title="Brand kit"
        className="grid h-9 w-9 place-items-center rounded-lg border border-neutral-200 text-neutral-600 transition hover:bg-neutral-50"
      >
        <Palette size={16} />
      </button>

      {/* preview + test + save */}
      <button
        type="button"
        onClick={() => setModal("preview")}
        className="flex items-center gap-1.5 rounded-lg border border-neutral-200 px-3 py-2 text-sm font-medium text-neutral-600 transition hover:bg-neutral-50"
      >
        <Eye size={16} />
        Preview
      </button>
      <button
        type="button"
        onClick={() => setModal("test")}
        className="flex items-center gap-1.5 rounded-lg border border-neutral-200 px-3 py-2 text-sm font-medium text-neutral-600 transition hover:bg-neutral-50"
      >
        <Send size={15} />
        Send test
      </button>
      <SaveIndicator />
      <button
        onClick={() => void saveNow()}
        disabled={viewOnly}
        className="rounded-lg bg-accent px-4 py-2 text-sm font-semibold text-white shadow-sm transition hover:bg-accent-hover focus:outline-none focus:ring-2 focus:ring-accent/30 disabled:cursor-not-allowed disabled:opacity-40"
        type="button"
      >
        Save
      </button>

      {modal === "preview" && <PreviewModal onClose={() => setModal(null)} />}
      {modal === "test" && <TestSendModal onClose={() => setModal(null)} />}
      {modal === "brand" && <BrandKitModal onClose={() => setModal(null)} />}
      {modal === "templates" && <TemplateGalleryModal onClose={() => setModal(null)} />}
      {modal === "assets" && <AssetLibraryModal onClose={() => setModal(null)} />}
      {modal === "links" && <LinkTrackingModal onClose={() => setModal(null)} />}
      {modal === "history" && <HistoryDrawer onClose={() => setModal(null)} />}
    </header>
  );
}

function LastEdited() {
  const by = useEditorStore((s) => s.lastEditedBy);
  const at = useEditorStore((s) => s.lastEditedAt);
  const [, tick] = useState(0);
  useEffect(() => {
    const t = setInterval(() => tick((n) => n + 1), 30_000); // refresh "N min ago"
    return () => clearInterval(t);
  }, []);
  if (!by || !at) return null;
  return (
    <span className="hidden text-xs text-neutral-400 md:inline">
      Last edited by {by}, {timeAgo(at)}
    </span>
  );
}

function SaveIndicator() {
  const status = useEditorStore((s) => s.saveStatus);
  const error = useEditorStore((s) => s.saveError);
  const dirty = useEditorStore((s) => s.dirty);
  const emailId = useEditorStore((s) => s.emailId);

  if (emailId == null) return null; // sample / standalone mode

  if (status === "saving")
    return (
      <span className="flex items-center gap-1.5 text-xs text-neutral-500">
        <Loader2 size={14} className="animate-spin" /> Saving…
      </span>
    );
  if (status === "error")
    return (
      <span className="flex items-center gap-2 text-xs text-red-600" title={error}>
        <AlertCircle size={14} />
        <span className="max-w-[160px] truncate">{error || "Save failed"}</span>
        <button
          type="button"
          onClick={() => void saveNow()}
          className="font-semibold text-red-600 underline hover:text-red-700"
        >
          Retry
        </button>
        {/-changed|another|reload/i.test(error) && (
          <button
            type="button"
            onClick={() => void reloadFromServer()}
            className="font-semibold text-neutral-600 underline hover:text-neutral-800"
          >
            Reload
          </button>
        )}
      </span>
    );
  if (status === "saved" && !dirty)
    return (
      <span className="flex items-center gap-1.5 text-xs text-neutral-400">
        <Check size={14} className="text-green-500" /> Saved
      </span>
    );
  if (dirty)
    return <span className="text-xs text-neutral-400">Unsaved changes</span>;
  return null;
}

function IconButton({
  children,
  label,
  disabled,
  onClick,
}: {
  children: React.ReactNode;
  label: string;
  disabled?: boolean;
  onClick?: () => void;
}) {
  return (
    <button
      type="button"
      aria-label={label}
      title={label}
      disabled={disabled}
      onClick={onClick}
      className="grid h-8 w-8 place-items-center rounded-md text-neutral-600 transition hover:bg-neutral-100 disabled:cursor-not-allowed disabled:text-neutral-300 disabled:hover:bg-transparent"
    >
      {children}
    </button>
  );
}

function SegButton({
  children,
  active,
  onClick,
}: {
  children: React.ReactNode;
  active: boolean;
  onClick: () => void;
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      className={`flex items-center gap-1.5 rounded-md px-3 py-1.5 text-xs font-medium transition ${
        active
          ? "bg-white text-neutral-800 shadow-sm"
          : "text-neutral-500 hover:text-neutral-700"
      }`}
    >
      {children}
    </button>
  );
}
