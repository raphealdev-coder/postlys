import { TopBar } from "./TopBar";
import { LeftPanel } from "./LeftPanel";
import { Canvas } from "./Canvas";
import { RightPanel } from "./RightPanel";
import { FloatingToolbar } from "./FloatingToolbar";
import { LockBanner } from "./LockBanner";
import { DndProvider } from "../dnd/DndProvider";
import { useKeyboard } from "../editor/useKeyboard";
import { useAutosave } from "../editor/useAutosave";
import { useUnloadWarning } from "../editor/useUnloadWarning";
import { useLock } from "../editor/useLock";
import { useEditorStore } from "../store";

export function App() {
  useKeyboard();
  useAutosave();
  useUnloadWarning();
  useLock();
  const viewOnly = useEditorStore((s) => s.viewOnly);

  return (
    <DndProvider>
      <div className="flex h-full flex-col bg-neutral-100 text-neutral-800">
        <TopBar />
        <LockBanner />
        <div className="flex min-h-0 flex-1">
          <LeftPanel />
          {/* view-only: canvas is non-interactive (no selection/drag/edits) */}
          <div className={`flex min-w-0 flex-1 ${viewOnly ? "pointer-events-none select-none" : ""}`}>
            <Canvas />
          </div>
          <RightPanel />
        </div>
      </div>
      {!viewOnly && <FloatingToolbar />}
    </DndProvider>
  );
}
