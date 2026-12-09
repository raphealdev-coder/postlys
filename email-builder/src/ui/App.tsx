import { TopBar } from "./TopBar";
import { LeftPanel } from "./LeftPanel";
import { Canvas } from "./Canvas";
import { RightPanel } from "./RightPanel";

export function App() {
  return (
    <div className="flex h-full flex-col bg-neutral-100 text-neutral-800">
      <TopBar />
      <div className="flex min-h-0 flex-1">
        <LeftPanel />
        <Canvas />
        <RightPanel />
      </div>
    </div>
  );
}
