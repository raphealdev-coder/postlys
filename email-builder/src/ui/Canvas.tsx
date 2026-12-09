import type { CSSProperties, MouseEvent } from "react";
import { useDraggable, useDroppable } from "@dnd-kit/core";
import { useEditorStore } from "../store";
import type { Block, Column, Section, Spacing } from "../types";
import { BlockRenderer } from "./BlockRenderer";
import { useDragState } from "../dnd/dragTypes";

function padStyle(p: Spacing): CSSProperties {
  return {
    paddingTop: p.top,
    paddingRight: p.right,
    paddingBottom: p.bottom,
    paddingLeft: p.left,
  };
}

export function Canvas() {
  const doc = useEditorStore((s) => s.doc);
  const device = useEditorStore((s) => s.device);
  const clearSelection = useEditorStore((s) => s.clearSelection);

  const width = device === "mobile" ? 375 : doc.settings.contentWidth;

  return (
    <main
      className="scroll-thin flex-1 overflow-y-auto bg-neutral-100 p-8"
      onClick={clearSelection}
    >
      <div
        className="mx-auto overflow-hidden rounded-xl shadow-canvas transition-all"
        style={{ width, maxWidth: "100%", background: "#ffffff" }}
      >
        {doc.sections.map((section) => (
          <SectionView key={section.id} section={section} />
        ))}
      </div>
    </main>
  );
}

function SectionView({ section }: { section: Section }) {
  return (
    <div style={{ background: section.backgroundColor || undefined }}>
      <div
        style={{
          ...padStyle(section.padding),
          background: section.contentBackgroundColor || undefined,
        }}
      >
        <div className="flex gap-0">
          {section.columns.map((col) => (
            <ColumnView key={col.id} column={col} />
          ))}
        </div>
      </div>
    </div>
  );
}

function ColumnView({ column }: { column: Column }) {
  const { active, dropTarget } = useDragState();
  const { setNodeRef, isOver } = useDroppable({
    id: `column:${column.id}`,
    data: { type: "column", columnId: column.id, blockCount: column.blocks.length },
  });

  const align =
    column.verticalAlign === "middle"
      ? "center"
      : column.verticalAlign === "bottom"
        ? "flex-end"
        : "flex-start";

  const targetsThisColumn = dropTarget?.columnId === column.id;
  const dragging = active != null;

  return (
    <div
      ref={setNodeRef}
      style={{
        flexGrow: column.weight,
        flexBasis: 0,
        background: column.backgroundColor || undefined,
        ...padStyle(column.padding),
        display: "flex",
        flexDirection: "column",
        justifyContent: align,
      }}
    >
      {column.blocks.length === 0 ? (
        <EmptyDropZone active={dragging} highlighted={targetsThisColumn && isOver} />
      ) : (
        <>
          {column.blocks.map((block, i) => (
            <div key={block.id}>
              {targetsThisColumn && dropTarget?.index === i && <InsertionLine />}
              <DraggableBlock block={block} columnId={column.id} index={i} />
            </div>
          ))}
          {targetsThisColumn && dropTarget?.index === column.blocks.length && <InsertionLine />}
        </>
      )}
    </div>
  );
}

function EmptyDropZone({ active, highlighted }: { active: boolean; highlighted: boolean }) {
  return (
    <div
      className={`m-2 rounded-lg border border-dashed py-8 text-center text-xs transition ${
        highlighted
          ? "border-blue-400 bg-blue-50 text-blue-500"
          : active
            ? "border-neutral-300 text-neutral-400"
            : "border-neutral-200 text-neutral-300"
      }`}
    >
      Drag a block here
    </div>
  );
}

function InsertionLine() {
  return (
    <div className="relative my-0.5 h-0.5 rounded-full bg-blue-500">
      <span className="absolute -left-1 top-1/2 h-2 w-2 -translate-y-1/2 rounded-full bg-blue-500" />
    </div>
  );
}

function DraggableBlock({
  block,
  columnId,
  index,
}: {
  block: Block;
  columnId: string;
  index: number;
}) {
  const { active } = useDragState();
  const selected = useEditorStore(
    (s) => s.selection.kind === "block" && s.selection.id === block.id
  );
  const select = useEditorStore((s) => s.select);

  const isActiveBlock = active?.kind === "block" && active.blockId === block.id;

  const drag = useDraggable({
    id: `block:${block.id}`,
    data: { kind: "block", blockId: block.id, blockType: block.type, columnId },
  });
  const drop = useDroppable({
    id: `blockdrop:${block.id}`,
    data: { type: "block", columnId, index },
    disabled: isActiveBlock, // don't let a block be a drop target for itself
  });

  const setRefs = (el: HTMLElement | null) => {
    drag.setNodeRef(el);
    drop.setNodeRef(el);
  };

  function onClick(e: MouseEvent) {
    e.stopPropagation();
    select({ kind: "block", id: block.id });
  }

  return (
    <div
      ref={setRefs}
      {...drag.attributes}
      {...drag.listeners}
      onClick={onClick}
      style={{ opacity: drag.isDragging ? 0.4 : 1 }}
      className={`relative cursor-pointer touch-none rounded-sm transition ${
        selected
          ? "outline outline-2 outline-blue-500"
          : "outline outline-1 outline-transparent hover:outline-blue-200"
      }`}
    >
      <BlockRenderer block={block} />
    </div>
  );
}
