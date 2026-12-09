// =============================================================================
// Tree navigation helpers.
//
// The document is a nested tree but selection/drag/history work on flat ids, so
// we need to resolve "which section/column/block is this id?" into array
// indices. These are pure index lookups — they work equally on a frozen doc or
// an immer draft, which is why the store can call them mid-mutation.
// =============================================================================

import type { EmailDocument, Section, Column, Block, Id } from "./types";

export interface BlockLocation {
  si: number; // section index
  ci: number; // column index
  bi: number; // block index
}

export interface ColumnLocation {
  si: number;
  ci: number;
}

export function locateSection(doc: EmailDocument, id: Id): number {
  return doc.sections.findIndex((s) => s.id === id);
}

export function locateColumn(doc: EmailDocument, id: Id): ColumnLocation | null {
  for (let si = 0; si < doc.sections.length; si++) {
    const ci = doc.sections[si].columns.findIndex((c) => c.id === id);
    if (ci !== -1) return { si, ci };
  }
  return null;
}

export function locateBlock(doc: EmailDocument, id: Id): BlockLocation | null {
  for (let si = 0; si < doc.sections.length; si++) {
    const cols = doc.sections[si].columns;
    for (let ci = 0; ci < cols.length; ci++) {
      const bi = cols[ci].blocks.findIndex((b) => b.id === id);
      if (bi !== -1) return { si, ci, bi };
    }
  }
  return null;
}

export function getSection(doc: EmailDocument, id: Id): Section | null {
  const si = locateSection(doc, id);
  return si === -1 ? null : doc.sections[si];
}

export function getColumn(doc: EmailDocument, id: Id): Column | null {
  const loc = locateColumn(doc, id);
  return loc ? doc.sections[loc.si].columns[loc.ci] : null;
}

export function getBlock(doc: EmailDocument, id: Id): Block | null {
  const loc = locateBlock(doc, id);
  return loc ? doc.sections[loc.si].columns[loc.ci].blocks[loc.bi] : null;
}

/** Clamp an insertion index into [0, length]. */
export function clampIndex(index: number | undefined, length: number): number {
  if (index == null || index > length) return length;
  if (index < 0) return 0;
  return index;
}
