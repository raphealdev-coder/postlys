// =============================================================================
// renderEmail: EmailDocument JSON -> email-safe HTML.
//
// This is the serializer the preview iframe and the test send both use — NOT the
// on-screen canvas. Output is table-based, inline-CSS, 600px-max, Outlook-aware,
// with a media query that stacks columns on mobile. The same output becomes
// Campaign.BodyHtml on the backend.
//
// Merge chips in text HTML (<span data-merge-tag="x">{{x}}</span>) collapse back
// to the literal {{x}} so server-side Personalization can fill them.
// =============================================================================

import type {
  EmailDocument,
  Section,
  Column,
  Block,
  Spacing,
  TextBlock,
  ImageBlock,
  ButtonBlock,
  DividerBlock,
  SpacerBlock,
  SocialBlock,
  ProductBlock,
  ProductListBlock,
  HtmlBlock,
} from "../types";
import { applySampleData } from "./sampleData";
import { mergeTagLiquid, ruleToLiquid } from "./personalization";
import { getProducts } from "../lib/getProducts";
import { appendUtm, applyUtmToHtml, disabledUtm } from "./links";
import {
  blockWrapperAttrs,
  sectionClass,
  collectMobileCss,
  collectDarkCss,
  imageDarkSwapCss,
  prefixSelectors,
} from "./responsive";

export interface RenderOptions {
  /** Replace merge tags with sample values (for test sends / preview). */
  sampleData?: boolean;
  /** Wrap with a dark background + light text (preview-only toggle). */
  darkMode?: boolean;
}

const esc = (s: string) =>
  s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");

const pad = (p: Spacing) => `${p.top}px ${p.right}px ${p.bottom}px ${p.left}px`;

/** Collapse merge-chip spans in Tiptap HTML to Liquid (with default: fallback). */
function unwrapMergeChips(html: string): string {
  return html.replace(/<span\b[^>]*data-merge-tag=[^>]*>[\s\S]*?<\/span>/gi, (m) => {
    const token = /data-merge-tag="([^"]*)"/i.exec(m)?.[1] ?? "";
    const fallback = /data-fallback="([^"]*)"/i.exec(m)?.[1] ?? "";
    return mergeTagLiquid(token, fallback);
  });
}

function renderBlock(block: Block, doc: EmailDocument): string {
  switch (block.type) {
    case "text":
      return renderText(block, doc);
    case "image":
      return renderImage(block);
    case "button":
      return renderButton(block);
    case "divider":
      return renderDivider(block);
    case "spacer":
      return renderSpacer(block);
    case "social":
      return renderSocial(block);
    case "product":
      return renderProduct(block);
    case "productList":
      return renderProductList(block);
    case "html":
      return renderHtml(block);
    default: {
      const _never: never = block;
      return _never;
    }
  }
}

function renderText(b: TextBlock, doc: EmailDocument): string {
  const p = b.props;
  const style = [
    `padding:${pad(p.padding)}`,
    `text-align:${p.align}`,
    `color:${p.color}`,
    `font-family:${p.fontFamily}`,
    `font-size:${p.fontSize}px`,
    `line-height:${p.lineHeight}`,
    `word-break:break-word`,
  ].join(";");
  const utm = doc.settings.utm ?? disabledUtm;
  const inner = applyUtmToHtml(unwrapMergeChips(p.html || ""), utm);
  // link color inherits from settings
  return `<div style="${style}"><!--[if mso]><style>a{color:${doc.settings.linkColor}}</style><![endif]-->${inner}</div>`;
}

function renderImage(b: ImageBlock): string {
  const p = b.props;
  if (!p.src) return `<div style="padding:${pad(p.padding)}"></div>`;
  const imgStyle = `display:block;width:${p.width}%;max-width:100%;height:auto;border:0;border-radius:${p.borderRadius}px;margin:0 auto`;
  const mkImg = (src: string) => `<img src="${esc(src)}" alt="${esc(p.alt)}" width="${p.width}%" style="${imgStyle}" />`;
  let media: string;
  if (p.darkSrc) {
    // light/dark swap: classes toggled by the dark-mode rules in <style>
    media = `<span class="img-light">${mkImg(p.src)}</span><span class="img-dark" style="display:none;mso-hide:all">${mkImg(p.darkSrc)}</span>`;
  } else {
    media = mkImg(p.src);
  }
  const linked = p.href ? `<a href="${esc(appendUtm(p.href, utmOf()))}" target="_blank">${media}</a>` : media;
  return `<div style="padding:${pad(p.padding)};text-align:${p.align}">${linked}</div>`;
}

