// =============================================================================
// Responsive + dark-mode CSS generation — pure, unit-tested.
//
// Each block is wrapped in <div class="b-<id>"> and each section's content table
// carries class "sec-<id>", so per-node rules can live in the <style> block as
// media queries (mobile) and dark-mode selectors. Outlook desktop ignores media
// queries, so hide-on-desktop also sets inline display:none;mso-hide:all and the
// mobile media query reveals it; Outlook.com (OWA) is handled via [data-ogsc].
// =============================================================================

import type { Block, Section, Spacing } from "../types";

const safe = (id: string) => id.replace(/[^a-zA-Z0-9_-]/g, "");
export const blockClass = (id: string) => `b-${safe(id)}`;
export const sectionClass = (id: string) => `sec-${safe(id)}`;

const padDecl = (p: Spacing) => `padding:${p.top}px ${p.right}px ${p.bottom}px ${p.left}px`;

/** Classes + inline style for a block's responsive wrapper <div>. */
export function blockWrapperAttrs(block: Block): { className: string; style: string } {
  const cls = [blockClass(block.id)];
  if (block.hideMobile) cls.push("hide-mobile");
  if (block.hideDesktop) cls.push("hide-desktop");
  // hide-on-desktop: hidden by default (incl. Outlook), revealed by the mobile query
  const style = block.hideDesktop ? "display:none;mso-hide:all;" : "";
  return { className: cls.join(" "), style };
}

/** Rules for a single block to place INSIDE @media (max-width:600px). "" if none. */
export function blockMobileCss(block: Block): string {
  const c = blockClass(block.id);
  const rules: string[] = [];
  if (block.hideMobile) {
    rules.push(`.${c}{display:none!important;max-height:0!important;overflow:hidden!important}`);
  }
  if (block.hideDesktop) {
    rules.push(`.${c}{display:block!important;max-height:none!important;overflow:visible!important}`);
  }
  const m = block.mobile;
  if (m) {
    const decl: string[] = [];
    if (m.padding) decl.push(`${padDecl(m.padding)}!important`);
    if (typeof m.fontSize === "number") decl.push(`font-size:${m.fontSize}px!important`);
    if (m.align) decl.push(`text-align:${m.align}!important`);
    if (decl.length) rules.push(`.${c} > *{${decl.join(";")}}`);
  }
  return rules.join("");
}

/** Reverse-stacking rule for a section, INSIDE @media (max-width:600px). */
export function sectionReverseCss(section: Section): string {
  if (!section.reverseStackMobile) return "";
  const s = sectionClass(section.id);
  return `.${s} .row{display:flex!important;flex-direction:column-reverse!important}.${s} .col{display:block!important;width:100%!important}`;
}

/** Dark-mode override rules for a section (used in both media + ogsc contexts). */
export function sectionDarkCss(section: Section): string {
  const s = sectionClass(section.id);
  const rules: string[] = [];
  if (section.darkBackground)
    rules.push(`.${s}{background:${section.darkBackground}!important}`);
  if (section.darkText)
    rules.push(
      `.${s},.${s} td,.${s} div,.${s} p,.${s} span,.${s} h1,.${s} h2,.${s} h3{color:${section.darkText}!important}`
    );
  return rules.join("");
}

/** Global image dark-swap rules (used in both media + ogsc contexts). */
export const imageDarkSwapCss =
  ".img-dark{display:none;mso-hide:all}.img-light{display:inline-block}";
export const imageDarkSwapActive =
  ".img-light{display:none!important}.img-dark{display:inline-block!important}";

/** Prefix every selector in a CSS rule string, e.g. for [data-ogsc] (Outlook.com). */
export function prefixSelectors(css: string, prefix: string): string {
  return css.replace(/([^{}]+)\{([^{}]*)\}/g, (_m, sel: string, decls: string) =>
    sel
      .split(",")
      .map((s) => `${prefix} ${s.trim()}`)
      .join(",") + `{${decls}}`
  );
}

/** Collect all mobile-media CSS for a document's blocks + sections. */
export function collectMobileCss(blocks: Block[], sections: Section[]): string {
  return [...sections.map(sectionReverseCss), ...blocks.map(blockMobileCss)].join("");
}

/** Collect all dark-mode override CSS (sections + image swap). */
export function collectDarkCss(sections: Section[], hasDarkImages: boolean): string {
  const body = "body{background:#111827!important}";
  const secs = sections.map(sectionDarkCss).join("");
  return body + secs + (hasDarkImages ? imageDarkSwapActive : "");
}
