import React from "react";
import { createRoot } from "react-dom/client";
import "./index.css";
import { App } from "./ui/App";
import { useEditorStore } from "./store";
import { sampleDocument, defaultMergeTags } from "./sample";

// Seed the store before first render. In production this becomes
// load(JSON.parse(designJson), mergeTagsFromBackend).
useEditorStore.getState().load(sampleDocument(), defaultMergeTags());

createRoot(document.getElementById("root")!).render(
  <React.StrictMode>
    <App />
  </React.StrictMode>
);
