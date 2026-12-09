import { useEffect } from "react";
import { useEditor, EditorContent, type Editor } from "@tiptap/react";
import {
  Bold,
  Italic,
  Underline as UnderlineIcon,
  Link2,
  List,
  ListOrdered,
  AlignLeft,
  AlignCenter,
  AlignRight,
  Braces,
  ChevronDown,
} from "lucide-react";
import { useState, useRef } from "react";
import { useEditorStore } from "../store";
import type { CSSProperties } from "react";
import type { TextBlock, Spacing } from "../types";
import { buildExtensions } from "./extensions";
import { BRAND_PALETTE } from "../ui/settings/palette";

function padStyle(p: Spacing): CSSProperties {
  return { paddingTop: p.top, paddingRight: p.right, paddingBottom: p.bottom, paddingLeft: p.left };
}

const FONT_SIZES = ["12px", "14px", "16px", "18px", "20px", "24px", "28px", "32px"];

export function TextBlockEditor({ block }: { block: TextBlock }) {
  const updateBlockProps = useEditorStore((s) => s.updateBlockProps);
  const mergeTags = useEditorStore((s) => s.mergeTags);
  const p = block.props;

  const editor = useEditor(
    {
      extensions: buildExtensions(),
      content: p.html,
      editorProps: {
        attributes: { class: "tiptap-content focus:outline-none" },
      },
      onUpdate: ({ editor }) => {
        // transient so one editing session is one undo step
        updateBlockProps<"text">(block.id, { html: editor.getHTML() }, { transient: true });
      },
    },
    [block.id]
  );

  // keep editor in sync if the html changes underneath us (undo/redo) while not focused
  useEffect(() => {
    if (editor && !editor.isFocused && editor.getHTML() !== p.html) {
      editor.commands.setContent(p.html, { emitUpdate: false });
    }
  }, [editor, p.html]);

  // focus the editor as soon as it mounts (block was just selected)
  useEffect(() => {
    editor?.commands.focus("end");
  }, [editor]);

  return (
    <div
      style={{
        ...padStyle(p.padding),
        textAlign: p.align,
        color: p.color,
        fontFamily: p.fontFamily,
        fontSize: p.fontSize,
        lineHeight: p.lineHeight,
      }}
    >
      {editor && <Toolbar editor={editor} mergeTags={mergeTags} />}
      <EditorContent editor={editor} />
    </div>
  );
}

