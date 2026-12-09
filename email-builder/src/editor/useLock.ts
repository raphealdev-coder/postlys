import { useEffect } from "react";
import { useEditorStore } from "../store";
import { acquireLock, heartbeatLock, releaseLock } from "../api/client";

const HEARTBEAT_MS = 30_000;

/** Soft-locking: acquire the edit lock on mount; if someone else holds it, flag
 *  it (the LockBanner offers take-over / view-only). Heartbeat while editing,
 *  release on unmount / tab close. No-op in standalone dev (no backend). */
export function useLock() {
  useEffect(() => {
    const emailId = useEditorStore.getState().emailId;
    if (emailId == null) return;
    const store = useEditorStore.getState();
    let timer: ReturnType<typeof setInterval> | undefined;

    acquireLock(emailId)
      .then((lock) => {
        if (lock.isYou) {
          store.setLock(false, "");
        } else if (lock.heldBy) {
          store.setLock(true, lock.heldBy);
          store.setViewOnly(true); // default to safe view-only until they take over
        }
      })
      .catch(() => {}); // no backend → stay editable

    timer = setInterval(() => {
      if (!useEditorStore.getState().viewOnly) heartbeatLock(emailId).catch(() => {});
    }, HEARTBEAT_MS);

    const onUnload = () => releaseLock(emailId);
    window.addEventListener("beforeunload", onUnload);
    return () => {
      clearInterval(timer);
      window.removeEventListener("beforeunload", onUnload);
      void releaseLock(emailId);
    };
  }, []);
}
