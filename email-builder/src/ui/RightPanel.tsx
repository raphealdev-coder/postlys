import { MousePointer2 } from "lucide-react";
import { useEditorStore } from "../store";
import { getBlock } from "../tree";
import { blockLabels } from "./blockMeta";

export function RightPanel() {
  const selection = useEditorStore((s) => s.selection);
  const doc = useEditorStore((s) => s.doc);

  const block =
    selection.kind === "block" ? getBlock(doc, selection.id) : null;

  return (
    <aside className="flex w-[320px] flex-none flex-col border-l border-neutral-200 bg-white">
      <div className="flex h-11 flex-none items-center border-b border-neutral-200 px-4">
        <span className="text-sm font-semibold text-neutral-800">
          {block ? `${blockLabels[block.type]} settings` : "Settings"}
        </span>
      </div>

      <div className="scroll-thin flex-1 overflow-y-auto p-4">
        {block ? (
          <div className="space-y-3">
            <Row label="Block type" value={blockLabels[block.type]} />
            <Row label="Block id" value={block.id} mono />
            <p className="pt-2 text-xs text-neutral-400">
              Property controls for this block land in the next phase.
            </p>
          </div>
        ) : (
          <EmptyState />
        )}
      </div>
    </aside>
  );
}

function EmptyState() {
  return (
    <div className="flex h-full flex-col items-center justify-center gap-3 px-6 text-center">
      <div className="grid h-12 w-12 place-items-center rounded-full bg-neutral-100 text-neutral-400">
        <MousePointer2 size={22} strokeWidth={1.75} />
      </div>
      <p className="text-sm font-medium text-neutral-600">Select a block to edit</p>
      <p className="text-xs text-neutral-400">
        Click any block on the canvas to see its settings here.
      </p>
    </div>
  );
}

function Row({ label, value, mono }: { label: string; value: string; mono?: boolean }) {
  return (
    <div className="flex items-center justify-between gap-3 rounded-lg bg-neutral-50 px-3 py-2">
      <span className="text-xs font-medium text-neutral-500">{label}</span>
      <span
        className={`truncate text-xs text-neutral-800 ${mono ? "font-mono" : "font-medium"}`}
      >
        {value}
      </span>
    </div>
  );
}
