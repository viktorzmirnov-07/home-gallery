import { describe, it, expect } from "vitest";
import { appBase, withFilters, mediaTime } from "./types";
import { startRoute } from "../../app/startRoute";
describe("catalog URLs", () => {
  it("retains multiple tags, scope, album slashes and offset", () => {
    const params = new URLSearchParams(
      withFilters(
        {
          scope: "comics",
          album: "Story/Part 1",
          tags: ["night", "blue sky"],
          favorites: true,
        },
        60,
        60,
      ),
    );
    expect(params.getAll("tag")).toEqual(["night", "blue sky"]);
    expect(params.get("album")).toBe("Story/Part 1");
    expect(params.get("offset")).toBe("60");
    expect(params.get("favorites")).toBe("1");
  });
  it.each([
    ["/", ""],
    ["/index.html", ""],
    ["/settings/vision", ""],
    ["/comics/Trip%2FJune", ""],
    ["/gallery/library", "/gallery"],
    ["/gallery/settings/vision", "/gallery"],
    ["/gallery-tools", ""],
    ["/modules/gallery/", "/modules/gallery"],
    ["/modules/gallery/duplicates", "/modules/gallery"],
    ["/modules/gallery/index.html", "/modules/gallery"],
  ])("resolves assets under %s", (path, expected) =>
    expect(appBase(path)).toBe(expected),
  );
  it("opens All media by default and carries forward the legacy view", () => {
    expect(startRoute({ getItem: () => null })).toBe("/library");
    expect(startRoute({ getItem: () => "/sfw?tag=sea" })).toBe(
      "/library?tag=sea",
    );
    expect(
      startRoute({
        getItem: (key) =>
          key === "home-gallery-view"
            ? JSON.stringify({ tab: "all", query: "lighthouse", tags: ["sea"] })
            : null,
      }),
    ).toBe("/library?q=lighthouse&tag=sea");
  });
  it("formats full hours and unknown durations", () => {
    expect(mediaTime(3661)).toBe("1:01:01");
    expect(mediaTime(null)).toBe("");
  });
});
