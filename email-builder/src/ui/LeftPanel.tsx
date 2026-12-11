import { useState } from "react";
import { useDraggable } from "@dnd-kit/core";
import { Bookmark, Pencil, Trash2 } from "lucide-react";
import { paletteItems, type PaletteItem, blockLabels } from "./blockMeta";
import { useEditorStore } from "../store";
import { locateBlock } from "../tree";
import type { Block } from "../types";

type Tab = "blocks" | "layouts" | "saved";

export function LeftPanel() {
  const [tab, setTab] = useState<Tab>("blocks");
  const savedCount = useEditorStore((s) => s.savedBlocks.length);

  return (
    <aside className="flex w-[280px] flex-none flex-col border-r border-neutral-200 bg-white">
      <div className="flex flex-none gap-1 border-b border-neutral-200 p-2">
        <TabButton active={tab === "blocks"} onClick={() => setTab("blocks")}>
          Blocks
        </TabButton>
        <TabButton active={tab === "layouts"} onClick={() => setTab("layouts")}>
          Layouts
        </TabButton>
        <TabButton active={tab === "saved"} onClick={() => setTab("saved")}>
          Saved{savedCount > 0 ? ` (${savedCount})` : ""}
        </TabButton>
      </div>

      <div className="scroll-thin flex-1 overflow-y-auto p-3">
        {tab === "blocks" && <BlocksGrid />}
        {tab === "layouts" && <LayoutsGrid />}
        {tab === "saved" && <SavedList />}
      </div>
    </aside>
  );
}

function BlocksGrid() {
  return (
    <div className="grid grid-cols-2 gap-2.5">
      {paletteItems.map((item) => (
        <PaletteCard key={item.key} item={item} />
      ))}
    </div>
  );
}

function PaletteCard({ item }: { item: PaletteItem }) {
  const { key, label, icon: Icon } = item;
  const { attributes, listeners, setNodeRef, isDragging } = useDraggable({
    id: `palette:${key}`,
    data: { kind: "palette", paletteKey: key, label },
  });
  return (
    <button
      ref={setNodeRef}
      {...attributes}
      {...listeners}
      type="button"
      className={`group flex cursor-grab touch-none flex-col items-center justify-center gap-2 rounded-xl border border-neutral-200 bg-white py-5 text-neutral-500 shadow-panel transition hover:border-accent/40 hover:text-accent hover:shadow-md active:cursor-grabbing ${
        isDragging ? "opacity-40" : ""
      }`}
    >
      <Icon size={22} strokeWidth={1.75} />
      <span className="text-xs font-medium text-neutral-600 group-hover:text-accent">{label}</span>
    </button>
  );
}

function SavedList() {
  const saved = useEditorStore((s) => s.savedBlocks);
  const insertSavedBlock = useEditorStore((s) => s.insertSavedBlock);
  const renameSavedBlock = useEditorStore((s) => s.renameSavedBlock);
  const deleteSavedBlock = useEditorStore((s) => s.deleteSavedBlock);

  function insertTarget(): { columnId: string; index: number } | null {
    const s = useEditorStore.getState();
    if (s.selection.kind === "block") {
      const loc = locateBlock(s.doc, s.selection.id);
      if (loc) {
        const col = s.doc.sections[loc.si].columns[loc.ci];
        return { columnId: col.id, index: loc.bi + 1 };
      }
    }
    const secs = s.doc.sections;
    const sec = secs[secs.length - 1];
    if (!sec) return null;
    const col = sec.columns[0];
    return { columnId: col.id, index: col.blocks.length };
  }

  if (saved.length === 0) {
    return (
      <div className="flex flex-col items-center gap-2 px-4 py-10 text-center">
        <div className="grid h-10 w-10 place-items-center rounded-full bg-neutral-100 text-neutral-400">
          <Bookmark size={18} />
        </div>
        <p className="text-sm font-medium text-neutral-600">No saved blocks yet</p>
        <p className="text-xs text-neutral-400">Select a block and use “Save block” to reuse it here.</p>
      </div>
    );
  }

  return (
    <div className="flex flex-col gap-2">
      {saved.map((item) => {
        let block: Block | null = null;
        try {
          block = JSON.parse(item.json) as Block;
        } catch {
          block = null;
        }
        return (
          <div
            key={item.id}
            className="group flex items-center gap-2 rounded-lg border border-neutral-200 bg-white px-3 py-2 shadow-panel transition hover:border-accent/40"
          >
            <button
              type="button"
              onClick={() => {
                const t = insertTarget();
                if (t) insertSavedBlock(item.id, t.columnId, t.index);
              }}
              className="flex-1 text-left"
              title="Insert into the email"
            >
              <div className="truncate text-sm font-medium text-neutral-700">{item.name}</div>
              <div className="text-[11px] text-neutral-400">{block ? blockLabels[block.type] : item.kind}</div>
            </button>
            <button
              type="button"
              onClick={() => {
                const n = window.prompt("Rename saved block", item.name);
                if (n) renameSavedBlock(item.id, n);
              }}
              className="grid h-7 w-7 place-items-center rounded-md text-neutral-400 opacity-0 transition hover:bg-neutral-100 hover:text-neutral-600 group-hover:opacity-100"
              title="Rename"
            >
              <Pencil size={13} />
            </button>
            <button
              type="button"
              onClick={() => deleteSavedBlock(item.id)}
              className="grid h-7 w-7 place-items-center rounded-md text-neutral-400 opacity-0 transition hover:bg-red-50 hover:text-red-600 group-hover:opacity-100"
              title="Delete"
            >
              <Trash2 size={13} />
            </button>
          </div>
        );
      })}
    </div>
  );
}

function LayoutsGrid() {
  const layouts: { weights: number[]; label: string }[] = [
    { weights: [1], label: "1 column" },
    { weights: [1, 1], label: "2 columns" },
    { weights: [1, 1, 1], label: "3 columns" },
    { weights: [2, 1], label: "2:1 columns" },
    { weights: [1, 2], label: "1:2 columns" },
  ];
  return (
    <div className="grid grid-cols-2 gap-2.5">
      {layouts.map((l, i) => (
        <LayoutCard key={i} weights={l.weights} label={l.label} />
      ))}
    </div>
  );
}

function LayoutCard({ weights, label }: { weights: number[]; label: string }) {
  const { attributes, listeners, setNodeRef, isDragging } = useDraggable({
    id: `layout:${weights.join("-")}`,
    data: { kind: "palette", paletteKey: "columns", label, weights },
  });
  return (
    <button
      ref={setNodeRef}
      {...attributes}
      {...listeners}
      type="button"
      title={label}
      className={`flex h-16 cursor-grab touch-none items-stretch gap-1 rounded-xl border border-neutral-200 bg-white p-2 shadow-panel transition hover:border-accent/40 hover:shadow-md active:cursor-grabbing ${
        isDragging ? "opacity-40" : ""
      }`}
    >
      {weights.map((w, j) => (
        <div key={j} style={{ flexGrow: w }} className="rounded-md bg-neutral-100" />
      ))}
    </button>
  );
}

function TabButton({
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
      className={`flex-1 rounded-lg px-2 py-1.5 text-xs font-medium transition ${
        active ? "bg-neutral-100 text-neutral-900" : "text-neutral-500 hover:text-neutral-700"
      }`}
    >
      {children}
    </button>
  );
}
