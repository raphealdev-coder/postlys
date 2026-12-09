// 10 sample documents for renderer snapshot tests. The first 6 are the starter
// templates; the last 4 exercise dark mode, personalization, responsive, and UTM.

import {
  createSection,
  createBlock,
  defaultSettings,
  type EmailDocument,
  type Section,
  type Block,
  type TextBlock,
  type ButtonBlock,
  type ImageBlock,
} from "../types";
import { starterTemplates } from "../reuse/templates";

function text(html: string): TextBlock {
  const b = createBlock("text") as TextBlock;
  b.props.html = html;
  return b;
}
function section(blocks: Block[], over: Partial<Section> = {}): Section {
  const s = createSection([1]);
  s.columns[0].blocks = blocks;
  Object.assign(s, over);
  return s;
}

function darkDoc(): EmailDocument {
  const logo = createBlock("image") as ImageBlock;
  logo.props.src = "https://cdn.example.com/logo-light.png";
  logo.props.darkSrc = "https://cdn.example.com/logo-dark.png";
  return {
    version: 1,
    settings: defaultSettings(),
    sections: [
      section([logo, text("<p>Readable in light and dark.</p>")], {
        darkBackground: "#0b1220",
        darkText: "#e5e7eb",
      }),
    ],
  };
}

function personalizationDoc(): EmailDocument {
  const vip = text("<p>Exclusive VIP perk inside 🎁</p>");
  vip.visibility = { field: "segment", op: "eq", value: "vip" };
  return {
    version: 1,
    settings: defaultSettings(),
    sections: [
      section([
        text('<p>Hi <span data-merge-tag="first_name" data-fallback="there" class="merge-chip">{{first_name|there}}</span>!</p>'),
        vip,
      ]),
    ],
  };
}

function responsiveDoc(): EmailDocument {
  const hero = text("<h1>Big on desktop</h1>");
  hero.mobile = { fontSize: 20, align: "center", padding: { top: 8, right: 12, bottom: 8, left: 12 } };
  const deskOnly = text("<p>Desktop only</p>");
  deskOnly.hideMobile = true;
  const mobileOnly = text("<p>Mobile only</p>");
  mobileOnly.hideDesktop = true;
  return {
    version: 1,
    settings: defaultSettings(),
    sections: [section([hero, deskOnly, mobileOnly], { reverseStackMobile: true })],
  };
}

function utmDoc(): EmailDocument {
  const btn = createBlock("button") as ButtonBlock;
  btn.props.href = "https://shop.example.com/sale";
  const tagged = createBlock("button") as ButtonBlock;
  tagged.props.href = "https://shop.example.com/vip";
  tagged.props.utmOverride = "ref=vip";
  return {
    version: 1,
    settings: { ...defaultSettings(), utm: { enabled: true, source: "postlys", medium: "email", campaign: "sale" } },
    sections: [
      section([
        text('<p>Visit our <a href="https://shop.example.com">store</a> or <a href="https://shop.example.com/unsubscribe">unsubscribe</a>.</p>'),
        btn,
        tagged,
      ]),
    ],
  };
}

export const fixtures: { name: string; doc: EmailDocument }[] = [
  ...starterTemplates.map((t) => ({ name: t.id, doc: t.build() })),
  { name: "dark-mode", doc: darkDoc() },
  { name: "personalization", doc: personalizationDoc() },
  { name: "responsive", doc: responsiveDoc() },
  { name: "utm-links", doc: utmDoc() },
];

/** Reassign ids deterministically so snapshots are stable across runs. */
export function withStableIds(doc: EmailDocument): EmailDocument {
  const clone: EmailDocument = JSON.parse(JSON.stringify(doc));
  clone.sections.forEach((s, si) => {
    s.id = `s${si}`;
    s.columns.forEach((c, ci) => {
      c.id = `s${si}c${ci}`;
      c.blocks.forEach((b, bi) => {
        b.id = `s${si}c${ci}b${bi}`;
      });
    });
  });
  return clone;
}
