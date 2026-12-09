import { useEffect } from "react";
import { useEditorStore } from "../store";

/** Global keyboard shortcuts. Mounted once at the app root.
 *  - Ctrl/Cmd+Z undo, Ctrl/Cmd+Shift+Z (or Ctrl+Y) redo — but only when not
 *    typing, so Tiptap/native text undo keeps working inside editable fields.
 *  - Delete/Backspace removes the selected block.
 *  - Escape deselects. */
export function useKeyboard() {
  useEffect(() => {
    function isTyping(el: EventTarget | null): boolean {
      const node = el as HTMLElement | null;
      if (!node) return false;
      return (
        node.isContentEditable ||
        ["INPUT", "TEXTAREA", "SELECT"].includes(node.tagName)
      );
    }

    function onKey(e: KeyboardEvent) {
      const s = useEditorStore.getState();
      const typing = isTyping(e.target);
      const mod = e.metaKey || e.ctrlKey;

      if (mod && e.key.toLowerCase() === "z") {
        if (typing) return; // let the text editor handle its own undo
        e.preventDefault();
        if (e.shiftKey) s.redo();
        else s.undo();
        return;
      }
      if (mod && e.key.toLowerCase() === "y") {
        if (typing) return;
        e.preventDefault();
        s.redo();
        return;
      }

      if (typing) return;

      // keyboard block reordering: Alt+ArrowUp / Alt+ArrowDown
      if (e.altKey && (e.key === "ArrowUp" || e.key === "ArrowDown")) {
        if (s.selection.kind === "block") {
          e.preventDefault();
          if (e.key === "ArrowUp") s.moveBlockUp(s.selection.id);
          else s.moveBlockDown(s.selection.id);
        }
        return;
      }

      if (e.key === "Delete" || e.key === "Backspace") {
        if (s.selection.kind === "block") {
          e.preventDefault();
          s.deleteBlock(s.selection.id);
          s.clearSelection();
        }
      } else if (e.key === "Escape") {
        s.clearSelection();
      }
    }

    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);
}
