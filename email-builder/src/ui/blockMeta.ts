import {
  Type,
  Image as ImageIcon,
  MousePointerClick,
  Minus,
  MoveVertical,
  Share2,
  ShoppingBag,
  LayoutGrid,
  Code2,
  Columns2,
  type LucideIcon,
} from "lucide-react";
import type { BlockType } from "../types";

export interface PaletteItem {
  key: BlockType | "columns";
  label: string;
  icon: LucideIcon;
}

// Left-panel palette. "columns" is a layout action (adds a 2-col section),
// not a block type — handled separately when wired up.
export const paletteItems: PaletteItem[] = [
  { key: "text", label: "Text", icon: Type },
  { key: "image", label: "Image", icon: ImageIcon },
  { key: "button", label: "Button", icon: MousePointerClick },
  { key: "divider", label: "Divider", icon: Minus },
  { key: "spacer", label: "Spacer", icon: MoveVertical },
  { key: "social", label: "Social", icon: Share2 },
  { key: "product", label: "Product", icon: ShoppingBag },
  { key: "productList", label: "Products", icon: LayoutGrid },
  { key: "html", label: "HTML", icon: Code2 },
  { key: "columns", label: "Columns", icon: Columns2 },
];

export const blockLabels: Record<BlockType, string> = {
  text: "Text",
  image: "Image",
  button: "Button",
  divider: "Divider",
  spacer: "Spacer",
  social: "Social",
  product: "Product",
  productList: "Products",
  html: "Custom HTML",
};
