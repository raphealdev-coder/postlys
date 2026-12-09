import { describe, it, expect } from "vitest";
import { appendUtm, applyUtmToHtml, isUntrackable } from "./links";
import type { UtmSettings } from "../types";

const utm: UtmSettings = { enabled: true, source: "postlys", medium: "email", campaign: "spring" };
const off: UtmSettings = { enabled: false, source: "", medium: "", campaign: "" };

describe("appendUtm", () => {
  it("appends campaign UTM when enabled", () => {
    expect(appendUtm("https://x.com", utm)).toBe(
      "https://x.com?utm_source=postlys&utm_medium=email&utm_campaign=spring"
    );
  });
  it("uses & when the URL already has a query", () => {
    expect(appendUtm("https://x.com?a=1", utm)).toBe(
      "https://x.com?a=1&utm_source=postlys&utm_medium=email&utm_campaign=spring"
    );
  });
  it("does nothing when disabled", () => {
    expect(appendUtm("https://x.com", off)).toBe("https://x.com");
  });
  it("skips the unsubscribe link", () => {
    expect(appendUtm("https://x.com/unsubscribe?u=1", utm)).toBe("https://x.com/unsubscribe?u=1");
    expect(appendUtm("{{unsubscribe_url}}", utm)).toBe("{{unsubscribe_url}}");
  });
  it("skips mailto/tel/anchor", () => {
    expect(appendUtm("mailto:a@b.com", utm)).toBe("mailto:a@b.com");
    expect(appendUtm("tel:123", utm)).toBe("tel:123");
    expect(appendUtm("#top", utm)).toBe("#top");
  });
  it("override 'off' disables tracking even when enabled", () => {
    expect(appendUtm("https://x.com", utm, "off")).toBe("https://x.com");
  });
  it("override with a literal query replaces the campaign UTM", () => {
    expect(appendUtm("https://x.com", utm, "ref=vip")).toBe("https://x.com?ref=vip");
    expect(appendUtm("https://x.com", off, "ref=vip")).toBe("https://x.com?ref=vip"); // works even if disabled
  });
});

describe("applyUtmToHtml", () => {
  it("tags every link and leaves unsubscribe alone", () => {
    const html = '<a href="https://a.com">A</a> <a href="https://b.com/unsubscribe">no</a>';
    const out = applyUtmToHtml(html, utm);
    expect(out).toContain("https://a.com?utm_source=postlys");
    expect(out).toContain('href="https://b.com/unsubscribe"'); // untouched
  });
  it("is a no-op when disabled", () => {
    const html = '<a href="https://a.com">A</a>';
    expect(applyUtmToHtml(html, off)).toBe(html);
  });
});

describe("isUntrackable", () => {
  it("flags empty, anchors, mailto, merge tags and unsubscribe", () => {
    ["", "#x", "mailto:a", "tel:1", "{{url}}", "https://x/unsub"].forEach((h) =>
      expect(isUntrackable(h)).toBe(true)
    );
    expect(isUntrackable("https://x.com")).toBe(false);
  });
});
