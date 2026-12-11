// Drag/drop data contracts shared between the DnD provider and the canvas.
//
// Everything a drag needs to know travels in dnd-kit's `data.current`, typed
// here so onDragEnd can switch exhaustively on the source.

import { createContext, useContext } from "react";
import type { BlockType } from "../types";

/** Left-panel palette keys: every block type plus the "columns" layout action. */
export type PaletteKey = BlockType | "columns";

/** What is currently being dragged. Set in onDragStart from active.data. */
export type ActiveDrag =
  | { kind: "palette"; paletteKey: PaletteKey; label: string; weights?: number[] }
  | { kind: "block"; blockId: string; blockType: BlockType; columnId: string };

/** Where the dragged thing will land: a column and an insertion index. */
export interface DropTarget {
  columnId: string;
  index: number;
}

/** data.current attached to droppables so the provider can resolve a target. */
export type DroppableData =
  | { type: "column"; columnId: string; blockCount: number }
  | { type: "block"; columnId: string; index: number };

interface DragState {
  active: ActiveDrag | null;
  dropTarget: DropTarget | null;
}

export const DragStateContext = createContext<DragState>({
  active: null,
  dropTarget: null,
});

export const useDragState = () => useContext(DragStateContext);
