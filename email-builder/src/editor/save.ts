// Save orchestration shared by the Save button and autosave.
import { useEditorStore } from "../store";
import { renderEmail } from "../render/renderEmail";
import { saveEmail, loadEmail, AuthError, ConcurrencyError } from "../api/client";

let inFlight = false;

/** Persist the current design + rendered HTML. No-op in standalone/sample mode
 *  (no emailId). Updates saveStatus and the version on success. */
export async function saveNow(kind: "manual" | "auto" = "manual"): Promise<void> {
  const s = useEditorStore.getState();
  if (s.emailId == null || inFlight || s.viewOnly) return;
  inFlight = true;
  s.setSaveStatus("saving");
  try {
    const html = renderEmail(s.doc);
    const res = await saveEmail(
      s.emailId,
      {
        name: s.name,
        subject: s.subject,
        preheader: s.doc.settings.preheader,
        design: s.doc,
        html,
        version: s.version,
      },
      kind
    );
    useEditorStore.getState().markSavedAt(res.version);
  } catch (e) {
    const set = useEditorStore.getState().setSaveStatus;
    if (e instanceof AuthError) set("error", "Session expired — please sign in again.");
    else if (e instanceof ConcurrencyError) set("error", e.message);
    else set("error", e instanceof Error ? e.message : "Couldn't save.");
  } finally {
    inFlight = false;
  }
}

/** Reload from the server, discarding local changes (used after a 409 conflict). */
export async function reloadFromServer(): Promise<void> {
  const { emailId, hydrate, setSaveStatus } = useEditorStore.getState();
  if (emailId == null) return;
  setSaveStatus("saving");
  try {
    const email = await loadEmail(emailId);
    hydrate({
      id: email.id,
      name: email.name,
      subject: email.subject,
      version: email.version,
      design: email.design,
      preheader: email.preheader,
    });
  } catch (e) {
    setSaveStatus("error", e instanceof Error ? e.message : "Reload failed.");
  }
}
