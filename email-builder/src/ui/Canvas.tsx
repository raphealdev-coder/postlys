import { memo, useEffect, useRef, useState, type CSSProperties, type KeyboardEvent, type MouseEvent } from "react";
import { useDraggable, useDroppable } from "@dnd-kit/core";
import { Plus, Eye, Smartphone, Monitor } from "lucide-react";
import { useEditorStore } from "../store";
import type { Block, BlockType, Column, Section, Spacing } from "../types";
import { BlockRenderer } from "./BlockRenderer";
import { BlockErrorBoundary } from "./BlockErrorBoundary";
import { useDragState } from "../dnd/dragTypes";
import { TextBlockEditor } from "../editor/TextBlockEditor";
import { paletteItems, blockLabels } from "./blockMeta";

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

const SectionView = memo(function SectionView({ section }: { section: Section }) {
  const select = useEditorStore((s) => s.select);
  const selected = useEditorStore(
    (s) => s.selection.kind === "section" && s.selection.id === section.id
  );
  return (
    <div
      style={{ background: section.backgroundColor || undefined }}
      onClick={(e) => {
        e.stopPropagation();
        select({ kind: "section", id: section.id });
      }}
      className={`relative transition ${selected ? "outline outline-2 outline-violet-400" : ""}`}
    >
      {selected && (
        <span className="absolute right-1 top-1 z-10 rounded bg-violet-500 px-1.5 py-0.5 text-[10px] font-medium text-white">
          Section
        </span>
      )}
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
});

const ColumnView = memo(function ColumnView({ column }: { column: Column }) {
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
              {!dragging && <AddBetween columnId={column.id} index={i} />}
              <DraggableBlock block={block} columnId={column.id} index={i} />
            </div>
          ))}
          {targetsThisColumn && dropTarget?.index === column.blocks.length && <InsertionLine />}
          {!dragging && <AddBetween columnId={column.id} index={column.blocks.length} />}
        </>
      )}
    </div>
  );
});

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

function AddBetween({ columnId, index }: { columnId: string; index: number }) {
  const addBlock = useEditorStore((s) => s.addBlock);
  const select = useEditorStore((s) => s.select);
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);

  useEffect(() => {
    function onDoc(e: globalThis.MouseEvent) {
      if (ref.current && !ref.current.contains(e.target as unknown as HTMLElement)) setOpen(false);
    }
    if (open) document.addEventListener("mousedown", onDoc);
    return () => document.removeEventListener("mousedown", onDoc);
  }, [open]);

  const blockTypes = paletteItems.filter((p) => p.key !== "columns");

  return (
    <div
      ref={ref}
      className="group/add relative flex h-3 items-center justify-center"
      onClick={(e) => e.stopPropagation()}
    >
      {/* hover line */}
      <span className="absolute left-0 right-0 top-1/2 h-px -translate-y-1/2 bg-blue-300 opacity-0 transition group-hover/add:opacity-100" />
      <button
        type="button"
        onClick={() => setOpen((v) => !v)}
        className={`relative z-10 grid h-5 w-5 place-items-center rounded-full border border-blue-300 bg-white text-blue-500 shadow-sm transition ${
          open ? "opacity-100" : "opacity-0 group-hover/add:opacity-100"
        }`}
        title="Add block"
      >
        <Plus size={13} />
      </button>
      {open && (
        <div className="absolute top-6 z-20 grid w-56 grid-cols-2 gap-1 rounded-xl border border-neutral-200 bg-white p-2 shadow-lg">
          {blockTypes.map(({ key, label, icon: Icon }) => (
            <button
              key={key}
              type="button"
              className="flex items-center gap-2 rounded-lg px-2 py-2 text-xs font-medium text-neutral-600 transition hover:bg-accent-soft hover:text-accent"
              onClick={() => {
                addBlock(columnId, key as BlockType, index);
                setOpen(false);
                select({ kind: "none" });
              }}
            >
              <Icon size={15} />
              {label}
            </button>
          ))}
        </div>
      )}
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

const DraggableBlock = memo(function DraggableBlock({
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
  const moveUp = useEditorStore((s) => s.moveBlockUp);
  const moveDown = useEditorStore((s) => s.moveBlockDown);

  const isActiveBlock = active?.kind === "block" && active.blockId === block.id;
  // a selected text block is being edited inline — don't let drag swallow clicks
  const editingText = selected && block.type === "text";

  const drag = useDraggable({
    id: `block:${block.id}`,
    data: { kind: "block", blockId: block.id, blockType: block.type, columnId },
    disabled: editingText,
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

  function onKeyDown(e: KeyboardEvent) {
    if (editingText) return; // let the rich-text editor handle keys
    if (e.key === "Enter" || e.key === " ") {
      e.preventDefault();
      select({ kind: "block", id: block.id });
    } else if (e.altKey && e.key === "ArrowUp") {
      e.preventDefault();
      moveUp(block.id);
    } else if (e.altKey && e.key === "ArrowDown") {
      e.preventDefault();
      moveDown(block.id);
    }
  }

  // While editing a text block the draggable is disabled; dnd-kit then emits
  // aria-disabled on its attributes, which would mark the inline toolbar inside
  // this wrapper as disabled too. So only spread drag props when NOT editing.
  const dragProps = editingText ? {} : { ...drag.attributes, ...drag.listeners };

  return (
    <div
      ref={setRefs}
      data-block-id={block.id}
      {...dragProps}
      onClick={onClick}
      onKeyDown={onKeyDown}
      tabIndex={editingText ? -1 : 0}
      role="button"
      aria-label={`${blockLabels[block.type]} block${selected ? ", selected" : ""}. Enter to select, Alt+Arrow to move.`}
      aria-pressed={selected}
      style={{ opacity: drag.isDragging ? 0.4 : 1 }}
      className={`relative cursor-pointer touch-none rounded-sm outline-offset-1 transition focus:outline-none focus-visible:outline focus-visible:outline-2 focus-visible:outline-accent ${
        selected
          ? "outline outline-2 outline-blue-500"
          : "outline outline-1 outline-transparent hover:outline-blue-200"
      }`}
    >
      {(block.visibility || block.hideMobile || block.hideDesktop) && (
        <span className="absolute left-1 top-1 z-10 flex items-center gap-1">
          {block.visibility && (
            <span
              className="flex items-center gap-1 rounded bg-violet-100 px-1.5 py-0.5 text-[10px] font-medium text-violet-700"
              title={`Conditional: ${block.visibility.field}`}
            >
              <Eye size={10} /> Conditional
            </span>
          )}
          {block.hideMobile && (
            <span className="flex items-center gap-1 rounded bg-sky-100 px-1.5 py-0.5 text-[10px] font-medium text-sky-700" title="Hidden on mobile">
              <Smartphone size={10} />✕
            </span>
          )}
          {block.hideDesktop && (
            <span className="flex items-center gap-1 rounded bg-sky-100 px-1.5 py-0.5 text-[10px] font-medium text-sky-700" title="Hidden on desktop">
              <Monitor size={10} />✕
            </span>
          )}
        </span>
      )}
      {editingText ? (
        <TextBlockEditor block={block as Extract<Block, { type: "text" }>} />
      ) : (
        <BlockErrorBoundary blockType={block.type}>
          <BlockRenderer block={block} />
        </BlockErrorBoundary>
      )}
    </div>
  );
});
