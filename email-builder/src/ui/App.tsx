import { TopBar } from "./TopBar";
import { LeftPanel } from "./LeftPanel";
import { Canvas } from "./Canvas";
import { RightPanel } from "./RightPanel";
import { FloatingToolbar } from "./FloatingToolbar";
import { DndProvider } from "../dnd/DndProvider";
import { useKeyboard } from "../editor/useKeyboard";
import { useAutosave } from "../editor/useAutosave";
import { useUnloadWarning } from "../editor/useUnloadWarning";

export function App() {
  useKeyboard();
  useAutosave();
  useUnloadWarning();
  return (
    <DndProvider>
      <div className="flex h-full flex-col bg-neutral-100 text-neutral-800">
        <TopBar />
        <div className="flex min-h-0 flex-1">
          <LeftPanel />
          <Canvas />
          <RightPanel />
        </div>
      </div>
      <FloatingToolbar />
    </DndProvider>
  );
}
