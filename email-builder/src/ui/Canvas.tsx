import type { CSSProperties, MouseEvent } from "react";
import { useEditorStore } from "../store";
import type { Block, Column, Section, Spacing } from "../types";
import { BlockRenderer } from "./BlockRenderer";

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
        style={{
          width,
          maxWidth: "100%",
          background: "#ffffff",
        }}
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
  const align =
    column.verticalAlign === "middle"
      ? "center"
      : column.verticalAlign === "bottom"
        ? "flex-end"
        : "flex-start";
  return (
    <div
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
        <div className="m-2 rounded-lg border border-dashed border-neutral-200 py-8 text-center text-xs text-neutral-300">
          Empty column
        </div>
      ) : (
        column.blocks.map((block) => <SelectableBlock key={block.id} block={block} />)
      )}
    </div>
  );
}

function SelectableBlock({ block }: { block: Block }) {
  const selected = useEditorStore(
    (s) => s.selection.kind === "block" && s.selection.id === block.id
  );
  const select = useEditorStore((s) => s.select);

  function onClick(e: MouseEvent) {
    e.stopPropagation(); // don't bubble to canvas clear-selection
    select({ kind: "block", id: block.id });
  }

  return (
    <div
      onClick={onClick}
      className={`relative cursor-pointer rounded-sm transition ${
        selected
          ? "outline outline-2 outline-blue-500"
          : "outline outline-1 outline-transparent hover:outline-blue-200"
      }`}
    >
      <BlockRenderer block={block} />
    </div>
  );
}
