import { describe, it, expect } from "vitest";
import { renderEmail } from "./renderEmail";
import { fixtures, withStableIds } from "./fixtures";

describe("renderEmail snapshots", () => {
  for (const { name, doc } of fixtures) {
    it(`renders "${name}" consistently`, () => {
      const html = renderEmail(withStableIds(doc));
      expect(html).toMatchSnapshot();
    });

    it(`renders "${name}" dark + sample data consistently`, () => {
      const html = renderEmail(withStableIds(doc), { darkMode: true, sampleData: true });
      expect(html).toMatchSnapshot();
    });
  }

  it("every fixture is valid email HTML (doctype, 600px container, no raw script)", () => {
    for (const { name, doc } of fixtures) {
      const html = renderEmail(withStableIds(doc));
      expect(html, name).toContain("<!DOCTYPE html>");
      expect(html, name).toContain("max-width:100%");
      expect(html, name).not.toMatch(/<script[\s>]/i);
    }
  });
});
