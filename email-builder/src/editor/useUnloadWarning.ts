import { useEffect } from "react";
import { useEditorStore } from "../store";

/** Warn before leaving the tab while there are unsaved changes. */
export function useUnloadWarning() {
  useEffect(() => {
    function handler(e: BeforeUnloadEvent) {
      const s = useEditorStore.getState();
      if (s.emailId != null && s.dirty) {
        e.preventDefault();
        e.returnValue = ""; // required for Chrome to show the native prompt
      }
    }
    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, []);
}
