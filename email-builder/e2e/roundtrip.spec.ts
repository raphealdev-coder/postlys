import { test, expect, type Page, type Route } from "@playwright/test";

// Round-trip: drag a block in, edit text, undo, save, reload — same document.
// The backend is mocked with in-memory persistence so the test is self-contained.

const initial = {
  version: 1,
  settings: { contentWidth: 600, backgroundColor: "#f3f4f6", fontFamily: "Arial", textColor: "#111", linkColor: "#ea580c", preheader: "" },
  sections: [
    {
      id: "s1",
      columns: [
        {
          id: "c1",
          weight: 1,
          blocks: [
            { id: "b1", type: "text", props: { html: "<p>Seed</p>", align: "left", color: "#111", fontFamily: "Arial", fontSize: 16, lineHeight: 1.5, padding: { top: 10, right: 24, bottom: 10, left: 24 } } },
          ],
          backgroundColor: "", verticalAlign: "top", padding: { top: 0, right: 0, bottom: 0, left: 0 },
        },
      ],
      backgroundColor: "", contentBackgroundColor: "#fff", padding: { top: 16, right: 0, bottom: 16, left: 0 }, stackOnMobile: true,
    },
  ],
};

// shared in-memory store across the two page loads
const store = { designJson: JSON.stringify(initial), version: 1 };
let putCount = 0;

async function mockApi(page: Page) {
  await page.route("**/api/emails/**", async (route: Route) => {
    const u = route.request().url();
    const m = route.request().method();
    const J = (o: unknown, s = 200) => route.fulfill({ status: s, contentType: "application/json", body: JSON.stringify(o) });
    if (/\/lock/.test(u)) return m === "DELETE" ? route.fulfill({ status: 204, body: "" }) : J({ heldBy: null, isYou: true });
    if (m === "GET" && /\/emails\/7$/.test(u))
      return J({ id: 7, name: "RT", subject: "", preheader: "", html: "", version: store.version, designJson: store.designJson, lastEditedBy: "You", lastEditedAt: new Date().toISOString() });
    if (m === "PUT" && /\/emails\/7$/.test(u)) {
      putCount++;
      const body = JSON.parse(route.request().postData()!);
      store.designJson = body.designJson;
      store.version++;
      return J({ version: store.version, updatedAt: new Date().toISOString() });
    }
    return route.continue();
  });
}

async function dragTo(page: Page, from: { x: number; y: number }, to: { x: number; y: number }) {
  await page.mouse.move(from.x, from.y);
  await page.mouse.down();
  await page.mouse.move(from.x + 8, from.y + 8, { steps: 3 });
  await page.mouse.move(to.x, to.y, { steps: 10 });
  await page.mouse.move(to.x, to.y + 2, { steps: 3 });
  await page.waitForTimeout(120);
  await page.mouse.up();
  await page.waitForTimeout(250);
}
const center = async (loc: ReturnType<Page["locator"]>) => {
  const b = (await loc.boundingBox())!;
  return { x: b.x + b.width / 2, y: b.y + b.height / 2 };
};

test("drag, edit, undo, save, reload → same document", async ({ page }) => {
  await mockApi(page);
  await page.goto("/?id=7", { waitUntil: "networkidle" });
  await page.waitForTimeout(1200);

  // 1) drag a Button block onto the canvas
  await dragTo(page, await center(page.locator("aside:first-of-type button", { hasText: "Button" }).first()), await center(page.locator("main .cursor-pointer").first()));
  await expect(page.locator("main .cursor-pointer")).toHaveCount(2);

  // 2) edit the seed text block
  await page.locator("main .cursor-pointer", { hasText: "Seed" }).first().click();
  await page.keyboard.type(" EDITED");
  await expect(page.locator("main", { hasText: "Seed EDITED" })).toHaveCount(1);

  // 3) undo the edit
  await page.mouse.click(360, 820); // blur the editor
  await page.keyboard.press("Control+z");
  await expect(page.locator("main", { hasText: "Seed EDITED" })).toHaveCount(0);

  // 4) save
  const before = putCount;
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect.poll(() => putCount).toBeGreaterThan(before);
  const docBefore = await page.locator("main .cursor-pointer").allInnerTexts();

  // 5) reload → 6) same document
  await page.goto("/?id=7", { waitUntil: "networkidle" });
  await page.waitForTimeout(1300);
  const docAfter = await page.locator("main .cursor-pointer").allInnerTexts();
  expect(docAfter).toEqual(docBefore);
  expect(docAfter.join(" ")).toContain("Shop now"); // dragged button persisted
  expect(docAfter.join(" ")).not.toContain("EDITED"); // undone edit not persisted
});
