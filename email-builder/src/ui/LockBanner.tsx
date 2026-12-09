import { Lock } from "lucide-react";
import { useEditorStore } from "../store";
import { acquireLock } from "../api/client";

/** Shown when another user holds the edit lock. Lets the user take over
 *  (grab the lock) or keep viewing read-only. */
export function LockBanner() {
  const lockedByOther = useEditorStore((s) => s.lockedByOther);
  const ownerName = useEditorStore((s) => s.lockOwnerName);
  const viewOnly = useEditorStore((s) => s.viewOnly);
  const emailId = useEditorStore((s) => s.emailId);
  const setLock = useEditorStore((s) => s.setLock);
  const setViewOnly = useEditorStore((s) => s.setViewOnly);

  if (!lockedByOther && !viewOnly) return null;

  async function takeOver() {
    if (emailId == null) {
      setLock(false, "");
      setViewOnly(false);
      return;
    }
    try {
      await acquireLock(emailId, true); // force
    } catch {
      /* ignore in dev */
    }
    setLock(false, "");
    setViewOnly(false);
  }

  return (
    <div className="flex flex-none items-center justify-between gap-3 border-b border-amber-200 bg-amber-50 px-4 py-2 text-sm text-amber-800">
      <span className="flex items-center gap-2">
        <Lock size={15} />
        {lockedByOther ? (
          <>
            <strong>{ownerName || "Someone"}</strong> is editing this email. You're in view-only mode.
          </>
        ) : (
          <>You're viewing this email in read-only mode.</>
        )}
      </span>
      <div className="flex items-center gap-2">
        <button
          type="button"
          onClick={takeOver}
          className="rounded-lg bg-amber-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-amber-700"
        >
          Take over editing
        </button>
        <button
          type="button"
          onClick={() => setViewOnly(true)}
          className="rounded-lg border border-amber-300 px-3 py-1.5 text-xs font-medium text-amber-700 hover:bg-amber-100"
        >
          View only
        </button>
      </div>
    </div>
  );
}
