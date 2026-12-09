import { useState } from "react";
import { Undo2, Redo2, Monitor, Smartphone, Sparkles, Eye, Send } from "lucide-react";
import { useEditorStore } from "../store";
import { PreviewModal } from "./PreviewModal";
import { TestSendModal } from "./TestSendModal";

export function TopBar() {
  const device = useEditorStore((s) => s.device);
  const setDevice = useEditorStore((s) => s.setDevice);
  const undo = useEditorStore((s) => s.undo);
  const redo = useEditorStore((s) => s.redo);
  const canUndo = useEditorStore((s) => s.past.length > 0);
  const canRedo = useEditorStore((s) => s.future.length > 0);
  const [name, setName] = useState("Untitled campaign");
  const [modal, setModal] = useState<"preview" | "test" | null>(null);

  return (
    <header className="flex h-14 flex-none items-center gap-4 border-b border-neutral-200 bg-white px-4">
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
      <button
        className="rounded-lg bg-accent px-4 py-2 text-sm font-semibold text-white shadow-sm transition hover:bg-accent-hover focus:outline-none focus:ring-2 focus:ring-accent/30"
        type="button"
      >
        Save
      </button>

      {modal === "preview" && <PreviewModal onClose={() => setModal(null)} />}
      {modal === "test" && <TestSendModal onClose={() => setModal(null)} />}
    </header>
  );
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
