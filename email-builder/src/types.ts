// =============================================================================
// Email document schema  —  the single source of truth.
//
// The whole email is ONE JSON object (`EmailDocument`). The canvas renders from
// it, and a separate serializer turns it into email-safe table HTML. This file
// defines nothing visual — only the shape of the data and the factories that
// build well-formed defaults.
//
// Design notes:
//  - Blocks are a DISCRIMINATED UNION on `type`. Adding a new block = add a
//    props interface + a union member + a factory. Nothing else in the store or
//    serializer has to change its shape; they switch on `type`.
//  - Structure is section > column > block, matching how email HTML actually
//    lays out (outer <table> rows = sections, inner cells = columns).
//  - Every node carries a stable `id` so selection, drag targets, and history
//    can reference nodes without relying on array position.
//  - `version` lets us migrate old DesignJson rows forward safely.
// =============================================================================

// ---- primitives -------------------------------------------------------------

export type Id = string;
export type Alignment = "left" | "center" | "right";

// ---- personalization: per-block visibility rules ---------------------------

export type VisibilityOp = "eq" | "neq" | "contains" | "isset";

/** Show a block only when this condition holds for the contact. `field` is a
 *  contact property name or the special "segment". Serialized to a Liquid
 *  {% if %} marker the backend (Fluid) evaluates at send time. */
export interface VisibilityRule {
  field: string;
  op: VisibilityOp;
  value: string; // ignored for "isset"
}

// ---- responsive: per-block mobile overrides --------------------------------

/** Values that can differ on mobile. Unset fields fall back to the desktop prop. */
export interface MobileOverrides {
  padding?: Spacing;
  fontSize?: number;
  align?: Alignment;
}

/** Per-side spacing in px. Serializer maps this to cellpadding / padding. */
export interface Spacing {
  top: number;
  right: number;
  bottom: number;
  left: number;
}

export interface Border {
  width: number; // px
  style: "none" | "solid" | "dashed" | "dotted";
  color: string; // hex
  radius: number; // px
}

// ---- block props ------------------------------------------------------------
// One interface per block type. Keep these flat and serializable (no functions,
// no class instances) — the whole thing round-trips through JSON.

export interface TextProps {
  html: string; // rich text; may contain {{merge}} tags
  align: Alignment;
  color: string;
  fontFamily: string;
  fontSize: number; // px
  lineHeight: number; // multiplier, e.g. 1.5
  padding: Spacing;
}

export interface ImageProps {
  src: string;
  alt: string;
  href: string; // "" = not linked
  darkSrc: string; // optional alternate image shown in dark mode; "" = none
  width: number; // percent of column, 1–100
  align: Alignment;
  borderRadius: number; // px
  padding: Spacing;
}

export interface ButtonProps {
  text: string;
  href: string;
  align: Alignment;
  backgroundColor: string;
  textColor: string;
  fontFamily: string;
  fontSize: number;
  fontWeight: number;
  innerPadding: Spacing; // padding *inside* the button
  padding: Spacing; // padding *around* the button
  border: Border;
  fullWidth: boolean;
  /** Per-link UTM override: "" = use campaign UTM, "off" = no tracking, or a
   *  literal query string (without ?) to append instead. */
  utmOverride: string;
}

export interface DividerProps {
  color: string;
  thickness: number; // px
  style: "solid" | "dashed" | "dotted";
  width: number; // percent 1–100
  padding: Spacing;
}

export interface SpacerProps {
  height: number; // px
}

export type SocialNetwork =
  | "facebook"
  | "instagram"
  | "x"
  | "linkedin"
  | "youtube"
  | "tiktok"
  | "whatsapp";

export interface SocialLink {
  network: SocialNetwork;
  url: string;
}

export interface SocialProps {
  links: SocialLink[];
  iconSize: number; // px
  gap: number; // px between icons
  align: Alignment;
  theme: "color" | "dark" | "light";
  padding: Spacing;
}

export interface ProductProps {
  productId: string; // reference to catalog item; "" for manual
  imageUrl: string;
  title: string;
  price: string; // display string, e.g. "₦12,000"
  href: string;
  buttonText: string;
  align: Alignment;
  padding: Spacing;
}

