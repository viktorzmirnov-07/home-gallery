import { test, expect, type Page } from "@playwright/test";
import { mkdir, writeFile } from "node:fs/promises";
import { join } from "node:path";

test.beforeEach(async ({ request, context, baseURL }) => {
  const password = process.env.GALLERY_TEST_PASSWORD;
  if (!password || !baseURL) throw new Error("Set GALLERY_TEST_PASSWORD to the disposable demo account password.");
  const response = await request.post("auth/login", {
    form: { password },
    headers: { Origin: new URL(baseURL).origin },
    maxRedirects: 0,
  });
  expect(response.status()).toBe(302);
  await context.addCookies((await request.storageState()).cookies);
});

const openSection = async (page: Page, label: string) => {
  const drawer = page.getByRole("button", { name: "Open navigation" });
  if (await drawer.isVisible()) await drawer.click();
  await page
    .getByRole("link", { name: label, exact: true })
    .filter({ visible: true })
    .click();
};

test("edit folder depth and flatten a real nested album", async ({ page, request, baseURL }, info) => {
  // Requires the test runner and the demo API to share a filesystem.
  test.skip(process.env.GALLERY_TEST_LOCAL_FOLDERS !== "1", "Enable local folder fixtures on a disposable demo server");
  test.setTimeout(60000);
  expect((await (await request.get("api/status")).json()).demo).toBe(true);
  const sourcePath = info.outputPath("folder-fixture");
  const headers = { Origin: new URL(baseURL!).origin };
  await mkdir(join(sourcePath, "Travel", "Rome"), { recursive: true });
  for (const [relativePath, color] of [
    ["Root.jpg", "#d6a448"],
    [join("Travel", "Trip.jpg"), "#497b68"],
    [join("Travel", "Rome", "City.jpg"), "#5392b7"],
  ]) {
    const image = await page.evaluate((fill) => {
      const canvas = document.createElement("canvas");
      canvas.width = 80;
      canvas.height = 60;
      const context = canvas.getContext("2d")!;
      context.fillStyle = fill;
      context.fillRect(0, 0, canvas.width, canvas.height);
      return canvas.toDataURL("image/jpeg").split(",")[1];
    }, color);
    await writeFile(join(sourcePath, relativePath), Buffer.from(image, "base64"));
  }
  const source = await request.post("api/settings/sources", {
    headers,
    data: { path: sourcePath, name: "Browser test album", kind: "album", scope: "sfw", depth: 0 },
  });
  await expect(source).toBeOK();
  const { id } = await source.json();
  try {
    const rootId = id + ":";
    const albumIds = async () => {
      const data = await (await request.get("api/summary?scope=sfw")).json();
      return data.albums.map((a: { albumId: string }) => a.albumId).filter((key: string) => key.startsWith(rootId));
    };
    await expect.poll(albumIds).toEqual([rootId]);
    await page.goto("library?view=albums");
    await page.getByRole("link", { name: /Browser test album/ }).click();
    const edit = page.getByRole("button", { name: "Edit album depth" });
    const dialog = page.getByRole("dialog", { name: "Edit album depth" });
    const flatten = dialog.getByRole("checkbox", { name: "Flatten into one album" });
    const save = dialog.getByRole("button", { name: "Save changes" });
    await edit.click();
    await flatten.uncheck();
    await dialog.getByRole("spinbutton", { name: "Subalbum depth" }).fill("2");
    await save.click();
    await expect.poll(albumIds).toContain(rootId + "/Travel/Rome");
    await page.getByRole("link", { name: /Travel/ }).click({ timeout: 15000 });
    await page.getByRole("link", { name: /Rome/ }).click();
    await expect(page.getByRole("button", { name: "Open City.jpg" })).toBeVisible();
    await edit.click();
    await flatten.check();
    await save.click();
    await expect(page).toHaveURL((url) => url.searchParams.get("albumId") === rootId);
    await expect.poll(albumIds).toEqual([rootId]);
    await page.reload();
    await expect(page.getByRole("heading", { name: "Subalbums" })).toHaveCount(0);
    for (const name of ["Root.jpg", "Trip.jpg", "City.jpg"]) {
      await expect(page.getByRole("button", { name: "Open " + name })).toBeVisible();
    }
    const settings = await (await request.get("api/settings/sources")).json();
    expect(settings.sources.find((s: { id: string }) => s.id === id).depth).toBe(0);
  } finally {
    await expect(await request.delete("api/settings/sources/" + id, { headers })).toBeOK();
  }
});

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
  await page.getByRole("button", { name: "Album view", exact: true }).click();
  await expect(page).toHaveURL((url) => url.pathname.endsWith("/library") && !url.hash && url.searchParams.get("view") === "albums");
  await expect(page.getByRole("button", { name: "Add album folder" })).toBeVisible();
  await page.getByRole("button", { name: "Full view", exact: true }).click();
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
  await expect(page).toHaveURL((url) => url.pathname.endsWith("/library") && !url.hash && url.searchParams.has("item"));
  await page.reload();
  await page.getByRole("button", { name: "Media details" }).click();
  await expect(page.getByLabel("Custom tags")).toBeVisible();
  await page.keyboard.press("Escape");
  await page
    .getByRole("button", { name: "Close", exact: true })
    .filter({ visible: true })
    .last()
    .click();

  await page.getByRole("button", { name: "Favorites", exact: true }).click();
  await expect(page).toHaveURL(url => url.pathname.endsWith("/library") && url.searchParams.get("view") === "favorites");
  await openSection(page, "Comics");
  await expect(page.getByRole("button", { name: "Album view", exact: true })).toHaveCount(0);
  await page.getByRole("link", { name: /The crossing/i }).click();
  await expect(page).toHaveURL((url) => url.pathname.includes("/comics/") && !url.hash);
  await page.reload();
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
    "Duplicates",
    "Library tools",
    "Settings",
  ]) {
    await openSection(page, label);
    await expect(
      page.getByRole("heading", { name: label, exact: true, level: 1 }),
    ).toBeVisible();
    await expect(page.getByRole("button", { name: "Album view", exact: true })).toHaveCount(0);
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth),
    ).toBeLessThanOrEqual(await page.evaluate(() => window.innerWidth + 1));
  }
  expect(errors).toEqual([]);
});

