import { expect, test, type Page } from "@playwright/test";
const picture =
  '<svg xmlns="http://www.w3.org/2000/svg" width="180" height="120"><rect width="180" height="120" fill="#7d94a1"/></svg>';
const make = (id: string, name: string, scope = "sfw", album = "Views") => ({
  id,
  name,
  scope,
  album,
  rel: scope + "/" + name,
  kind: "image",
  mtime: 10,
  size: 4500,
  favorite: 0,
  tagged: 1,
  tags: ["blue"],
  customTags: ["blue"],
  folderTags: ["Views"],
  libraryTags: [scope],
});
const setup = async (page: Page) => {
  const rows = [
    make("alpha", "Cliff.jpg"),
    make("beta", "Sea.jpg"),
    { ...make("video", "Waves.mp4"), kind: "video" },
    make("comic", "01.jpg", "comics", "Series/Part 1"),
  ];
  let trashed: (typeof rows)[number] | undefined;
  await page.route("**/media/**", (r) =>
    r.fulfill({ contentType: "image/svg+xml", body: picture }),
  );
  await page.route("**/api/**", async (r) => {
    const url = new URL(r.request().url()),
      path = url.pathname.split("/api/")[1],
      q = url.searchParams,
      body = r.request().method() === "POST" ? r.request().postDataJSON() : {};
    let data: unknown;
    if (path === "items") {
      const items = rows.filter(
        (i) =>
          (q.get("scope") === "all" ||
            !q.get("scope") ||
            q.get("scope") === i.scope) &&
          (!q.get("favorites") || i.favorite) &&
          (!q.get("album") || q.get("album") === i.album) &&
          i.name.toLowerCase().includes((q.get("q") ?? "").toLowerCase()),
      );
      data = { items, total: items.length, revision: 1 };
    } else if (path === "status") {
      const p = { ready: 2, total: 2, remaining: 0, failed: 0 };
      data = {
        demo: true,
        taggerReady: false,
        tag: { active: false },
        videos: { active: false },
        duplicates: { active: false },
        scanning: false,
        revision: 1,
        previews: { active: false, thumbnails: p, photos: p },
      };
    } else if (path === "settings/vision") {
      data = {
        provider: "ollama",
        ollamaUrl: "http://localhost:11434",
        providers: [
          {
            id: "ollama",
            label: "Ollama",
            model: "",
            hasKey: false,
            cloud: false,
            available: true,
          },
        ],
      };
    } else if (path === "summary") {
      data = {
        comicsAlbums: [
          { name: "Series/Part 1", count: 1, cover: "comic", mtime: 1 },
        ],
        albums: [],
        tagGroups: {
          customTags: [["blue", 2]],
          folderTags: [],
          libraryTags: [],
        },
        total: 3,
        revision: 1,
      };
    } else if (path === "metadata") {
      const row = rows.find((i) => i.id === body.id);
      if (row) Object.assign(row, body);
      data = row;
    } else if (path === "duplicates")
      data = {
        active: false,
        groups:
          rows.some((i) => i.id === "alpha") &&
          rows.some((i) => i.id === "beta")
            ? [{ ids: ["alpha", "beta"], type: "exact", match: 100 }]
            : [],
      };
    else if (path === "delete") {
      trashed = rows.splice(
        rows.findIndex((i) => i.id === body.id),
        1,
      )[0];
      data = { token: "restore", id: body.id };
    } else if (path === "undo") {
      if (trashed) rows.push(trashed);
      data = trashed;
    } else if (path.startsWith("item/"))
      data = rows.find((i) => i.id === path.slice(5));
    else data = { ok: true };
    await r.fulfill({
      status: data === undefined ? 404 : 200,
      json: data ?? { error: "No longer available" },
    });
  });
};
test("media search, favorite, viewer, editable tags and undo", async ({
  page,
}) => {
  await setup(page);
  await page.goto("/");
  await expect(page.getByRole("heading", { name: "All media" })).toBeVisible();
  await expect(
    page.getByRole("link", { name: "SFW", exact: true }),
  ).toHaveCount(0);
  await page.getByRole("searchbox").fill("Sea");
  await expect(
    page.getByRole("button", { name: "Open Cliff.jpg" }),
  ).toHaveCount(0);
  await page.getByRole("searchbox").fill("");
  await page.getByRole("button", { name: "Favorite Sea.jpg" }).click();
  await page.getByRole("link", { name: "Favorites", exact: true }).click();
  await page.getByRole("button", { name: "Open Sea.jpg" }).click();
  await expect(page.locator(".viewer-title")).toHaveText("Sea.jpg");
  await page
    .getByRole("button", { name: "Media details", exact: true })
    .click();
  await page.getByRole("textbox", { name: "Custom tags" }).fill("shore, blue");
  await page.getByRole("button", { name: "Save tags" }).click();
  await page.getByRole("button", { name: "More actions" }).click();
  await page.getByRole("menuitem", { name: "Show thumbnails" }).click();
  await expect(page.locator(".yarl__thumbnails_container")).toBeVisible();
  await page.getByRole("button", { name: "More actions" }).click();
  await page.getByRole("menuitem", { name: "Move to trash" }).click();
  await page
    .getByRole("button", { name: "Move to trash", exact: true })
    .click();
  await page.getByRole("button", { name: "Undo" }).click();
  await expect(
    page.getByRole("button", { name: "Open Sea.jpg" }),
  ).toBeVisible();
});
test("duplicate comparison protects the winning side and restores a deletion", async ({
  page,
}) => {
  await setup(page);
  await page.goto("/#/duplicates");
  await page.getByRole("button", { name: "Review all" }).click();
  await expect(page.getByRole("img", { name: "Cliff.jpg" })).toBeVisible();
  await page.getByRole("button", { name: "Keep right" }).click();
  await expect(page.getByRole("dialog")).toContainText("Review complete");
  await page.getByRole("button", { name: "Undo" }).click();
  await expect(page.getByRole("button", { name: "Keep right" })).toBeEnabled();
});
test("phone navigation, nested comics and demo tools under the manager prefix", async ({
  page,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await setup(page);
  await page.route("**/modules/gallery/assets/**", async (r) => {
    const response = await r.fetch({
      url: r.request().url().replace("/modules/gallery/assets/", "/assets/"),
    });
    await r.fulfill({ response });
  });
  await page.goto("/modules/gallery/#/comics");
  await page.getByRole("link", { name: "Series/Part 1" }).click();
  await expect(page.getByRole("img", { name: "01.jpg" })).toBeVisible();
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBeTruthy();
  await page.getByRole("button", { name: "Open navigation" }).click();
  await page.getByRole("link", { name: "Library tools" }).click();
  await expect(
    page.getByRole("button", { name: "Start tagging" }),
  ).toBeDisabled();
  await expect(
    page.getByText("Configure the provider and vision model to start tagging."),
  ).toBeVisible();
});
test("photo prefetch waits for the current image and video compatibility retries once before a touch swipe", async ({
  page,
}) => {
  await setup(page);
  const modeRequests: string[] = [];
  const prefetch: string[] = [];
  page.on("request", (r) => {
    if (r.headers()["x-gallery-prefetch"] === "1") prefetch.push(r.url());
    if (r.url().includes("/media/video?mode="))
      modeRequests.push(new URL(r.url()).searchParams.get("mode")!);
  });
  await page.goto("/#/sfw");
  await page.getByRole("button", { name: "Open Cliff.jpg" }).click();
  await expect
    .poll(() => prefetch.some((url) => url.includes("/media/beta?mode=view")))
    .toBe(true);
  await page.keyboard.press("Escape");
  await page.getByRole("button", { name: "Open Waves.mp4" }).click();
  await expect(
    page.getByRole("button", { name: "Retry playback" }),
  ).toBeVisible();
  expect(modeRequests.filter((m) => m === "play")).toHaveLength(1);
  expect(modeRequests.filter((m) => m === "compat")).toHaveLength(1);
  const video = page.locator(".player video");
  await video.dispatchEvent("pointerdown", {
    pointerId: 10,
    pointerType: "touch",
    clientX: 100,
    clientY: 220,
  });
  await video.dispatchEvent("pointerup", {
    pointerId: 10,
    pointerType: "touch",
    clientX: 300,
    clientY: 223,
  });
  await expect(page.locator(".viewer-title")).toHaveText("Sea.jpg");
});