export interface ProductListProps {
  source: "collection" | "ids";
  collectionId: string; // when source === "collection"
  productIds: string; // comma-separated ids when source === "ids"
  columns: number; // 1–4 products per row
  showPrice: boolean;
  showButton: boolean;
  buttonText: string;
  align: Alignment;
  padding: Spacing;
}

export interface HtmlProps {
  html: string; // raw custom HTML (sanitized on save)
  padding: Spacing;
}

// ---- block union ------------------------------------------------------------

interface BlockBase<TType extends string, TProps> {
  id: Id;
  type: TType;
  props: TProps;
  /** Optional conditional-display rule (personalization). */
  visibility?: VisibilityRule;
  /** Responsive visibility. */
  hideMobile?: boolean;
  hideDesktop?: boolean;
  /** Per-field mobile overrides (padding / font size / alignment). */
  mobile?: MobileOverrides;
}

export type TextBlock = BlockBase<"text", TextProps>;
export type ImageBlock = BlockBase<"image", ImageProps>;
export type ButtonBlock = BlockBase<"button", ButtonProps>;
export type DividerBlock = BlockBase<"divider", DividerProps>;
export type SpacerBlock = BlockBase<"spacer", SpacerProps>;
export type SocialBlock = BlockBase<"social", SocialProps>;
export type ProductBlock = BlockBase<"product", ProductProps>;
export type ProductListBlock = BlockBase<"productList", ProductListProps>;
export type HtmlBlock = BlockBase<"html", HtmlProps>;

export type Block =
  | TextBlock
  | ImageBlock
  | ButtonBlock
  | DividerBlock
  | SpacerBlock
  | SocialBlock
  | ProductBlock
  | ProductListBlock
  | HtmlBlock;

export type BlockType = Block["type"];

/** Props type for a given block type, e.g. PropsOf<"button"> === ButtonProps. */
export type PropsOf<T extends BlockType> = Extract<Block, { type: T }>["props"];

// ---- structure --------------------------------------------------------------

export interface Column {
  id: Id;
  /** flex weight; columns in a section share total weight. [1,1]=50/50, [2,1]=66/33 */
  weight: number;
  blocks: Block[];
  backgroundColor: string; // "" = transparent
  verticalAlign: "top" | "middle" | "bottom";
  padding: Spacing;
}

export interface Section {
  id: Id;
  columns: Column[];
  backgroundColor: string; // full-bleed outer background
  contentBackgroundColor: string; // inner 600px container background
  padding: Spacing; // around the inner content
  stackOnMobile: boolean; // columns stack vertically under the mobile breakpoint
  reverseStackMobile?: boolean; // reverse column order when stacked on mobile
  darkBackground?: string; // content background in dark mode ("" = inherit)
  darkText?: string; // text color in dark mode ("" = inherit)
}

export interface UtmSettings {
  enabled: boolean;
  source: string;
  medium: string;
  campaign: string;
}

export interface EmailSettings {
  contentWidth: number; // px, default 600
  backgroundColor: string; // page/body background
  fontFamily: string; // default font stack
  textColor: string;
  linkColor: string;
  preheader: string; // hidden inbox preview text
  utm?: UtmSettings; // auto-append UTM params to links
}

export interface EmailDocument {
  version: 1; // bump + migrate when the shape changes
  settings: EmailSettings;
  sections: Section[];
}

// ---- ids --------------------------------------------------------------------

export function genId(): Id {
  try {
    if (typeof crypto !== "undefined" && "randomUUID" in crypto) {
      return crypto.randomUUID().slice(0, 8);
    }
  } catch {
    /* fall through */
  }
  return Math.random().toString(36).slice(2, 10);
}

// ---- factories --------------------------------------------------------------
// Centralizing defaults here is what makes "adding a block" a one-file change.
// The store and the block palette both call createBlock(type).

const pad = (top = 10, right = 24, bottom = 10, left = 24): Spacing => ({
  top,
  right,
  bottom,
  left,
});

const DEFAULT_FONT = "Arial, Helvetica, sans-serif";

