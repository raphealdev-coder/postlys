import { describe, it, expect } from "vitest";
import {
  blockClass,
  sectionClass,
  blockWrapperAttrs,
  blockMobileCss,
  sectionReverseCss,
  sectionDarkCss,
  prefixSelectors,
} from "./responsive";
import { createBlock, createSection } from "../types";
import type { ImageBlock, TextBlock } from "../types";

describe("hide on mobile / desktop", () => {
  it("adds no hide classes by default", () => {
    const b = createBlock("text");
    expect(blockWrapperAttrs(b).className).toBe(blockClass(b.id));
    expect(blockWrapperAttrs(b).style).toBe("");
    expect(blockMobileCss(b)).toBe("");
  });

  it("hide-on-mobile adds a class + a display:none media rule", () => {
    const b = createBlock("text");
    b.hideMobile = true;
    expect(blockWrapperAttrs(b).className).toContain("hide-mobile");
    expect(blockMobileCss(b)).toContain(`.${blockClass(b.id)}{display:none!important`);
  });

  it("hide-on-desktop is hidden inline (Outlook-safe) and revealed on mobile", () => {
    const b = createBlock("text");
    b.hideDesktop = true;
    const attrs = blockWrapperAttrs(b);
    expect(attrs.style).toContain("display:none");
    expect(attrs.style).toContain("mso-hide:all");
    expect(blockMobileCss(b)).toContain("display:block!important");
  });
});

describe("mobile overrides", () => {
  it("emits padding/font-size/align rules targeting the block's child", () => {
    const b = createBlock("text") as TextBlock;
    b.mobile = { padding: { top: 1, right: 2, bottom: 3, left: 4 }, fontSize: 13, align: "center" };
    const css = blockMobileCss(b);
    expect(css).toContain(`.${blockClass(b.id)} > *{`);
    expect(css).toContain("padding:1px 2px 3px 4px!important");
    expect(css).toContain("font-size:13px!important");
    expect(css).toContain("text-align:center!important");
  });

  it("omits unset fields", () => {
    const b = createBlock("text") as TextBlock;
    b.mobile = { fontSize: 20 };
    const css = blockMobileCss(b);
    expect(css).toContain("font-size:20px!important");
    expect(css).not.toContain("padding:");
    expect(css).not.toContain("text-align:");
  });
});

describe("section reverse stacking", () => {
  it("is empty unless enabled", () => {
    const s = createSection([1, 1]);
    expect(sectionReverseCss(s)).toBe("");
  });
  it("emits flex column-reverse when enabled", () => {
    const s = createSection([1, 1]);
    s.reverseStackMobile = true;
    const css = sectionReverseCss(s);
    expect(css).toContain(`.${sectionClass(s.id)} .row{display:flex!important;flex-direction:column-reverse!important}`);
  });
});

describe("section dark mode", () => {
  it("is empty with no dark colors", () => {
    const s = createSection([1]);
    expect(sectionDarkCss(s)).toBe("");
  });
  it("emits background + text overrides", () => {
    const s = createSection([1]);
    s.darkBackground = "#000000";
    s.darkText = "#ffffff";
    const css = sectionDarkCss(s);
    expect(css).toContain(`.${sectionClass(s.id)}{background:#000000!important}`);
    expect(css).toContain("color:#ffffff!important");
  });
});

describe("prefixSelectors (Outlook.com [data-ogsc])", () => {
  it("prefixes every selector", () => {
    expect(prefixSelectors("body{background:#111}", "[data-ogsc]")).toBe("[data-ogsc] body{background:#111}");
  });
  it("handles comma-separated selectors and multiple rules", () => {
    const out = prefixSelectors(".a,.b{color:red}.c{color:blue}", "[data-ogsc]");
    expect(out).toBe("[data-ogsc] .a,[data-ogsc] .b{color:red}[data-ogsc] .c{color:blue}");
  });
});

describe("image dark swap requires darkSrc", () => {
  it("default image has no darkSrc", () => {
    const img = createBlock("image") as ImageBlock;
    expect(img.props.darkSrc).toBe("");
  });
});
