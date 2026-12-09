import { useLayoutEffect, useState } from "react";
import { createPortal } from "react-dom";
import { ArrowUp, ArrowDown, GripVertical, Copy, Trash2, BookmarkPlus } from "lucide-react";
import { useEditorStore } from "../store";
import { getBlock } from "../tree";
import { createSavedBlockApi } from "../api/client";
import { blockLabels } from "./blockMeta";
import type { Block } from "../types";

function blockName(block: Block): string {
  return `My ${blockLabels[block.type]}`;
}

const TOOLBAR_W = 184;
const TOOLBAR_H = 34;
const GAP = 8;
const TOP_LIMIT = 60; // keep clear of the app top bar

/** A small action toolbar pinned above the selected block. Rendered in a portal
 *  with fixed positioning computed from the block's rect, so it is never clipped
 *  by the canvas's overflow and stays put while the canvas scrolls. */
export function FloatingToolbar() {
  const selection = useEditorStore((s) => s.selection);
  const doc = useEditorStore((s) => s.doc); // recompute when the block moves
  const moveUp = useEditorStore((s) => s.moveBlockUp);
  const moveDown = useEditorStore((s) => s.moveBlockDown);
  const duplicate = useEditorStore((s) => s.duplicateBlock);
  const remove = useEditorStore((s) => s.deleteBlock);
  const clearSelection = useEditorStore((s) => s.clearSelection);
  const addSavedBlock = useEditorStore((s) => s.addSavedBlock);

  function saveBlock(id: string) {
    const block = getBlock(useEditorStore.getState().doc, id);
    if (!block) return;
    const name = window.prompt("Name this saved block", blockName(block));
    if (name === null) return;
    const item = addSavedBlock(name, block);
    // best-effort persist; harmless 404 in standalone dev
    void createSavedBlockApi(item.name, item.kind, item.json).catch(() => {});
  }

  const blockId = selection.kind === "block" ? selection.id : null;
  const [pos, setPos] = useState<{ top: number; left: number; below: boolean } | null>(null);

  useLayoutEffect(() => {
    if (!blockId) {
      setPos(null);
      return;
    }
    function compute() {
      const el = document.querySelector(`[data-block-id="${blockId}"]`);
      if (!el) {
        setPos(null);
        return;
      }
      const r = el.getBoundingClientRect();
      let top = r.top - TOOLBAR_H - GAP;
      let below = false;
      if (top < TOP_LIMIT) {
        top = r.top + GAP; // place just inside the top of the block instead
        below = true;
      }
      let left = r.right - TOOLBAR_W;
      left = Math.max(12, Math.min(left, window.innerWidth - TOOLBAR_W - 12));
      setPos({ top, left, below });
    }
    compute();
    const scroller = document.querySelector("main");
    window.addEventListener("resize", compute);
    scroller?.addEventListener("scroll", compute, { passive: true });
    return () => {
      window.removeEventListener("resize", compute);
      scroller?.removeEventListener("scroll", compute);
    };
  }, [blockId, doc]);

  if (!blockId || !pos) return null;

  return createPortal(
    <div
      style={{ position: "fixed", top: pos.top, left: pos.left, zIndex: 50 }}
      className="flex items-center gap-0.5 rounded-lg border border-neutral-200 bg-white px-1 py-1 shadow-lg"
      onMouseDown={(e) => e.stopPropagation()}
    >
      <TBtn label="Move up" onClick={() => moveUp(blockId)}>
        <ArrowUp size={15} />
      </TBtn>
      <TBtn label="Move down" onClick={() => moveDown(blockId)}>
        <ArrowDown size={15} />
      </TBtn>
      <span className="grid h-7 w-7 cursor-grab place-items-center text-neutral-400" title="Drag to move">
        <GripVertical size={15} />
      </span>
      <span className="mx-0.5 h-5 w-px bg-neutral-200" />
      <TBtn label="Save block" onClick={() => saveBlock(blockId)}>
        <BookmarkPlus size={15} />
      </TBtn>
      <TBtn label="Duplicate" onClick={() => duplicate(blockId)}>
        <Copy size={15} />
      </TBtn>
      <TBtn
        label="Delete"
        danger
        onClick={() => {
          remove(blockId);
          clearSelection();
        }}
      >
        <Trash2 size={15} />
      </TBtn>
    </div>,
    document.body
  );
}

function TBtn({
  children,
  label,
  danger,
  onClick,
}: {
  children: React.ReactNode;
  label: string;
  danger?: boolean;
  onClick: () => void;
}) {
  return (
    <button
      type="button"
      title={label}
      aria-label={label}
      onClick={onClick}
      className={`grid h-7 w-7 place-items-center rounded-md transition ${
        danger
          ? "text-neutral-500 hover:bg-red-50 hover:text-red-600"
          : "text-neutral-600 hover:bg-neutral-100"
      }`}
    >
      {children}
    </button>
  );
}
