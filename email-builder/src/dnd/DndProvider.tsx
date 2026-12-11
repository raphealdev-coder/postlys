// =============================================================================
// Drag-and-drop orchestration.
//
// ONE <DndContext> wraps the whole editor. Every column is a droppable zone and
// every block is *also* a droppable (so we can read its index), on top of being
// draggable. We do NOT use nested <SortableContext>s — see the note at the
// bottom of this file for why, and how the nesting is resolved instead.
//
// The provider owns two pieces of ephemeral state — what's being dragged
// (`active`) and where it will land (`dropTarget`) — and pushes them down
// through DragStateContext so the canvas can draw the blue insertion line and
// the empty-column highlight. Nothing here mutates the document directly; the
// drop is committed through the store's addBlock / moveBlock / addSection.
// =============================================================================

import { useState, type ReactNode } from "react";
import {
  DndContext,
  DragOverlay,
  PointerSensor,
  KeyboardSensor,
  useSensor,
  useSensors,
  pointerWithin,
  type DragStartEvent,
  type DragOverEvent,
  type DragEndEvent,
} from "@dnd-kit/core";
import { useEditorStore } from "../store";
import { locateColumn, locateBlock } from "../tree";
import {
  DragStateContext,
  type ActiveDrag,
  type DropTarget,
  type DroppableData,
} from "./dragTypes";
import { DragOverlayCard } from "./DragOverlayCard";

export function DndProvider({ children }: { children: ReactNode }) {
  const [active, setActive] = useState<ActiveDrag | null>(null);
  const [dropTarget, setDropTarget] = useState<DropTarget | null>(null);

  // distance constraint so a click (select) isn't swallowed as a drag
  const sensors = useSensors(
    useSensor(PointerSensor, { activationConstraint: { distance: 5 } }),
    useSensor(KeyboardSensor)
  );

  const addBlock = useEditorStore((s) => s.addBlock);
  const moveBlock = useEditorStore((s) => s.moveBlock);
  const addSection = useEditorStore((s) => s.addSection);
  const select = useEditorStore((s) => s.select);

  /**
   * Resolve the current pointer position into a (columnId, index) target.
   * - Over a block: insert before/after it by comparing the dragged item's
   *   vertical center to the block's center.
   * - Over a column (its padding / an empty column): append at the end.
   */
  function computeTarget(e: DragOverEvent | DragEndEvent): DropTarget | null {
    const { over, active: act } = e;
    if (!over) return null;
    const data = over.data.current as DroppableData | undefined;
    if (!data) return null;

    if (data.type === "block") {
      const dragged = act.rect.current.translated;
      const draggedCenterY = dragged ? dragged.top + dragged.height / 2 : 0;
      const overCenterY = over.rect.top + over.rect.height / 2;
      const after = draggedCenterY > overCenterY;
      return { columnId: data.columnId, index: data.index + (after ? 1 : 0) };
    }
    // column
    return { columnId: data.columnId, index: data.blockCount };
  }

  function onDragStart(e: DragStartEvent) {
    setActive((e.active.data.current as ActiveDrag) ?? null);
  }

  function onDragOver(e: DragOverEvent) {
    setDropTarget(computeTarget(e));
  }

  function onDragEnd(e: DragEndEvent) {
    const target = computeTarget(e) ?? dropTarget;
    const a = active;
    setActive(null);
    setDropTarget(null);
    if (!a) return;

    if (a.kind === "palette") {
      if (a.paletteKey === "columns") {
        // A layout drop inserts a fresh section with the dragged column weights
        // right after the section that owns the drop target. With no target
        // (e.g. an empty canvas) it's appended at the end.
        const weights = a.weights ?? [1, 1];
        const doc = useEditorStore.getState().doc;
        const loc = target ? locateColumn(doc, target.columnId) : null;
        addSection(weights, loc ? loc.si + 1 : undefined);
        return;
      }
      if (!target) return;
      addBlock(target.columnId, a.paletteKey, target.index);
      return;
    }

    if (!target) return;

    // Moving an existing block. If it stays in the same column and moves down,
    // the pre-removal index is one too high once it's spliced out — correct it.
    let index = target.index;
    if (a.columnId === target.columnId) {
      const from = locateBlock(useEditorStore.getState().doc, a.blockId);
      if (from && from.bi < index) index -= 1;
    }
    moveBlock(a.blockId, target.columnId, index);
    select({ kind: "block", id: a.blockId });
  }

  return (
    <DragStateContext.Provider value={{ active, dropTarget }}>
      <DndContext
        sensors={sensors}
        collisionDetection={pointerWithin}
        onDragStart={onDragStart}
        onDragOver={onDragOver}
        onDragEnd={onDragEnd}
        onDragCancel={() => {
          setActive(null);
          setDropTarget(null);
        }}
      >
        {children}
        <DragOverlay dropAnimation={null}>
          {active ? <DragOverlayCard active={active} /> : null}
        </DragOverlay>
      </DndContext>
    </DragStateContext.Provider>
  );
}