function renderButton(b: ButtonBlock): string {
  const p = b.props;
  const radius = p.border.radius;
  const border =
    p.border.style !== "none" && p.border.width > 0
      ? `border:${p.border.width}px ${p.border.style} ${p.border.color};`
      : "";
  // bulletproof-ish button: a table so Outlook honors padding + bg
  const btn = `<table role="presentation" border="0" cellspacing="0" cellpadding="0" style="${
    p.fullWidth ? "width:100%;" : ""
  }margin:0 auto"><tr><td align="center" bgcolor="${p.backgroundColor}" style="border-radius:${radius}px;${border}background:${p.backgroundColor};padding:${pad(
    p.innerPadding
  )}"><a href="${esc(appendUtm(p.href, utmOf(), p.utmOverride))}" target="_blank" style="display:inline-block;color:${p.textColor};font-family:inherit;font-size:${p.fontSize}px;font-weight:${p.fontWeight};text-decoration:none;${
    p.fullWidth ? "width:100%;" : ""
  }">${esc(p.text)}</a></td></tr></table>`;
  return `<div style="padding:${pad(p.padding)};text-align:${p.align}">${btn}</div>`;
}

function renderDivider(b: DividerBlock): string {
  const p = b.props;
  return `<div style="padding:${pad(p.padding)}"><table role="presentation" border="0" cellspacing="0" cellpadding="0" style="width:${p.width}%;margin:0 auto"><tr><td style="border-bottom:${p.thickness}px ${p.style} ${p.color};font-size:0;line-height:0">&nbsp;</td></tr></table></div>`;
}

function renderSpacer(b: SpacerBlock): string {
  return `<div style="height:${b.props.height}px;line-height:${b.props.height}px;font-size:0">&nbsp;</div>`;
}

function renderSocial(b: SocialBlock): string {
  const p = b.props;
  const bg = p.theme === "light" ? "#e5e7eb" : p.theme === "color" ? "#374151" : "#1f2937";
  const fg = p.theme === "light" ? "#374151" : "#ffffff";
  const cells = p.links
    .map(
      (l) =>
        `<td style="padding:0 ${Math.round(p.gap / 2)}px"><a href="${esc(
          l.url
        )}" target="_blank" style="display:inline-block;width:${p.iconSize}px;height:${p.iconSize}px;line-height:${p.iconSize}px;text-align:center;background:${bg};color:${fg};border-radius:50%;font-family:Arial,sans-serif;font-size:${Math.round(
          p.iconSize * 0.4
        )}px;font-weight:bold;text-decoration:none;text-transform:uppercase">${esc(l.network.slice(0, 2))}</a></td>`
    )
    .join("");
  return `<div style="padding:${pad(p.padding)};text-align:${p.align}"><table role="presentation" border="0" cellspacing="0" cellpadding="0" style="margin:0 auto;display:inline-table"><tr>${cells}</tr></table></div>`;
}

function renderProduct(b: ProductBlock): string {
  const p = b.props;
  const img = p.imageUrl
    ? `<img src="${esc(p.imageUrl)}" alt="${esc(p.title)}" width="100%" style="display:block;width:100%;max-width:240px;height:auto;border:0;border-radius:8px;margin:0 auto" />`
    : "";
  return `<div style="padding:${pad(p.padding)};text-align:${p.align}"><table role="presentation" border="0" cellspacing="0" cellpadding="0" style="max-width:240px;margin:0 auto"><tr><td style="text-align:center">${img}<div style="font-family:Arial,sans-serif;font-size:15px;font-weight:600;color:#1f2937;padding-top:8px">${esc(
    p.title
  )}</div>${
    p.price ? `<div style="font-family:Arial,sans-serif;font-size:14px;color:#6b7280;padding-top:2px">${esc(p.price)}</div>` : ""
  }<a href="${esc(appendUtm(p.href, utmOf()))}" target="_blank" style="display:inline-block;margin-top:10px;background:#ea580c;color:#fff;font-family:Arial,sans-serif;font-size:13px;font-weight:600;text-decoration:none;padding:8px 14px;border-radius:6px">${esc(
    p.buttonText
  )}</a></td></tr></table></div>`;
}

