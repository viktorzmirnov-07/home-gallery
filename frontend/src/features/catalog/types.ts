export type Scope = string;
export const sectionPath = (id: string) =>
  id === "sfw" ? "/library" : id === "nsfw" || id === "comics" ? "/" + id : "/sections/" + encodeURIComponent(id);
export type Kind = "all" | "image" | "video";
export const sortLabels = {
  newest: "Newest first",
  oldest: "Oldest first",
  "name-asc": "Name A–Z",
  "name-desc": "Name Z–A",
  "duration-asc": "Shortest first",
  "duration-desc": "Longest first",
} as const;
export type Sort = keyof typeof sortLabels;
export const isSort = (value: unknown): value is Sort =>
  typeof value === "string" && Object.hasOwn(sortLabels, value);
export interface MediaDate {
  value: string;
  source: "photo-metadata" | "video-metadata" | "filename" | "modified";
}
export type TagGroup = "customTags" | "folderTags" | "libraryTags";
export interface MediaItem {
  originalReadOnly?: boolean;
  id: string;
  name: string;
  rel: string;
  kind: "image" | "video";
  scope: Scope;
  album: string;
  size: number;
  mtime: number;
  mediaDate?: MediaDate | null;
  duration?: number | null;
  favorite: number | boolean;
  tagged: number | boolean;
  tags: string[];
  customTags: string[];
  folderTags: string[];
  libraryTags: string[];
}
export interface Album {
  isPrivate?: boolean;
  scope?: Scope;
  albumId?: string;
  parentId?: string | null;
  name: string;
  cover: string | null;
  count: number;
  mtime: number;
}
export interface Filters {
  scope: Scope;
  kind: Kind;
  sort: Sort;
  q: string;
  tags: string[];
  favorites?: boolean;
  album?: string;
  albumId?: string;
  exactAlbum?: boolean;
}
export interface Page {
  items: MediaItem[];
  total: number;
  revision: number;
}
export interface Summary {
  total: number;
  favorites: number;
  counts: Partial<Record<Scope, number>>;
  tags: [string, number][];
  tagGroups: Record<TagGroup, [string, number][]>;
  albums: Album[];
  comicsAlbums: Album[];
  revision: number;
  scanning: boolean;
}
export interface Job {
  provider?: string;
  model?: string;
  lastError?: string;
  active: boolean;
  phase?: string;
  message?: string;
  current?: string;
  done?: number;
  total?: number;
  failed?: number;
  stop?: boolean;
}
export interface PreviewCount {
  ready: number;
  total: number;
  remaining: number;
  failed: number;
}
export interface Jobs {
  demo?: boolean;
  revision: number;
  scanning: boolean;
  taggerReady: boolean;
  tag: Job;
  videos: Job;
  duplicates: Job;
  previews: Job & { thumbnails: PreviewCount; photos: PreviewCount };
}
export interface DuplicateGroup {
  ids: string[];
  type: string;
  match: number;
}
export interface DuplicateJob extends Job {
  groups: DuplicateGroup[];
}
export const mediaTime = (sec?: number | null) => {
  if (!sec || sec < 1) return "";
  const s = Math.floor(sec),
    h = Math.floor(s / 3600),
    m = Math.floor((s % 3600) / 60);
  return [
    ...(h ? [String(h), String(m).padStart(2, "0")] : [String(m)]),
    String(s % 60).padStart(2, "0"),
  ].join(":");
};
export const withFilters = (
  filters: Partial<Filters>,
  offset?: number,
  limit?: number,
) => {
  const p = new URLSearchParams();
  for (const k of ["scope", "kind", "sort", "q", "album", "albumId"] as const)
    if (filters[k]) p.set(k, filters[k]!);
  if (filters.favorites) p.set("favorites", "1");
  if (filters.exactAlbum) p.set("exactAlbum", "1");
  for (const tag of filters.tags ?? []) p.append("tag", tag);
  if (offset !== undefined) p.set("offset", String(offset));
  if (limit !== undefined) p.set("limit", String(limit));
  return p.toString();
};
export const appBase = (path: string) =>
  path.match(/^\/(?:modules\/gallery|gallery)(?=\/|$)/)?.[0] ?? "";
export const galleryPath = (path: string) =>
  appBase(window.location.pathname) + "/" + path;
export const mediaUrl = (row: Pick<MediaItem, "id" | "mtime">, mode = "view") =>
  galleryPath("media/" + encodeURIComponent(row.id)) +
  "?mode=" +
  mode +
  "&v=" +
  encodeURIComponent(row.mtime);