function Toolbar({
  editor,
  mergeTags,
}: {
  editor: Editor;
  mergeTags: { token: string; label: string }[];
}) {
  const [showColor, setShowColor] = useState(false);
  const [showMerge, setShowMerge] = useState(false);
  const [fallback, setFallback] = useState("");

  function setLink() {
    const prev = editor.getAttributes("link").href as string | undefined;
    const url = window.prompt("Link URL", prev ?? "https://");
    if (url === null) return;
    if (url === "") editor.chain().focus().unsetLink().run();
    else editor.chain().focus().setLink({ href: url }).run();
  }

  return (
    <div
      className="mb-1 flex flex-wrap items-center gap-0.5 rounded-lg border border-neutral-200 bg-white p-1 shadow-sm"
      onMouseDown={(e) => e.preventDefault()} // keep editor selection on toolbar click
    >
      <Btn active={editor.isActive("bold")} onClick={() => editor.chain().focus().toggleBold().run()}>
        <Bold size={15} />
      </Btn>
      <Btn active={editor.isActive("italic")} onClick={() => editor.chain().focus().toggleItalic().run()}>
        <Italic size={15} />
      </Btn>
      <Btn active={editor.isActive("underline")} onClick={() => editor.chain().focus().toggleUnderline().run()}>
        <UnderlineIcon size={15} />
      </Btn>
      <Btn active={editor.isActive("link")} onClick={setLink}>
        <Link2 size={15} />
      </Btn>

      <Divider />

      <Btn active={editor.isActive("bulletList")} onClick={() => editor.chain().focus().toggleBulletList().run()}>
        <List size={15} />
      </Btn>
      <Btn active={editor.isActive("orderedList")} onClick={() => editor.chain().focus().toggleOrderedList().run()}>
        <ListOrdered size={15} />
      </Btn>

      <Divider />

      <Btn active={editor.isActive({ textAlign: "left" })} onClick={() => editor.chain().focus().setTextAlign("left").run()}>
        <AlignLeft size={15} />
      </Btn>
      <Btn active={editor.isActive({ textAlign: "center" })} onClick={() => editor.chain().focus().setTextAlign("center").run()}>
        <AlignCenter size={15} />
      </Btn>
      <Btn active={editor.isActive({ textAlign: "right" })} onClick={() => editor.chain().focus().setTextAlign("right").run()}>
        <AlignRight size={15} />
      </Btn>

      <Divider />

      {/* font size */}
      <select
        className="h-7 rounded-md border border-neutral-200 bg-white px-1 text-xs text-neutral-600 focus:outline-none"
        value={(editor.getAttributes("textStyle").fontSize as string) || ""}
        onChange={(e) => {
          const v = e.target.value;
          if (v) editor.chain().focus().setMark("textStyle", { fontSize: v }).run();
          else editor.chain().focus().setMark("textStyle", { fontSize: null }).run();
        }}
      >
        <option value="">Size</option>
        {FONT_SIZES.map((s) => (
          <option key={s} value={s}>
            {s.replace("px", "")}
          </option>
        ))}
      </select>

      {/* color */}
      <div className="relative">
        <Btn onClick={() => setShowColor((v) => !v)}>
          <span
            className="h-3.5 w-3.5 rounded-sm border border-neutral-300"
            style={{ background: (editor.getAttributes("textStyle").color as string) || "#1f2937" }}
          />
        </Btn>
        {showColor && (
          <Popover onClose={() => setShowColor(false)}>
            <div className="grid grid-cols-6 gap-1.5">
              {BRAND_PALETTE.map((c) => (
                <button
                  key={c}
                  type="button"
                  className="h-6 w-6 rounded-md border border-neutral-200"
                  style={{ background: c }}
                  onClick={() => {
                    editor.chain().focus().setColor(c).run();
                    setShowColor(false);
                  }}
                />
              ))}
            </div>
          </Popover>
        )}
      </div>

      <Divider />

      {/* merge tags */}
      <div className="relative">
        <button
          type="button"
          onClick={() => setShowMerge((v) => !v)}
          className="flex h-7 items-center gap-1 rounded-md px-2 text-xs font-medium text-neutral-600 hover:bg-neutral-100"
        >
          <Braces size={14} />
          Merge tag
          <ChevronDown size={12} />
        </button>
        {showMerge && (
          <Popover onClose={() => setShowMerge(false)}>
            <div className="flex w-52 flex-col gap-1">
              <div className="px-1 pb-1">
                <label className="mb-1 block text-[10px] font-medium uppercase tracking-wide text-neutral-400">
                  Fallback value
                </label>
                <input
                  value={fallback}
                  onChange={(e) => setFallback(e.target.value)}
                  placeholder="e.g. there"
                  className="w-full rounded-md border border-neutral-200 px-2 py-1 text-xs focus:border-accent focus:outline-none"
                />
              </div>
              <div className="my-1 h-px bg-neutral-100" />
              {mergeTags.map((t) => (
                <button
                  key={t.token}
                  type="button"
                  className="flex items-center justify-between rounded-md px-2 py-1.5 text-left text-xs text-neutral-700 hover:bg-neutral-100"
                  onClick={() => {
                    const token = t.token.replace(/[{}]/g, "");
                    editor
                      .chain()
                      .focus()
                      .insertContent({ type: "mergeTag", attrs: { token, fallback: fallback.trim() } })
                      .run();
                    setShowMerge(false);
                  }}
                >
                  <span>{t.label}</span>
                  <span className="font-mono text-[10px] text-neutral-400">{t.token}</span>
                </button>
              ))}
            </div>
          </Popover>
        )}
      </div>
    </div>
  );
}

function Btn({
  children,
  active,
  onClick,
}: {
  children: React.ReactNode;
  active?: boolean;
  onClick: () => void;
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      className={`grid h-7 w-7 place-items-center rounded-md transition ${
        active ? "bg-accent-soft text-accent" : "text-neutral-600 hover:bg-neutral-100"
      }`}
    >
      {children}
    </button>
  );
}

function Divider() {
  return <span className="mx-0.5 h-5 w-px bg-neutral-200" />;
}

function Popover({ children, onClose }: { children: React.ReactNode; onClose: () => void }) {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    function onDoc(e: MouseEvent) {
      if (ref.current && !ref.current.contains(e.target as unknown as HTMLElement)) onClose();
    }
    document.addEventListener("mousedown", onDoc);
    return () => document.removeEventListener("mousedown", onDoc);
  }, [onClose]);
  return (
    <div
      ref={ref}
      className="absolute left-0 top-9 z-20 rounded-lg border border-neutral-200 bg-white p-2 shadow-lg"
    >
      {children}
    </div>
  );
}
