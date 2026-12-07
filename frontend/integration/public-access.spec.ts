import { expect, test, type Page } from "@playwright/test";

const openNavigation = async (page: Page) => {
  const menu = page.getByRole("button", { name: "Open navigation" });
  if (await menu.isVisible()) await menu.click();
};

test("the password unlocks private media and settings, and locking restores public browsing", async ({ page, baseURL }) => {
  const password = process.env.GALLERY_TEST_PASSWORD;
  if (!password || !baseURL) throw new Error("Use the generated demo with a disposable password.");
  await page.goto("./");
  await expect(page.getByRole("button", { name: "Open Cloudbreak.jpg" })).toBeVisible();
  await openNavigation(page);
  const unlock = page.getByRole("link", { name: "Unlock Gallery" }).filter({ visible: true });
  await expect(unlock).toBeVisible();
  await expect(page.getByRole("link", { name: "NSFW", exact: true })).toHaveCount(0);
  await unlock.click();

  await page.getByLabel("Gallery password").fill(password);
  await page.getByRole("button", { name: "Unlock Gallery" }).click();
  await expect.poll(async () => (await (await page.request.get("api/session")).json()).unlocked).toBe(true);
  expect((await (await page.request.get("api/status")).json()).demo).toBe(true);
  const privateItems = await (await page.request.get("api/items?scope=nsfw&limit=1")).json();
  const id: string = privateItems.items[0].id;
  await page.goto("settings/sections");
  await expect(page.getByRole("button", { name: "Add section" })).toBeVisible();
  await openNavigation(page);
  await page.getByRole("button", { name: "Lock Gallery" }).filter({ visible: true }).click();
  await expect(page.getByRole("button", { name: "Open Cloudbreak.jpg" })).toBeVisible();
  const session = await (await page.request.get("api/session")).json();
  expect(session.unlocked).toBe(false);
  expect(session.sections.map((section: { id: string }) => section.id)).toEqual(["sfw"]);
  expect((await page.request.get("api/settings/sections")).status()).toBe(401);
  expect((await page.request.get("api/item/" + id)).status()).toBe(404);
  expect((await page.request.head("media/" + id + "?mode=thumb")).status()).toBe(404);
});