test("clicking or tapping the video picture pauses and resumes playback", async ({
  page,
  request,
  hasTouch,
}) => {
  const status = await request.get("api/status");
  expect((await status.json()).demo).toBe(true);
  await page.goto("./");
  await openSection(page, "All media");
  await page.getByRole("searchbox", { name: "Search media" }).fill("Alpine drift");
  await page.getByRole("button", { name: "Open Alpine drift.mp4", exact: true }).click();

  const video = page.locator(".player video");
  await expect(video).toBeVisible();
  await expect.poll(() => video.evaluate((v: HTMLVideoElement) => v.videoHeight)).toBeGreaterThan(0);
  const point = await video.evaluate((v: HTMLVideoElement) => {
    const rect = v.getBoundingClientRect();
    const pictureHeight = Math.min(rect.height, rect.width * v.videoHeight / v.videoWidth);
    // Stay inside the picture, above the large play button and away from the seek zones.
    return { x: rect.x + rect.width / 2, y: rect.y + rect.height / 2 - pictureHeight / 4 };
  });
  const pressPicture = () => hasTouch
    ? page.touchscreen.tap(point.x, point.y)
    : page.mouse.click(point.x, point.y);

  await pressPicture();
  await expect.poll(() => video.evaluate((v: HTMLVideoElement) => v.currentTime)).toBeGreaterThan(0);
  await pressPicture();
  await expect.poll(() => video.evaluate((v: HTMLVideoElement) => v.paused && !v.ended)).toBe(true);
  await pressPicture();
  await expect.poll(() => video.evaluate((v: HTMLVideoElement) => v.paused)).toBe(false);
});
