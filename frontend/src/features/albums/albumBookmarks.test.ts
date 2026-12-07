import { expect, it } from "vitest";
import type { Album } from "../catalog/types";
import type { Source } from "../settings/settingsApi";
import { resolveAlbumBookmark } from "./albumBookmarks";

const source = (
  id: string,
  path: string,
  kind: Source["kind"] = "album",
): Source => ({
  id,
  path,
  kind,
  scope: "nsfw",
  name: id,
  depth: 1,
  active: true,
  available: true,
});
const album = (
  albumId: string,
  name: string,
  scope: Album["scope"] = "nsfw",
): Album => ({
  albumId,
  name,
  scope,
  cover: null,
  count: 0,
  mtime: 0,
});

it("resolves a converted automatic album by its folder even after renaming and with duplicate folder names", () => {
  const name = "Київ + 100% & #1";
  const sources = [
    source("root", "T:/Originals/", "root"),
    source("other", `T:/Elsewhere/${name}`),
    source("linked", `t:\\originals\\${name}`),
  ];
  const target = album("linked:", "Renamed");
  const albums = [album("other:", name), target];
  expect(
    resolveAlbumBookmark("nsfw", name, `root:${name}`, albums, sources),
  ).toBe(target);
  expect(
    resolveAlbumBookmark("sfw", name, `root:${name}`, albums, sources),
  ).toBeUndefined();
  expect(
    resolveAlbumBookmark("nsfw", name, "root:../Elsewhere", albums, sources),
  ).toBeUndefined();
});

it("restores the deepest surviving ancestor after flattening without guessing by folder name", () => {
  const parent = album("home:/100% + #Travel", "100% + #Travel");
  const albums = [album("other:/Rome", "Rome"), parent, album("home:", "Home")];
  const owner = source("home", "/home/albums");
  const old = `${parent.albumId}/Rome`;
  expect(resolveAlbumBookmark("nsfw", "Rome", old, albums, [owner])).toBe(
    parent,
  );
  expect(
    resolveAlbumBookmark("nsfw", "Rome", old, albums, [{ ...owner, depth: 0 }]),
  ).toBe(albums[2]);
  expect(
    resolveAlbumBookmark("nsfw", "Rome", old, albums, [{ ...owner, depth: 2 }]),
  ).toBeUndefined();
});

it("hydrates name-only bookmarks only when the name identifies one album in the current library", () => {
  const exact = album("home:/Rome", "Rome");
  const albums = [album("other:/Rome", "Rome", "sfw"), exact];
  expect(resolveAlbumBookmark("nsfw", "Rome", undefined, albums)).toBe(exact);
  expect(
    resolveAlbumBookmark("nsfw", "Rome", undefined, [
      ...albums,
      album("extra:", "Rome"),
    ]),
  ).toBeUndefined();
});
