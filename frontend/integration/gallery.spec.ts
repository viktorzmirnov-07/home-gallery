import { test, expect, type Page } from "@playwright/test";

const openSection = async (page: Page, label: string) => {
  const drawer = page.getByRole("button", { name: "Open navigation" });
  if (await drawer.isVisible()) await drawer.click();
  await page
    .getByRole("link", { name: label, exact: true })
    .filter({ visible: true })
    .click();
};

test("browse a photo, a comic and library tools on the demo", async ({
  page,
  request,
}) => {
  const status = await request.get("api/status");
  expect(status.ok()).toBeTruthy();
  expect((await status.json()).demo).toBe(true);
  const errors: string[] = [];
  page.on("pageerror", (error) => errors.push(error.message));
  await page.goto("./");

  await openSection(page, "All media");
  const search = page.getByRole("searchbox", { name: "Search media" });
  await search.fill("Copper Pass");
  await expect(page.getByText("1 item", { exact: true })).toBeVisible();
  const target = page.getByRole("button", {
    name: "Open Copper Pass.jpg",
    exact: true,
  });
  const cover = page.locator("main .media-card img").first();
  await expect(cover).toBeVisible();
  await expect
    .poll(() =>
      cover.evaluate((image) => (image as HTMLImageElement).naturalWidth),
    )
    .toBeGreaterThan(0);
  await target.click();
  await page.getByRole("button", { name: "Media details" }).click();
  await expect(page.getByLabel("Custom tags")).toBeVisible();
  await page.keyboard.press("Escape");
  await page
    .getByRole("button", { name: "Close", exact: true })
    .filter({ visible: true })
    .last()
    .click();

  await openSection(page, "Comics");
  await page.getByRole("link", { name: /The crossing/i }).click();
  await expect(page.locator("main img").first()).toBeVisible();
  await expect
    .poll(() =>
      page
        .locator("main img")
        .first()
        .evaluate((el) => (el as HTMLImageElement).naturalWidth),
    )
    .toBeGreaterThan(0);

  for (const label of [
    "Albums",
    "Favorites",
    "Duplicates",
    "Library tools",
    "Settings",
  ]) {
    await openSection(page, label);
    await expect(
      page.getByRole("heading", { name: label, exact: true, level: 1 }),
    ).toBeVisible();
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth),
    ).toBeLessThanOrEqual(await page.evaluate(() => window.innerWidth + 1));
  }
  expect(errors).toEqual([]);
});
