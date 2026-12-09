import { GripVertical } from "lucide-react";
import { paletteItems, blockLabels } from "../ui/blockMeta";
import type { ActiveDrag } from "./dragTypes";

/** The chip that follows the cursor while dragging. */
export function DragOverlayCard({ active }: { active: ActiveDrag }) {
  if (active.kind === "palette") {
    const item = paletteItems.find((p) => p.key === active.paletteKey);
    const Icon = item?.icon;
    return (
      <div className="pointer-events-none flex items-center gap-2 rounded-xl border border-accent/40 bg-white px-4 py-3 text-accent shadow-lg">
        {Icon && <Icon size={18} strokeWidth={1.75} />}
        <span className="text-xs font-semibold">{active.label}</span>
      </div>
    );
  }
  return (
    <div className="pointer-events-none flex items-center gap-2 rounded-lg border border-blue-300 bg-white px-3 py-2 text-blue-600 shadow-lg">
      <GripVertical size={16} />
      <span className="text-xs font-semibold">{blockLabels[active.blockType]}</span>
    </div>
  );
}