function renderProductList(b: ProductListBlock): string {
  const p = b.props;
  const products = getProducts({
    source: p.source,
    collectionId: p.collectionId,
    productIds: p.productIds,
    limit: p.columns * 2,
  });
  const colW = Math.floor(100 / Math.max(1, p.columns));
  const cells = products
    .map((prod) => {
      const img = prod.imageUrl
        ? `<img src="${esc(prod.imageUrl)}" alt="${esc(prod.title)}" width="100%" style="display:block;width:100%;height:auto;border:0;border-radius:6px" />`
        : `<div style="background:#f3f4f6;border-radius:6px;height:120px"></div>`;
      const price = p.showPrice && prod.price ? `<div style="font-size:13px;color:#6b7280;padding-top:2px">${esc(prod.price)}</div>` : "";
      const btn = p.showButton
        ? `<a href="${esc(appendUtm(prod.href, utmOf()))}" target="_blank" style="display:inline-block;margin-top:8px;background:#ea580c;color:#fff;font-size:12px;font-weight:600;text-decoration:none;padding:6px 12px;border-radius:5px">${esc(p.buttonText)}</a>`
        : "";
      return `<td class="col" width="${colW}%" valign="top" style="width:${colW}%;padding:8px;text-align:center;font-family:Arial,sans-serif;box-sizing:border-box">${img}<div style="font-size:14px;font-weight:600;color:#1f2937;padding-top:6px">${esc(prod.title)}</div>${price}${btn}</td>`;
    })
    .join("");
  return `<div style="padding:${pad(p.padding)}"><table role="presentation" border="0" cellspacing="0" cellpadding="0" width="100%"><tr class="row">${cells}</tr></table></div>`;
}

function renderHtml(b: HtmlBlock): string {
  // custom HTML — passed through; sanitized server-side on save.
  return `<div style="padding:${pad(b.props.padding)}">${b.props.html}</div>`;
}

/** Wrap a block's HTML in Liquid {% if %} markers when it has a visibility rule. */
function withVisibility(block: Block, inner: string): string {
  if (!block.visibility) return inner;
  const { open, close } = ruleToLiquid(block.visibility);
  return `${open}${inner}${close}`;
}

function renderColumn(col: Column, totalWeight: number): string {
  const widthPct = Math.round((col.weight / totalWeight) * 10000) / 100;
  const valign = col.verticalAlign === "middle" ? "middle" : col.verticalAlign === "bottom" ? "bottom" : "top";
  const blocks = col.blocks.map((b) => renderBlockInColumn(b)).join("");
  const bg = col.backgroundColor ? `background:${col.backgroundColor};` : "";
  return `<td class="col" width="${widthPct}%" valign="${valign}" style="width:${widthPct}%;${bg}padding:${pad(
    col.padding
  )};box-sizing:border-box">${blocks}</td>`;
}

// renderBlock needs the doc for link color; thread it via a module ref to keep
// the column signature small.
let currentDoc: EmailDocument;
function utmOf() {
  return currentDoc?.settings.utm ?? disabledUtm;
}
function renderBlockInColumn(b: Block): string {
  const { className, style } = blockWrapperAttrs(b);
  const styleAttr = style ? ` style="${style}"` : "";
  const wrapped = `<div class="${className}"${styleAttr}>${renderBlock(b, currentDoc)}</div>`;
  return withVisibility(b, wrapped);
}

