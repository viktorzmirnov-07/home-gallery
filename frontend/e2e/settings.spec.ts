import { test, expect, type Page } from "@playwright/test";

const scopes = ["sfw", "nsfw", "comics"];
const mock = async (page: Page) => {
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
    album("2022", "y", null),
    album("Travel", "t", "y"),
    album("Rome", "r", "t"),
  ];
  await page.route("**/api/**", async (r) => {
    const url = new URL(r.request().url());
    const path = url.pathname.split("/api/")[1],
      method = r.request().method();
    const body = ["POST", "PUT"].includes(method)
      ? r.request().postDataJSON()
      : {};
    let data: unknown;
    if (path === "status") {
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
        albums: tree,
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
test("add a folder from the server picker, edit album depth, and disconnect", async ({
  page,
}) => {
  const { captures } = await mock(page);
  await page.goto("/#/albums");
  await page.getByRole("button", { name: "Add album folder" }).click();
  await page.getByRole("button", { name: "Browse" }).click();
  await page.getByRole("button", { name: "T:", exact: true }).click();
  await page.getByRole("button", { name: "2022", exact: true }).click();
  await page.getByRole("button", { name: "Use this folder" }).click();
  const d = page.getByRole("dialog");
  await d.getByRole("textbox", { name: "Album name" }).fill("2022");
  await d.getByRole("spinbutton", { name: "Subalbum depth" }).fill("3");
  await d.getByRole("button", { name: "Add album folder" }).click();
  await expect
    .poll(() => captures[0])
    .toMatchObject({
      path: "T:/2022",
      scope: "sfw",
      kind: "album",
      name: "2022",
      depth: 3,
    });
  await page.getByRole("link", { name: "Settings", exact: true }).click();
  await page.getByRole("button", { name: "Edit 2022" }).click();
  await page.getByRole("checkbox", { name: "Flatten into one album" }).check();
  await page.getByRole("button", { name: "Save changes" }).click();
  await expect
    .poll(() => captures[1])
    .toMatchObject({ name: "2022", depth: 0 });
  await page.getByRole("button", { name: "Disconnect 2022" }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Disconnect", exact: true })
    .click();
  await expect(page.getByRole("button", { name: "Edit 2022" })).toHaveCount(0);
});
test("album tree preserves hierarchy and switches between descendants and direct items", async ({
  page,
}) => {
  const { paths } = await mock(page);
  await page.goto("/#/albums");
  await expect(page.getByRole("link", { name: /Rome/ })).toHaveCount(0);
  await page.getByRole("link", { name: /2022/ }).click();
  await page.getByRole("link", { name: /Travel/ }).click();
  await page.getByRole("link", { name: /Rome/ }).click();
  const trail = page.getByRole("navigation", { name: "Album path" });
  await expect(trail).toContainText("2022");
  await trail.getByRole("link", { name: "Travel" }).click();
  await page.getByRole("button", { name: "This folder only" }).click();
  await expect
    .poll(() =>
      paths.some((p) => p.includes("albumId=t") && p.includes("exactAlbum=1")),
    )
    .toBe(true);
});
test("phone switches local and cloud profiles and requires cloud tagging confirmation", async ({
  page,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  const { captures, starts } = await mock(page);
  await page.goto("/#/settings/vision");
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
  await page.goto("/#/settings/vision");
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
  await page.goto("/#/settings/vision");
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
