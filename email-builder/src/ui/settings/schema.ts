// =============================================================================
// Per-block settings schema.
//
// The right panel is a pure function of these descriptors — it never hard-codes
// a form for a block type. Adding a new block type's settings means adding one
// entry here, not writing React. `path` is a dot-path into the block's props
// (one level of nesting supported, e.g. "border.radius").
// =============================================================================

import type { BlockType } from "../../types";

export type Control =
  | { kind: "text"; path: string; label: string; placeholder?: string }
  | { kind: "url"; path: string; label: string }
  | { kind: "number"; path: string; label: string; min?: number; max?: number; step?: number; suffix?: string }
  | { kind: "slider"; path: string; label: string; min: number; max: number; step?: number; suffix?: string }
  | { kind: "color"; path: string; label: string }
  | { kind: "select"; path: string; label: string; options: { value: string; label: string }[] }
  | { kind: "align"; path: string; label: string }
  | { kind: "toggle"; path: string; label: string }
  | { kind: "padding"; path: string; label: string }
  | { kind: "image"; path: string; label: string }
  | { kind: "code"; path: string; label: string };

export interface Group {
  title: string;
  controls: Control[];
}
export interface BlockSchema {
  groups: Group[];
}

const spacingGroup = (path = "padding", title = "Spacing"): Group => ({
  title,
  controls: [{ kind: "padding", path, label: "Padding" }],
});

export const blockSchemas: Record<BlockType, BlockSchema> = {
  text: {
    groups: [
      {
        title: "Typography",
        controls: [
          { kind: "number", path: "fontSize", label: "Base font size", min: 10, max: 48, suffix: "px" },
          { kind: "color", path: "color", label: "Text color" },
          { kind: "slider", path: "lineHeight", label: "Line height", min: 1, max: 2.4, step: 0.1 },
        ],
      },
      spacingGroup(),
    ],
  },

  image: {
    groups: [
      {
        title: "Image",
        controls: [
          { kind: "image", path: "src", label: "Source" },
          { kind: "text", path: "alt", label: "Alt text", placeholder: "Describe the image" },
          { kind: "url", path: "href", label: "Link to" },
          { kind: "image", path: "darkSrc", label: "Dark-mode image (optional)" },
        ],
      },
      {
        title: "Layout",
        controls: [
          { kind: "slider", path: "width", label: "Width", min: 10, max: 100, suffix: "%" },
          { kind: "align", path: "align", label: "Alignment" },
          { kind: "number", path: "borderRadius", label: "Corner radius", min: 0, max: 48, suffix: "px" },
        ],
      },
      spacingGroup(),
    ],
  },

  button: {
    groups: [
      {
        title: "Content",
        controls: [
          { kind: "text", path: "text", label: "Label" },
          { kind: "url", path: "href", label: "URL" },
        ],
      },
      {
        title: "Style",
        controls: [
          { kind: "color", path: "backgroundColor", label: "Background" },
          { kind: "color", path: "textColor", label: "Text color" },
          { kind: "number", path: "fontSize", label: "Font size", min: 10, max: 32, suffix: "px" },
          { kind: "number", path: "border.radius", label: "Corner radius", min: 0, max: 48, suffix: "px" },
          { kind: "toggle", path: "fullWidth", label: "Full width" },
          { kind: "align", path: "align", label: "Alignment" },
        ],
      },
      {
        title: "Link tracking",
        controls: [
          { kind: "text", path: "utmOverride", label: "UTM override", placeholder: 'blank = campaign, "off", or a=b&c=d' },
        ],
      },
      { title: "Button padding", controls: [{ kind: "padding", path: "innerPadding", label: "Inner padding" }] },
      spacingGroup("padding", "Block spacing"),
    ],
  },

  divider: {
    groups: [
      {
        title: "Style",
        controls: [
          { kind: "color", path: "color", label: "Color" },
          { kind: "number", path: "thickness", label: "Thickness", min: 1, max: 12, suffix: "px" },
          {
            kind: "select",
            path: "style",
            label: "Line style",
            options: [
              { value: "solid", label: "Solid" },
              { value: "dashed", label: "Dashed" },
              { value: "dotted", label: "Dotted" },
            ],
          },
          { kind: "slider", path: "width", label: "Width", min: 10, max: 100, suffix: "%" },
        ],
      },
      spacingGroup(),
    ],
  },

  spacer: {
    groups: [
      { title: "Spacer", controls: [{ kind: "slider", path: "height", label: "Height", min: 4, max: 120, suffix: "px" }] },
    ],
  },

  social: {
    groups: [
      {
        title: "Icons",
        controls: [
          { kind: "number", path: "iconSize", label: "Icon size", min: 16, max: 48, suffix: "px" },
          { kind: "number", path: "gap", label: "Gap", min: 0, max: 40, suffix: "px" },
          { kind: "align", path: "align", label: "Alignment" },
          {
            kind: "select",
            path: "theme",
            label: "Theme",
            options: [
              { value: "color", label: "Color" },
              { value: "dark", label: "Dark" },
              { value: "light", label: "Light" },
            ],
          },
        ],
      },
      spacingGroup(),
    ],
  },

  product: {
    groups: [
      {
        title: "Content",
        controls: [
          { kind: "text", path: "title", label: "Title" },
          { kind: "text", path: "price", label: "Price" },
          { kind: "url", path: "href", label: "Link" },
          { kind: "text", path: "buttonText", label: "Button label" },
        ],
      },
      { title: "Layout", controls: [{ kind: "align", path: "align", label: "Alignment" }] },
      spacingGroup(),
    ],
  },

  productList: {
    groups: [
      {
        title: "Source",
        controls: [
          {
            kind: "select",
            path: "source",
            label: "Pick products by",
            options: [
              { value: "collection", label: "Collection" },
              { value: "ids", label: "Specific products" },
            ],
          },
          { kind: "text", path: "collectionId", label: "Collection ID", placeholder: "e.g. new-arrivals" },
          { kind: "text", path: "productIds", label: "Product IDs", placeholder: "comma-separated, e.g. p1,p2" },
        ],
      },
      {
        title: "Layout",
        controls: [
          { kind: "number", path: "columns", label: "Per row", min: 1, max: 4 },
          { kind: "toggle", path: "showPrice", label: "Show price" },
          { kind: "toggle", path: "showButton", label: "Show button" },
          { kind: "text", path: "buttonText", label: "Button label" },
        ],
      },
      spacingGroup(),
    ],
  },

  html: {
    groups: [
      { title: "Custom HTML", controls: [{ kind: "code", path: "html", label: "HTML" }] },
      spacingGroup(),
    ],
  },
};