function allBlocks(doc: EmailDocument): Block[] {
  return doc.sections.flatMap((s) => s.columns.flatMap((c) => c.blocks));
}

function renderSection(section: Section): string {
  const totalWeight = section.columns.reduce((s, c) => s + c.weight, 0) || 1;
  const cols = section.columns.map((c) => renderColumn(c, totalWeight)).join("");
  const outerBg = section.backgroundColor ? `background:${section.backgroundColor};` : "";
  const innerBg = section.contentBackgroundColor ? `background:${section.contentBackgroundColor};` : "";
  return `<tr><td style="${outerBg}"><table role="presentation" class="${sectionClass(section.id)}" border="0" cellspacing="0" cellpadding="0" width="100%" style="${innerBg}"><tr><td style="padding:${pad(
    section.padding
  )}"><table role="presentation" border="0" cellspacing="0" cellpadding="0" width="100%"><tr class="row">${cols}</tr></table></td></tr></table></td></tr>`;
}

export function renderEmail(doc: EmailDocument, opts: RenderOptions = {}): string {
  currentDoc = doc;
  const s = doc.settings;
  const bodyBg = opts.darkMode ? "#111827" : s.backgroundColor;
  const sections = doc.sections.map(renderSection).join("");

  // responsive (mobile) + dark-mode CSS, generated per node
  const mobileCss = collectMobileCss(allBlocks(doc), doc.sections);
  const hasDarkImages = allBlocks(doc).some((b) => b.type === "image" && b.props.darkSrc);
  const darkCss = collectDarkCss(doc.sections, hasDarkImages);
  const responsiveBlock = mobileCss
    ? `@media only screen and (max-width:600px){${mobileCss}}`
    : "";
  // real clients: prefers-color-scheme + Outlook.com [data-ogsc]/[data-ogsb].
  // preview (opts.darkMode): also apply unscoped so the iframe shows dark now.
  const darkBlock =
    `@media (prefers-color-scheme: dark){${darkCss}}` +
    prefixSelectors(darkCss, "[data-ogsc]") +
    (opts.darkMode ? darkCss : "");

  const preheader = s.preheader
    ? `<div style="display:none;max-height:0;overflow:hidden;opacity:0">${esc(s.preheader)}</div>`
    : "";

  const html = `<!DOCTYPE html>
<html lang="en" xmlns="http://www.w3.org/1999/xhtml" xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1" />
<meta http-equiv="X-UA-Compatible" content="IE=edge" />
<title></title>
<!--[if mso]><noscript><xml><o:OfficeDocumentSettings><o:PixelsPerInch>96</o:PixelsPerInch></o:OfficeDocumentSettings></xml></noscript><![endif]-->
<style>
  body{margin:0;padding:0;width:100%!important;-webkit-text-size-adjust:100%;-ms-text-size-adjust:100%}
  table{border-collapse:collapse}
  img{border:0;line-height:100%;outline:none;text-decoration:none}
  a{color:${s.linkColor}}
  ${imageDarkSwapCss}
  @media only screen and (max-width:600px){
    .col{display:block!important;width:100%!important;box-sizing:border-box!important}
    .container{width:100%!important}
  }
  ${responsiveBlock}
  ${darkBlock}
</style>
</head>
<body style="margin:0;padding:0;background:${bodyBg};${opts.darkMode ? "color:#e5e7eb;" : ""}font-family:${s.fontFamily}">
${preheader}
<table role="presentation" border="0" cellspacing="0" cellpadding="0" width="100%" style="background:${bodyBg}">
  <tr><td align="center" style="padding:0">
    <!--[if mso]><table role="presentation" border="0" cellspacing="0" cellpadding="0" width="${s.contentWidth}"><tr><td><![endif]-->
    <table role="presentation" class="container" border="0" cellspacing="0" cellpadding="0" width="${s.contentWidth}" style="width:${s.contentWidth}px;max-width:100%;margin:0 auto">
      ${sections}
    </table>
    <!--[if mso]></td></tr></table><![endif]-->
  </td></tr>
</table>
</body>
</html>`;

  return opts.sampleData ? applySampleData(html) : html;
}
