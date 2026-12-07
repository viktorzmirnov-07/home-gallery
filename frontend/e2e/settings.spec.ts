import { test, expect, type Page } from "@playwright/test";

const scopes = ["sfw", "nsfw", "comics"];
const mock = async (page: Page) => {
  const sections = [{ id: "sfw", name: "All media", visible: true }, { id: "nsfw", name: "NSFW", visible: true }, { id: "comics", name: "Comics", visible: true }];
  let sources = scopes.map((scope) => ({
    id: scope,
    kind: "root",
    path: "T:/Demo/" + scope,
    scope,
    name: scope,
    depth: 0,
    active: true,
    available: true,
  }));
  sources.push({ id: "year", kind: "album", path: "T:/Albums/2022", scope: "sfw",
    name: "2022", depth: 2, active: true, available: true });
  const providers = [
    "ollama",
    "openai",
    "anthropic",
    "xai",
    "google",
    "comfy",
  ].map((id) => ({
    id,
    label: {
      ollama: "Ollama",
      openai: "OpenAI",
      anthropic: "Claude",
      google: "Google Gemini",
      xai: "Grok",
      comfy: "ComfyUI",
    }[id],
    model: id === "ollama" ? "" : "fixture-vision",
    cloud: !["ollama", "comfy"].includes(id),
    hasKey: false,
    available: id !== "comfy",
  }));
  const vision = {
    provider: "ollama",
    providers,
    ollamaUrl: "http://127.0.0.1:11434",
  };
  const albumPrivacy = new Set<string>();
  const starts: unknown[] = [];
  const captures: Record<string, unknown>[] = [];
  const paths: string[] = [];
  const album = (name: string, id: string, parentId: string | null) => ({
    name,
    albumId: id,
    parentId,
    scope: "sfw",
    count: 0,
    cover: null,
    mtime: 0,
  });
  const tree = [
    album("2022", "year:", null),
    album("Travel", "year:/Travel", "year:"),
    album("Rome", "year:/Travel/Rome", "year:/Travel"),
    { ...album("Private collection", "nsfw:Private collection", null), scope: "nsfw" },
  ];
  await page.route("**/api/**", async (r) => {
    const url = new URL(r.request().url());
    const path = url.pathname.split("/api/")[1],
      method = r.request().method();
    const body = ["POST", "PUT"].includes(method)
      ? r.request().postDataJSON()
      : {};
    let data: unknown;
    if (path === "session") data = { unlocked: true, sections };
    else if (path === "settings/sections" && method === "GET") data = sections;
    else if (path === "settings/album-privacy" && method === "GET")
      data = [...albumPrivacy].map(albumId => ({ albumId, isPrivate: true }));
    else if (path === "settings/album-privacy" && method === "PUT") {
      if (body.isPrivate) albumPrivacy.add(body.albumId); else albumPrivacy.delete(body.albumId);
      data = {};
    }
    else if (path === "settings/sections" && method === "POST") {
      const created = { ...body, id: "custom-section" };
      sections.push(created);
      data = created;
    } else if (path.startsWith("settings/sections/") && method === "PUT") {
      data = Object.assign(sections.find(s => s.id === path.split("/").at(-1))!, body);
    } else if (path === "status") {
      const counts = { ready: 0, total: 0, remaining: 0, failed: 0 };
      data = {
        demo: true,
        taggerReady: vision.provider !== "ollama" || !!providers[0].model,
        tag: { active: false },
        videos: { active: false },
        previews: { thumbnails: counts, photos: counts, active: false },
        revision: 1,
        duplicates: { active: false },
        scanning: false,
      };
    } else if (path === "settings/vision") {
      if (method === "PUT") {
        captures.push(body);
        vision.provider = body.provider;
        const p = providers.find((p) => p.id === body.provider)!;
        p.model = body.model;
        if (body.apiKey) p.hasKey = true;
        if (body.clearKey) p.hasKey = false;
      }
      data = vision;
    } else if (path === "settings/vision/ollama/models")
      data = { models: ["local-photo-fixture"] };
    else if (path === "tag/start") {
      starts.push(body);
      data = { active: true };
    } else if (path === "settings/sources" && method === "GET")
      data = {
        sources,
        protectExternalOriginals: true,
      };
    else if (path === "settings/sources" && method === "POST") {
      captures.push(body);
      const s = {
        id: "added" + sources.length,
        name: "2022",
        ...body,
        depth: body.depth || 0,
        available: true,
        active: true,
      };
      sources.push(s);
      if (s.kind === "album") {
        const implicit = tree.findIndex((a) => a.name === s.name && a.scope === s.scope);
        const linked = { ...album(s.name, s.id + ":", null), scope: s.scope };
        if (implicit >= 0) tree[implicit] = linked;
        else tree.push(linked);
      }
      data = s;
    } else if (path.startsWith("settings/sources/")) {
      const id = path.split("/").pop();
      const s = sources.find((s) => s.id === id);
      if (method === "PUT" && s) {
        Object.assign(s, body);
        captures.push(body);
        data = s;
      } else {
        sources = sources.filter((s) => s.id !== id);
        data = {};
      }
    } else if (path === "settings/directories") {
      const dir = url.searchParams.get("path");
      data = {
        path: dir,
        parent: dir === "T:/2022" ? "T:/" : null,
        directories:
          dir === "T:/2022"
            ? []
            : dir
              ? [{ name: "2022", path: "T:/2022" }]
              : [{ name: "T:", path: "T:/" }],
      };
    } else if (path === "summary")
      data = {
        albums: tree.map(a => ({ ...a, isPrivate: albumPrivacy.has(a.albumId) })),
        comicsAlbums: [],
        total: 0,
        tagGroups: { customTags: [], libraryTags: [], folderTags: [] },
      };
    else if (path === "items") {
      paths.push(url.search);
      data = { total: 0, items: [], revision: 1 };
    } else data = {};
    await r.fulfill({ json: data });
  });
  return { captures, starts, paths };
};
test("a custom section keeps its route, albums and scoped favorites when renamed and hidden", async ({ page }) => {
  const { paths } = await mock(page);
  await page.goto("/settings/sections");
  await page.getByRole("button", { name: "Add section" }).click();
  await page.getByRole("textbox", { name: "Section name" }).fill("Field trips");
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await page.getByRole("link", { name: "Field trips", exact: true }).click();
  await expect(page).toHaveURL(/sections\/custom-section$/);
  await page.getByRole("button", { name: "Favorites", exact: true }).click();
  await expect.poll(() => paths.some(path => {
    const params = new URLSearchParams(path);
    return params.get("favorites") === "1" && params.get("scope") === "custom-section";
  })).toBe(true);
  await page.getByRole("button", { name: "Album view" }).click();
  await page.getByRole("button", { name: "Add album folder" }).click();
  await expect(page.getByRole("combobox", { name: "Library section" })).toHaveText("Field trips");
  await page.getByRole("button", { name: "Cancel", exact: true }).click();
  await page.goBack();
  await expect(page.getByRole("button", { name: "Favorites", exact: true })).toHaveAttribute("aria-pressed", "true");
  await page.goto("/settings/sections");
  await page.getByRole("button", { name: "Edit Field trips" }).click();
  await page.getByRole("textbox", { name: "Section name" }).fill("Field notes");
  await page.getByLabel("Show in navigation").uncheck();
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(page.getByRole("navigation").getByRole("link", { name: "Field notes" })).toHaveCount(0);
  await page.getByRole("link", { name: "Open Field notes" }).click();
  await expect(page.getByRole("heading", { name: "Field notes" })).toBeVisible();
  await expect(page).toHaveURL(/sections\/custom-section$/);
});
test("add a folder from the server picker, edit album depth, and disconnect", async ({
  page,
}) => {
  const { captures } = await mock(page);
  await page.goto("/nsfw");
  await page.getByRole("button", { name: "Album view", exact: true }).click();
  await page.getByRole("button", { name: "Add album folder" }).click();
  await page.getByRole("button", { name: "Browse" }).click();
  await page.getByRole("button", { name: "T:", exact: true }).click();
  await page.getByRole("button", { name: "2022", exact: true }).click();
  await page.getByRole("button", { name: "Use this folder" }).click();
  const d = page.getByRole("dialog");
  await d.getByRole("textbox", { name: "Album name" }).fill("Trip archive");
  await d.getByRole("spinbutton", { name: "Subalbum depth" }).fill("3");
  await d.getByRole("button", { name: "Add album folder" }).click();
  await expect
    .poll(() => captures[0])
    .toMatchObject({
      path: "T:/2022",
      scope: "nsfw",
      kind: "album",
      name: "Trip archive",
      depth: 3,
    });
  await page.getByRole("link", { name: "Settings", exact: true }).click();
  await page.getByRole("button", { name: "Edit Trip archive" }).click();
  await page.getByRole("checkbox", { name: "Flatten into one album" }).check();
  await page.getByRole("button", { name: "Save changes" }).click();
  await expect
    .poll(() => captures[1])
    .toMatchObject({ name: "Trip archive", depth: 0 });
  await page.getByRole("button", { name: "Disconnect Trip archive" }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Disconnect", exact: true })
    .click();
  await expect(page.getByRole("button", { name: "Edit Trip archive" })).toHaveCount(0);
});
test("album tree preserves hierarchy and switches between descendants and direct items", async ({
  page,
}) => {
  const { captures, paths } = await mock(page);
  await page.goto("/#/albums");
  await expect(page).toHaveURL((url) => url.pathname === "/library" && !url.hash && url.searchParams.get("view") === "albums");
  await expect(page.getByRole("link", { name: /Rome/ })).toHaveCount(0);
  await page.getByRole("link", { name: /2022/ }).click();
  await page.getByRole("link", { name: /Travel/ }).click();
  await page.getByRole("link", { name: /Rome/ }).click();
  await expect(page).toHaveURL((url) => url.pathname === "/library" && !url.hash &&
    url.searchParams.get("album") === "Rome" && url.searchParams.get("albumId") === "year:/Travel/Rome");
  const trail = page.getByRole("navigation", { name: "Album path" });
  await expect(trail).toContainText("2022");
  await trail.getByRole("link", { name: "Travel" }).click();
  await page.getByRole("button", { name: "This folder only" }).click();
  await expect
    .poll(() =>
      paths.some((p) => new URLSearchParams(p).get("albumId") === "year:/Travel" && p.includes("exactAlbum=1")),
    )
    .toBe(true);
  await page.getByRole("button", { name: "Edit album depth" }).click();
  const dialog = page.getByRole("dialog", { name: "Edit album depth" });
  await dialog.getByRole("spinbutton", { name: "Subalbum depth" }).fill("3");
  await dialog.getByRole("button", { name: "Save changes" }).click();
  await expect.poll(() => captures[0]).toMatchObject({ name: "2022", depth: 3 });
});
test("each library switches between its media and its own albums", async ({ page }) => {
  const { captures } = await mock(page);
  await page.goto("/library");
  const full = page.getByRole("button", { name: "Full view", exact: true });
  const grouped = page.getByRole("button", { name: "Album view", exact: true });
  const publicAlbum = page.getByRole("link", { name: /2022/ });
  const privateAlbum = page.getByRole("link", { name: /Private collection/ });
  await expect(full).toHaveAttribute("aria-pressed", "true");
  const navigation = page.getByRole("navigation", { name: "Gallery navigation" });
  await expect(navigation.getByRole("link", { name: "Albums", exact: true })).toHaveCount(0);
  await grouped.click();
  await expect(publicAlbum).toBeVisible();
  await expect(privateAlbum).toHaveCount(0);
  await page.reload();
  await expect(grouped).toHaveAttribute("aria-pressed", "true");
  await full.click();
  await expect(page.getByRole("searchbox", { name: "Search media" })).toBeVisible();
  await expect(publicAlbum).toHaveCount(0);
  await page.goto("/nsfw?view=albums");
  await expect(privateAlbum).toBeVisible();
  await expect(publicAlbum).toHaveCount(0);

  await page.goto("/#/albums/Private%20collection?scope=nsfw&albumId=nsfw%3APrivate%20collection&direct=1");
  await expect(page).toHaveURL((url) => url.pathname === "/nsfw" && !url.hash && url.searchParams.get("direct") === "1");
  await expect(page.getByRole("navigation", { name: "Album path" })).toContainText("Private collection");
  await expect(page.getByRole("button", { name: "This folder only" }))
    .toHaveAttribute("aria-pressed", "true");

  await page.getByRole("button", { name: "Edit album depth" }).click();
  const dialog = page.getByRole("dialog", { name: "Edit album depth" });
  const flat = dialog.getByRole("checkbox", { name: "Flatten into one album" });
  await flat.uncheck();
  await dialog.getByRole("spinbutton", { name: "Subalbum depth" }).fill("1");
  await dialog.getByRole("button", { name: "Save changes" }).click();
  await expect.poll(() => captures[0]).toMatchObject({
    path: expect.stringMatching(/^T:[\\/]Demo[\\/]nsfw[\\/]Private collection$/),
    name: "Private collection", scope: "nsfw", kind: "album", depth: 1,
  });
  await expect(page).toHaveURL((url) => url.pathname === "/nsfw" && url.searchParams.get("albumId") === "added4:");
  await page.goto("/#/albums/Private%20collection?scope=nsfw&albumId=nsfw%3APrivate%20collection&direct=1&tag=blue&tag=night");
  await expect(page).toHaveURL((url) => url.pathname === "/nsfw" && !url.hash &&
    url.searchParams.get("albumId") === "added4:" && url.searchParams.get("direct") === "1" &&
    url.searchParams.getAll("tag").join() === "blue,night");
  await expect(page.getByRole("navigation", { name: "Album path" })).toContainText("Private collection");
});
test("phone switches local and cloud profiles and requires cloud tagging confirmation", async ({
  page,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  const { captures, starts } = await mock(page);
  await page.goto("/settings/vision");
  await page.getByRole("button", { name: "List installed models" }).click();
  await expect(
    page.getByRole("combobox", { name: "Vision model" }),
  ).toHaveValue("local-photo-fixture");
  await page.getByRole("button", { name: "Save vision settings" }).click();
  await expect
    .poll(() => captures[0])
    .toMatchObject({ provider: "ollama", model: "local-photo-fixture" });
  await page.getByRole("combobox", { name: "Provider", exact: true }).click();
  await page.getByRole("option", { name: "OpenAI", exact: true }).click();
  await page.getByLabel("API key", { exact: true }).fill("synthetic-test");
  await page.getByRole("button", { name: "Save vision settings" }).click();
  await expect
    .poll(() => captures[1])
    .toMatchObject({ provider: "openai", apiKey: "synthetic-test" });
  await expect(page.getByLabel("API key", { exact: true })).toHaveValue("");
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
  ).toBe(true);
  await page.getByRole("button", { name: "Open navigation" }).click();
  await page.getByRole("link", { name: "Library tools" }).click();
  await expect(page.getByRole("combobox", { name: "Tag folder" })).toHaveText(
    "All media",
  );
  await page.getByRole("button", { name: "Review cloud tagging" }).click();
  await expect(page.getByRole("dialog")).toContainText("OpenAI");
  await page.getByRole("button", { name: "Cancel" }).click();
  expect(starts).toHaveLength(0);
  await page.getByRole("button", { name: "Review cloud tagging" }).click();
  await page.getByRole("button", { name: "Start cloud tagging" }).click();
  await expect
    .poll(() => starts[0])
    .toEqual({
      provider: "openai",
      model: "fixture-vision",
      scope: "sfw",
      retag: false,
    });
});

test("compare vision rates without a key, save a listed or custom model, and switch providers", async ({
  page,
}) => {
  const { captures, starts } = await mock(page);
  const externalRequests: string[] = [];
  await page.route(
    (url) =>
      url.protocol === "https:" ||
      (url.protocol === "http:" && url.hostname !== "127.0.0.1"),
    async (route) => {
      externalRequests.push(route.request().url());
      await route.abort();
    },
  );
  await page.goto("/settings/vision");
  const selectProvider = async (name: string) => {
    await page.getByRole("combobox", { name: "Provider", exact: true }).click();
    await page.getByRole("option", { name, exact: true }).click();
  };
  await selectProvider("OpenAI");
  const prices = page.getByRole("table", { name: "Vision model pricing" });
  await expect(
    prices.getByRole("columnheader", { name: "Input", exact: true }),
  ).toBeVisible();
  await expect(
    prices.getByRole("columnheader", { name: "Output", exact: true }),
  ).toBeVisible();
  await expect(
    page.getByText(/USD.*(million|1M)|(million|1M).*USD/i).first(),
  ).toBeVisible();
  const luna = prices.getByRole("radio", { name: /GPT.?6 Luna/i });
  const lunaRow = prices.getByRole("row", { name: /GPT.?6 Luna/i });
  await expect(lunaRow.getByRole("cell")).toHaveText(["$0.10", "$0.50"]);
  await expect(prices.getByRole("radio", { name: /Terra/i })).toBeVisible();
  const pricingLink = page.getByRole("link", { name: "Provider pricing" });
  await expect(pricingLink).toHaveAttribute(
    "href",
    /^https:\/\/(?:[a-z]+\.)?openai\.com\//,
  );
  await page.setViewportSize({ width: 390, height: 844 });
  const output = await prices
    .getByRole("columnheader", { name: "Output", exact: true })
    .boundingBox();
  expect(output).not.toBeNull();
  expect(output!.x + output!.width).toBeLessThanOrEqual(391);
  await luna.check();
  await page.getByRole("button", { name: "Save vision settings" }).click();
  await expect
    .poll(() => captures[0])
    .toMatchObject({ provider: "openai", model: "gpt-6-luna" });

  await page.getByRole("radio", { name: "Custom model ID" }).check();
  const custom = page.getByRole("textbox", { name: "Vision model ID" });
  await custom.fill("private-vision-fixture");
  await expect(
    page.getByText(/pricing unavailable for this model ID/i),
  ).toBeVisible();
  await page.getByRole("button", { name: "Save vision settings" }).click();
  await expect
    .poll(() => captures[1])
    .toMatchObject({ provider: "openai", model: "private-vision-fixture" });
  await selectProvider("Claude");
  await expect(
    prices.getByRole("radio", { name: /Haiku/i }).first(),
  ).toBeVisible();
  await expect(luna).toHaveCount(0);
  await expect(pricingLink).toHaveAttribute(
    "href",
    /^https:\/\/(?:[a-z]+\.)*(?:anthropic|claude)\.com\//,
  );
  await selectProvider("OpenAI");
  await expect(custom).toHaveValue("private-vision-fixture");
  expect(starts).toHaveLength(0);
  expect(externalRequests).toEqual([]);
});

test("OpenAI connection check uses the saved settings only when clicked", async ({
  page,
}) => {
  const { starts } = await mock(page);
  const checks: { method: string; body: string | null }[] = [];
  const message = "OpenAI accepted the saved key and found the selected model.";
  await page.route("**/api/settings/vision/openai/test", async (route) => {
    checks.push({
      method: route.request().method(),
      body: route.request().postData(),
    });
    await route.fulfill({
      json: { status: "connected", model: "gpt-6-luna", message },
    });
  });
  await page.goto("/settings/vision");
  await page.getByRole("combobox", { name: "Provider", exact: true }).click();
  await page.getByRole("option", { name: "OpenAI", exact: true }).click();
  const check = page.getByRole("button", { name: "Test connection" });
  await expect(check).toBeDisabled();
  const luna = page.getByRole("radio", { name: /GPT.?6 Luna/i });
  const key = page.getByLabel("API key", { exact: true });
  await luna.check();
  await key.fill("synthetic-test");
  await expect(check).toBeDisabled();
  await page.getByRole("button", { name: "Save vision settings" }).click();
  await expect(check).toBeEnabled();
  expect(checks).toHaveLength(0);

  await check.click();
  const feedback = page.getByRole("status").filter({ hasText: message });
  await expect(feedback).toContainText("gpt-6-luna");
  expect(checks).toEqual([{ method: "POST", body: null }]);
  await page.getByRole("radio", { name: /Terra/i }).check();
  await expect(feedback).toHaveCount(0);
  await expect(check).toBeDisabled();
  await luna.check();
  await expect(check).toBeEnabled();
  await key.fill("edited-fixture");
  await expect(check).toBeDisabled();
  expect(checks).toHaveLength(1);
  expect(starts).toHaveLength(0);
});

test("change album privacy from the album card and its detail view", async ({ page }) => {
  await mock(page);
  await page.goto("/library?view=albums");
  await page.getByRole("button", { name: "Change access for 2022" }).click();
  await page.getByRole("menuitemradio", { name: /^Require password/ }).click();
  await page.getByRole("link", { name: /2022/ }).click();
  await page.getByRole("button", { name: "Private album" }).click();
  await expect(page.getByRole("menuitemradio", { name: /^Require password/ })).toBeChecked();
  await page.getByRole("menuitemradio", { name: /^Inherit access/ }).click();
  await expect(page.getByRole("button", { name: "Public album" })).toBeVisible();
});
