import { describe, it, expect } from "vitest";
import {
  mergeTagLiquid,
  ruleToLiquid,
  fillMergeTags,
  evalConditionals,
  applyContact,
} from "./personalization";
import type { VisibilityRule } from "../types";

describe("merge tag fallbacks", () => {
  it("emits a plain Liquid tag with no fallback", () => {
    expect(mergeTagLiquid("first_name")).toBe("{{ first_name }}");
  });

  it("emits a default: filter when a fallback is given", () => {
    expect(mergeTagLiquid("first_name", "there")).toBe('{{ first_name | default: "there" }}');
  });

  it("escapes quotes inside the fallback", () => {
    expect(mergeTagLiquid("name", 'a"b')).toBe('{{ name | default: "a&quot;b" }}');
  });

  it("returns empty for a blank token", () => {
    expect(mergeTagLiquid("")).toBe("");
  });

  it("fills a known tag from the contact", () => {
    expect(fillMergeTags("Hi {{ first_name }}", { first_name: "Alex" })).toBe("Hi Alex");
  });

  it("uses the fallback when the contact value is missing", () => {
    expect(fillMergeTags('Hi {{ first_name | default: "there" }}', {})).toBe("Hi there");
  });

  it("prefers the real value over the fallback", () => {
    expect(fillMergeTags('Hi {{ first_name | default: "there" }}', { first_name: "Sam" })).toBe("Hi Sam");
  });

  it("still fills legacy {{token}} with no spaces", () => {
    expect(fillMergeTags("Hi {{name}}", { name: "Jo" })).toBe("Hi Jo");
  });

  it("html-escapes injected values", () => {
    expect(fillMergeTags("{{ name }}", { name: "<b>x</b>" })).toBe("&lt;b&gt;x&lt;/b&gt;");
  });
});

describe("visibility rules -> Liquid", () => {
  const cases: [VisibilityRule, string][] = [
    [{ field: "segment", op: "eq", value: "vip" }, '{% if segment == "vip" %}'],
    [{ field: "segment", op: "neq", value: "vip" }, '{% if segment != "vip" %}'],
    [{ field: "city", op: "contains", value: "Lag" }, '{% if city contains "Lag" %}'],
    [{ field: "plan", op: "isset", value: "" }, "{% if plan != blank %}"],
  ];
  it.each(cases)("builds the right marker", (rule, open) => {
    const out = ruleToLiquid(rule);
    expect(out.open).toBe(open);
    expect(out.close).toBe("{% endif %}");
  });
});

describe("conditional evaluation (preview)", () => {
  const vip = { segment: "vip", city: "Lagos" };
  const wrap = (cond: string) => `A{% if ${cond} %}B{% endif %}C`;

  it("keeps the block when equals matches", () => {
    expect(evalConditionals(wrap('segment == "vip"'), vip)).toBe("ABC");
  });
  it("drops the block when equals does not match", () => {
    expect(evalConditionals(wrap('segment == "new"'), vip)).toBe("AC");
  });
  it("handles not-equals", () => {
    expect(evalConditionals(wrap('segment != "new"'), vip)).toBe("ABC");
  });
  it("handles contains", () => {
    expect(evalConditionals(wrap('city contains "Lag"'), vip)).toBe("ABC");
  });
  it("handles is-set (!= blank)", () => {
    expect(evalConditionals(wrap("segment != blank"), vip)).toBe("ABC");
    expect(evalConditionals(wrap("plan != blank"), vip)).toBe("AC");
  });
  it("resolves multiple sibling conditionals", () => {
    const html = `{% if segment == "vip" %}V{% endif %}{% if city == "Abuja" %}A{% endif %}`;
    expect(evalConditionals(html, vip)).toBe("V");
  });
});

describe("applyContact end-to-end", () => {
  it("fills tags and evaluates the rule together", () => {
    const html = '{% if segment == "vip" %}Hi {{ first_name | default: "there" }}{% endif %}';
    expect(applyContact(html, { segment: "vip", first_name: "Alex" })).toBe("Hi Alex");
    expect(applyContact(html, { segment: "new", first_name: "Alex" })).toBe("");
    expect(applyContact(html, { segment: "vip" })).toBe("Hi there");
  });
});
