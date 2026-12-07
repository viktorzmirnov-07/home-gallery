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
    { ...make("alpha", "Cliff.jpg"), mediaDate: { source: "photo-metadata", value: "2020-06-01T00:15:27+09:00" } },
    make("beta", "Sea.jpg"),
    { ...make("video", "Waves.mp4"), kind: "video", mediaDate: { source: "video-metadata", value: "2019-12-31T22:30:00Z" } },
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
    const sections = [{ id: "sfw", name: "All media", visible: true }, { id: "nsfw", name: "NSFW", visible: true }, { id: "comics", name: "Comics", visible: true }];
    if (path === "session") data = { unlocked: true, sections };
    else if (path === "settings/sections") data = sections;
    else if (path === "items") {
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
    } else if (path === "settings/sources") {
      data = { sources: [], protectExternalOriginals: true };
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
        albums: [{ name: "Views", scope: "sfw", albumId: "views:", count: 3, cover: "alpha", mtime: 1 }],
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
const mountGallery = async (page: Page, mount: string) => {
  await page.route(`**${mount}/**`, async (route) => {
    const url = new URL(route.request().url());
    if (url.pathname.startsWith(`${mount}/assets/`)) {
      url.pathname = url.pathname.slice(mount.length);
      await route.fulfill({ response: await route.fetch({ url: url.href }) });
    } else if (route.request().isNavigationRequest()) {
      const index = await route.fetch({ url: new URL("/", url).href });
      const html = (await index.text()).replace(/<base href="\/"\s*\/?>/, `<base href="${mount}/">`);
      await route.fulfill({ response: index, body: html });
    } else await route.fallback();
  });
};

test("media dates identify their source and a chronological link preserves the saved sort", async ({ page }) => {
  await setup(page);
  await page.addInitScript(() => {
    if (!localStorage.getItem("home-gallery-view")) {
      localStorage.setItem("home-gallery-view", JSON.stringify({ sort: "duration-asc" }));
    }
  });
  const requestedSorts: string[] = [];
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname === "/api/items") requestedSorts.push(url.searchParams.get("sort") ?? "");
  });
  await page.goto("/library?sort=newest");
  const sort = page.getByRole("combobox", { name: "Sort" });
  await expect(sort).toHaveText("Newest first");
  const photo = page.getByRole("button", { name: "Open Cliff.jpg" });
  await expect(photo.locator("time")).toHaveAttribute("title", /Date taken \(photo metadata\).*UTC\+09:00/);
  await expect(page.getByRole("button", { name: "Open Waves.mp4" }).locator("time")).toHaveAttribute("title", /Date recorded \(video metadata\)/);
  await expect(page.getByRole("button", { name: "Open Sea.jpg" }).locator("time")).toHaveAttribute("title", /File modified/);
  await photo.click();
  await page.getByRole("button", { name: "Media details", exact: true }).click();
  await expect(page.getByRole("dialog", { name: "Media details" })).toContainText("UTC+09:00");
  await page.goto("/library");
  await expect(sort).toHaveText("Shortest first");
  await sort.click();
  await page.getByRole("option", { name: "Oldest first" }).click();
  await expect(page).toHaveURL(/sort=oldest/);
  await expect.poll(() => requestedSorts).toContain("oldest");
  await page.goBack();
  await expect(sort).toHaveText("Shortest first");
  await page.goForward();
  await expect(sort).toHaveText("Oldest first");
  await page.goto("/library");
  await expect(sort).toHaveText("Oldest first");
});

