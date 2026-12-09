import { useState } from "react";
import { useDraggable } from "@dnd-kit/core";
import { paletteItems, type PaletteItem } from "./blockMeta";

type Tab = "blocks" | "layouts";

export function LeftPanel() {
  const [tab, setTab] = useState<Tab>("blocks");

  return (
    <aside className="flex w-[280px] flex-none flex-col border-r border-neutral-200 bg-white">
      <div className="flex flex-none gap-1 border-b border-neutral-200 p-2">
        <TabButton active={tab === "blocks"} onClick={() => setTab("blocks")}>
          Blocks
        </TabButton>
        <TabButton active={tab === "layouts"} onClick={() => setTab("layouts")}>
          Layouts
        </TabButton>
      </div>

      <div className="scroll-thin flex-1 overflow-y-auto p-3">
        {tab === "blocks" ? <BlocksGrid /> : <LayoutsPlaceholder />}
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
      <span className="text-xs font-medium text-neutral-600 group-hover:text-accent">
        {label}
      </span>
    </button>
  );
}

function LayoutsPlaceholder() {
  const layouts: number[][] = [[1], [1, 1], [1, 1, 1], [2, 1], [1, 2]];
  return (
    <div className="grid grid-cols-2 gap-2.5">
      {layouts.map((weights, i) => (
        <button
          key={i}
          type="button"
          className="flex h-16 cursor-grab items-stretch gap-1 rounded-xl border border-neutral-200 bg-white p-2 shadow-panel transition hover:border-accent/40 hover:shadow-md"
        >
          {weights.map((w, j) => (
            <div key={j} style={{ flexGrow: w }} className="rounded-md bg-neutral-100" />
          ))}
        </button>
      ))}
    </div>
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
      className={`flex-1 rounded-lg px-3 py-1.5 text-sm font-medium transition ${
        active ? "bg-neutral-100 text-neutral-900" : "text-neutral-500 hover:text-neutral-700"
      }`}
    >
      {children}
    </button>
  );
}
