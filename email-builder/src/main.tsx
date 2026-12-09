import React from "react";
import { createRoot } from "react-dom/client";
import "./index.css";
import { App } from "./ui/App";
import { useEditorStore } from "./store";
import { sampleDocument, defaultMergeTags } from "./sample";
import { loadEmail, getBrandKit, listSavedBlocks, listAssets } from "./api/client";

// The Razor host page provides the email id + merge tags on window; falls back
// to a ?id= query param, and finally to the sample doc for standalone dev.
interface HostConfig {
  emailId?: number;
  mergeTags?: { token: string; label: string }[];
}
declare global {
  interface Window {
    __POSTLYS_EDITOR__?: HostConfig;
  }
}

function resolveEmailId(): number | null {
  const fromHost = window.__POSTLYS_EDITOR__?.emailId;
  if (typeof fromHost === "number") return fromHost;
  const q = new URLSearchParams(location.search).get("id");
  const n = q ? Number(q) : NaN;
  return Number.isFinite(n) ? n : null;
}

async function boot() {
  const store = useEditorStore.getState();
  const mergeTags = window.__POSTLYS_EDITOR__?.mergeTags ?? defaultMergeTags();
  const id = resolveEmailId();

  // best-effort tenant reuse data (brand kit + saved blocks); ignored in dev
  void getBrandKit().then((kit) => store.setBrandKit(kit)).catch(() => {});
  void listSavedBlocks()
    .then((items) =>
      store.setSavedBlocks(items.map((i) => ({ id: String(i.id), name: i.name, kind: i.kind, json: i.json })))
    )
    .catch(() => {});
  void listAssets()
    .then((items) => store.setAssets(items.map((a) => ({ ...a, id: String(a.id) }))))
    .catch(() => {});

  if (id != null) {
    try {
      const email = await loadEmail(id);
      store.hydrate({
        id: email.id,
        name: email.name,
        subject: email.subject,
        version: email.version,
        design: email.design,
        preheader: email.preheader,
        mergeTags,
        lastEditedBy: email.lastEditedBy,
        lastEditedAt: email.lastEditedAt,
      });
    } catch {
      // couldn't load — fall back to a blank doc so the editor still opens
      store.load(sampleDocument(), mergeTags);
    }
  } else {
    store.load(sampleDocument(), mergeTags);
  }

  createRoot(document.getElementById("root")!).render(
    <React.StrictMode>
      <App />
    </React.StrictMode>
  );
}

void boot();
