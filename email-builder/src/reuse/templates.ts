// Six starter templates, built from the real factories so they're valid
// EmailDocuments. Categories drive the gallery filter.

import {
  createSection,
  createBlock,
  defaultSettings,
  type EmailDocument,
  type Section,
  type Block,
  type TextBlock,
  type ButtonBlock,
  type DividerBlock,
  type ProductListBlock,
} from "../types";

export type TemplateCategory =
  | "Welcome"
  | "Newsletter"
  | "Promotional"
  | "Transactional";

export interface StarterTemplate {
  id: string;
  name: string;
  category: TemplateCategory;
  accent: string; // thumbnail tint
  build: () => EmailDocument;
}

function text(html: string, over: Partial<TextBlock["props"]> = {}): TextBlock {
  const b = createBlock("text") as TextBlock;
  b.props.html = html;
  Object.assign(b.props, over);
  return b;
}
function button(label: string, over: Partial<ButtonBlock["props"]> = {}): ButtonBlock {
  const b = createBlock("button") as ButtonBlock;
  b.props.text = label;
  Object.assign(b.props, over);
  return b;
}
function divider(): DividerBlock {
  return createBlock("divider") as DividerBlock;
}
function productRow(): ProductListBlock {
  return createBlock("productList") as ProductListBlock;
}
function section(blocks: Block[], over: Partial<Section> = {}): Section {
  const s = createSection([1]);
  s.columns[0].blocks = blocks;
  Object.assign(s, over);
  return s;
}
function doc(sections: Section[], over: Partial<EmailDocument["settings"]> = {}): EmailDocument {
  return { version: 1, settings: { ...defaultSettings(), ...over }, sections };
}

export const starterTemplates: StarterTemplate[] = [
  {
    id: "welcome",
    name: "Welcome",
    category: "Welcome",
    accent: "#ea580c",
    build: () =>
      doc([
        section([
          text('<h1 style="margin:0;font-size:28px;text-align:center">Welcome, {{first_name|there}} 👋</h1>', { align: "center" }),
          text('<p style="margin:0;text-align:center">We\'re so glad you joined. Here\'s what you can do next.</p>', { align: "center" }),
          button("Get started", { align: "center" }),
        ]),
      ]),
  },
  {
    id: "newsletter",
    name: "Newsletter",
    category: "Newsletter",
    accent: "#2563eb",
    build: () =>
      doc([
        section([text('<h1 style="margin:0;font-size:24px">This month at {{company|our shop}}</h1>')]),
        section([
          text('<h2 style="margin:0;font-size:18px">Story one</h2>'),
          text('<p style="margin:0">A short teaser for the first story, with a link to read more.</p>'),
          divider(),
          text('<h2 style="margin:0;font-size:18px">Story two</h2>'),
          text('<p style="margin:0">Another teaser. Keep it skimmable.</p>'),
        ]),
      ]),
  },
  {
    id: "sale",
    name: "Sale",
    category: "Promotional",
    accent: "#dc2626",
    build: () =>
      doc(
        [
          section([
            text('<h1 style="margin:0;font-size:32px;text-align:center;color:#ffffff">Up to 50% OFF</h1>', { align: "center", color: "#ffffff" }),
            text('<p style="margin:0;text-align:center;color:#ffffff">This weekend only. Don\'t miss it.</p>', { align: "center", color: "#ffffff" }),
            button("Shop the sale", { align: "center" }),
          ], { backgroundColor: "#dc2626", contentBackgroundColor: "#dc2626" }),
          section([productRow()]),
        ],
        { backgroundColor: "#111827" }
      ),
  },
  {
    id: "abandoned-cart",
    name: "Abandoned cart",
    category: "Transactional",
    accent: "#16a34a",
    build: () =>
      doc([
        section([
          text('<h1 style="margin:0;font-size:24px">You left something behind, {{first_name|there}}</h1>'),
          text('<p style="margin:0">Your cart is waiting. Complete your order before it sells out.</p>'),
          productRow(),
          button("Return to cart", { align: "center" }),
        ]),
      ]),
  },
  {
    id: "product-launch",
    name: "Product launch",
    category: "Promotional",
    accent: "#7c3aed",
    build: () =>
      doc([
        section([createBlock("image")]),
        section([
          text('<h1 style="margin:0;font-size:28px;text-align:center">Introducing something new</h1>', { align: "center" }),
          text('<p style="margin:0;text-align:center">The product you\'ve been waiting for is finally here.</p>', { align: "center" }),
          button("See what's new", { align: "center" }),
        ]),
      ]),
  },
  {
    id: "order-confirmation",
    name: "Order confirmation",
    category: "Transactional",
    accent: "#0891b2",
    build: () =>
      doc([
        section([
          text('<h1 style="margin:0;font-size:24px">Thanks for your order, {{first_name|there}}!</h1>'),
          text('<p style="margin:0">Order <strong>#{{order_number|00000}}</strong> is confirmed. We\'ll email you when it ships.</p>'),
          divider(),
          productRow(),
          button("View your order", { align: "center" }),
        ]),
      ]),
  },
];