type BlockFactories = { [K in BlockType]: () => Extract<Block, { type: K }> };

export const blockFactories: BlockFactories = {
  text: () => ({
    id: genId(),
    type: "text",
    props: {
      html: "<p>Write something your readers will care about&hellip;</p>",
      align: "left",
      color: "#1f2937",
      fontFamily: DEFAULT_FONT,
      fontSize: 16,
      lineHeight: 1.5,
      padding: pad(),
    },
  }),
  image: () => ({
    id: genId(),
    type: "image",
    props: {
      src: "",
      alt: "",
      href: "",
      darkSrc: "",
      width: 100,
      align: "center",
      borderRadius: 0,
      padding: pad(),
    },
  }),
  button: () => ({
    id: genId(),
    type: "button",
    props: {
      text: "Shop now",
      href: "https://",
      align: "center",
      backgroundColor: "#ea580c",
      textColor: "#ffffff",
      fontFamily: DEFAULT_FONT,
      fontSize: 16,
      fontWeight: 600,
      innerPadding: pad(12, 28, 12, 28),
      padding: pad(16, 24, 16, 24),
      border: { width: 0, style: "none", color: "#000000", radius: 6 },
      fullWidth: false,
      utmOverride: "",
    },
  }),
  divider: () => ({
    id: genId(),
    type: "divider",
    props: {
      color: "#e5e7eb",
      thickness: 1,
      style: "solid",
      width: 100,
      padding: pad(8, 24, 8, 24),
    },
  }),
  spacer: () => ({
    id: genId(),
    type: "spacer",
    props: { height: 24 },
  }),
  social: () => ({
    id: genId(),
    type: "social",
    props: {
      links: [
        { network: "instagram", url: "https://" },
        { network: "facebook", url: "https://" },
        { network: "x", url: "https://" },
      ],
      iconSize: 28,
      gap: 12,
      align: "center",
      theme: "dark",
      padding: pad(16, 24, 16, 24),
    },
  }),
  product: () => ({
    id: genId(),
    type: "product",
    props: {
      productId: "",
      imageUrl: "",
      title: "Product name",
      price: "",
      href: "https://",
      buttonText: "View",
      align: "center",
      padding: pad(),
    },
  }),
  productList: () => ({
    id: genId(),
    type: "productList",
    props: {
      source: "collection",
      collectionId: "",
      productIds: "",
      columns: 3,
      showPrice: true,
      showButton: true,
      buttonText: "Shop",
      align: "center",
      padding: pad(16, 12, 16, 12),
    },
  }),
  html: () => ({
    id: genId(),
    type: "html",
    props: {
      html: "<!-- Your HTML here -->\n<p style=\"font-family:Arial,sans-serif\">Custom HTML block</p>",
      padding: pad(),
    },
  }),
};

export function createBlock(type: BlockType): Block {
  return blockFactories[type]();
}

export function createColumn(weight = 1): Column {
  return {
    id: genId(),
    weight,
    blocks: [],
    backgroundColor: "",
    verticalAlign: "top",
    padding: pad(0, 0, 0, 0),
  };
}

/** Create a section with N columns from a weight array. [1] = single, [1,1] = split. */
export function createSection(weights: number[] = [1]): Section {
  return {
    id: genId(),
    columns: weights.map((w) => createColumn(w)),
    backgroundColor: "",
    contentBackgroundColor: "#ffffff",
    padding: pad(16, 0, 16, 0),
    stackOnMobile: true,
    reverseStackMobile: false,
    darkBackground: "",
    darkText: "",
  };
}

export function defaultSettings(): EmailSettings {
  return {
    contentWidth: 600,
    backgroundColor: "#f3f4f6",
    fontFamily: DEFAULT_FONT,
    textColor: "#1f2937",
    linkColor: "#ea580c",
    preheader: "",
    utm: { enabled: false, source: "", medium: "email", campaign: "" },
  };
}

/** A blank-but-valid document: one single-column section with a text block. */
export function emptyDocument(): EmailDocument {
  const section = createSection([1]);
  section.columns[0].blocks.push(createBlock("text"));
  return { version: 1, settings: defaultSettings(), sections: [section] };
}
