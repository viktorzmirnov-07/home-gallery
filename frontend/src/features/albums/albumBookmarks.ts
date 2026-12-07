import type { Album } from "../catalog/types";
import type { Source } from "../settings/settingsApi";

const windowsPath = /^(?:[a-z]:[\\/]|[\\/]{2})/i;

export const childFolderPath = (parent: string, folder: string) => {
  const separator =
    windowsPath.test(parent) && parent.includes("\\") ? "\\" : "/";
  return parent + (parent.endsWith(separator) ? "" : separator) + folder;
};

const pathKey = (path: string) =>
  windowsPath.test(path)
    ? path.replaceAll("\\", "/").replace(/\/+$/, "").toLowerCase()
    : path.replace(/\/+$/, "");

export const resolveAlbumBookmark = (
  scope: "sfw" | "nsfw",
  name: string,
  id: string | undefined,
  albums: Album[],
  sources: Source[] = [],
) => {
  const inScope = albums.filter(
    (album) => album.scope === scope && album.albumId,
  );
  if (!id) {
    const matches = inScope.filter((album) => album.name === name);
    return matches.length === 1 ? matches[0] : undefined;
  }
  const current = inScope.find((album) => album.albumId === id);
  if (current) return current;
  const owner = sources.find(
    (source) =>
      source.active && source.scope === scope && id.startsWith(`${source.id}:`),
  );
  if (!owner) return;

  const suffix = id.slice(owner.id.length + 1);
  if (owner.kind === "root") {
    // Automatic NSFW albums used the immediate directory name as their ID suffix.
    if (
      scope !== "nsfw" ||
      !suffix ||
      suffix.includes("/") ||
      (windowsPath.test(owner.path) && suffix.includes("\\")) ||
      suffix === "." ||
      suffix === ".."
    )
      return;
    const was = pathKey(childFolderPath(owner.path, suffix));
    const linked = sources.find(
      (source) =>
        source.active &&
        source.kind === "album" &&
        source.scope === scope &&
        pathKey(source.path) === was,
    );
    return linked && inScope.find((album) => album.albumId === `${linked.id}:`);
  }

  // Only fall back when the saved depth rules out the bookmarked subfolder.
  // A newly added or temporarily missing subalbum may still appear after scanning.
  if (!suffix.startsWith("/")) return;
  const parts = suffix.slice(1).split("/");
  if (
    parts.length <= owner.depth ||
    parts.some((part) => !part || part === "." || part === "..")
  )
    return;
  parts.length = owner.depth;
  while (parts.length) {
    const ancestorId = `${owner.id}:/${parts.join("/")}`;
    const ancestor = inScope.find((album) => album.albumId === ancestorId);
    if (ancestor) return ancestor;
    parts.pop();
  }
  return inScope.find((album) => album.albumId === `${owner.id}:`);
};