test("browser history restores the section, album and selected media under /gallery", async ({ page }) => {
  await setup(page);
  await mountGallery(page, "/gallery");
  await page.goto("/gallery/favorites");
  await page.getByRole("link", { name: "All media", exact: true }).click();
  await expect(page).toHaveURL(/\/gallery\/library$/);
  await page.getByRole("button", { name: "Album view" }).click();
  await page.getByRole("link", { name: /Views/ }).click();
  await expect(page).toHaveURL((url) => url.pathname === "/gallery/library" &&
    url.searchParams.get("albumId") === "views:" && url.hash === "");
  const album = await page.url();
  await page.getByRole("button", { name: "Open Cliff.jpg" }).click();
  const title = page.locator(".viewer-title");
  await expect(title).toHaveText("Cliff.jpg");
  await page.getByRole("button", { name: "Next", exact: true }).click();
  await expect(title).toHaveText("Sea.jpg");
  await expect(page).toHaveURL((url) => url.pathname === "/gallery/library" && url.searchParams.get("item") === "beta" && !url.hash);
  await page.goBack();
  await expect(title).toHaveText("Cliff.jpg");
  await page.goBack();
  await expect(page).toHaveURL(album);
  await expect(title).toHaveCount(0);
  await page.goBack();
  await expect(page.getByRole("link", { name: /Views/ })).toBeVisible();
  await page.goBack();
  await expect(page.getByRole("searchbox", { name: "Search media" })).toBeVisible();
  await page.goBack();
  await expect(page).toHaveURL(/\/gallery\/library\?view=favorites$/);
  for (let i = 0; i < 5; i++) await page.goForward();
  await expect(title).toHaveText("Sea.jpg");
  await page.reload();
  await expect(title).toHaveText("Sea.jpg");
  const viewerUrl = page.url();
  await page.getByRole("button", { name: "Media details" }).click();
  const details = page.getByRole("dialog").filter({ has: page.getByRole("heading", { name: "Media details" }) });
  await expect(details).toBeVisible();
  await expect(page).toHaveURL((url) => url.searchParams.get("panel") === "details" && url.searchParams.get("item") === "beta");
  await page.goBack();
  await expect(page).toHaveURL(viewerUrl);
  await expect(details).toHaveCount(0);
  await page.goForward();
  await expect(details).toContainText("Sea.jpg");
  await page.reload();
  await expect(title).toHaveText("Sea.jpg");
  await expect(details).toContainText("Sea.jpg");
  await details.getByRole("button", { name: "Close", exact: true }).click();
  await expect(page).toHaveURL(viewerUrl);
  await expect(title).toHaveText("Sea.jpg");
  await page.getByRole("button", { name: "Previous", exact: true }).click();
  await expect(title).toHaveText("Cliff.jpg");
  await page.getByRole("button", { name: "Close", exact: true }).click();
  await expect(page).toHaveURL(album);
  await expect(title).toHaveCount(0);
  await page.goBack();
  await expect(page.getByRole("link", { name: /Views/ })).toBeVisible();
  await page.goto("/gallery/library?item=beta");
  await expect(title).toHaveText("Sea.jpg");
  await page.getByRole("button", { name: "Close", exact: true }).click();
  await expect(page).toHaveURL(/\/gallery\/library$/);
});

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
  await page.getByRole("button", { name: "Favorites", exact: true }).click();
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
  await page.goto("/duplicates");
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
  await mountGallery(page, "/modules/gallery");
  await page.goto("/modules/gallery/#/comics");
  await expect(page).toHaveURL(/\/modules\/gallery\/comics$/);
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

test("public browsing hides owner controls and keeps private pages behind unlock", async ({ page }) => {
  await setup(page);
  const ownerRequests: string[] = [];
  page.on("request", req => {
    const path = new URL(req.url()).pathname;
    if (/^\/api\/(?:settings|status|duplicates)/.test(path)) ownerRequests.push(path);
  });
  await page.route("**/api/session", route => route.fulfill({ json: {
    unlocked: false, sections: [{ id: "sfw", name: "All media", visible: true, isPrivate: false }],
  }}));
  await page.addInitScript(() => localStorage.setItem("home-gallery-route", "/nsfw?view=albums&album=Secret"));
  await page.goto("/");
  await expect(page.getByRole("link", { name: "Unlock Gallery" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Settings" })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Favorite Cliff.jpg" })).toHaveCount(0);
  await page.getByRole("button", { name: "Open Cliff.jpg" }).click();
  await page.getByRole("button", { name: "Media details", exact: true }).click();
  await expect(page.getByRole("button", { name: "Save tags" })).toHaveCount(0);
  await page.goto("/library?view=albums&album=Secret&albumId=missing");
  await expect(page.getByText("This album is unavailable in public view.")).toBeVisible();
  await page.goto("/settings/sections");
  await expect(page.getByRole("link", { name: "Unlock Gallery" }).first()).toHaveAttribute("href", /next=%2Fsettings%2Fsections/);
  await expect(page.getByRole("button", { name: "Add section" })).toHaveCount(0);
  expect(ownerRequests).toEqual([]);
});
