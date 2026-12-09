import { useEffect } from "react";
import { useEditorStore } from "../store";
import { saveNow } from "./save";

/** Autosave: fires `delay` ms after the last change. Resets the timer on every
 *  edit, so a burst of typing results in one save. Disabled in sample mode. */
export function useAutosave(delay = 2000) {
  useEffect(() => {
    let timer: ReturnType<typeof setTimeout> | undefined;
    const unsub = useEditorStore.subscribe((state, prev) => {
      if (state.emailId == null) return;
      const edited =
        state.doc !== prev.doc ||
        state.name !== prev.name ||
        state.subject !== prev.subject;
      if (edited && state.dirty) {
        clearTimeout(timer);
        timer = setTimeout(() => void saveNow("auto"), delay);
      }
    });
    return () => {
      clearTimeout(timer);
      unsub();
    };
  }, [delay]);
}
