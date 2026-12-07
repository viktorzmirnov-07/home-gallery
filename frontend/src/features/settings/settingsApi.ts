import { galleryApi } from "../../app/api";
import type { Scope } from "../catalog/types";

export type LibraryScope = Exclude<Scope, "all">;
export interface SourceInput {
  path: string;
  scope: LibraryScope;
  kind: "root" | "album";
  depth?: number;
  name?: string;
}
export interface Source extends SourceInput {
  id: string;
  name: string;
  depth: number;
  active: boolean;
  available: boolean;
}
export interface Sources {
  sources: Source[];
  protectExternalOriginals: boolean;
}
interface Directories {
  path: string | null;
  parent: string | null;
  directories: { name: string; path: string }[];
}
export interface Provider {
  id: string;
  label: string;
  model: string;
  hasKey: boolean;
  cloud: boolean;
  available: boolean;
}
export interface VisionSettings {
  provider: string;
  providers: Provider[];
  ollamaUrl: string;
}
const settingsApi = galleryApi
  .enhanceEndpoints({ addTagTypes: ["Sources", "Vision"] })
  .injectEndpoints({
    endpoints: (b) => ({
      sources: b.query<Sources, void>({
        query: () => "settings/sources",
        providesTags: ["Sources"],
      }),
      addSource: b.mutation<Source, SourceInput>({
        query: (body) => ({ url: "settings/sources", method: "POST", body }),
        invalidatesTags: (_r, e) => (e ? [] : ["Sources", "Catalog", "Job"]),
      }),
      removeSource: b.mutation<void, string>({
        query: (id) => ({
          url: "settings/sources/" + encodeURIComponent(id),
          method: "DELETE",
        }),
        invalidatesTags: (_r, e) => (e ? [] : ["Sources", "Catalog", "Job"]),
      }),
      updateAlbumSource: b.mutation<
        Source,
        { id: string; name: string; depth: number }
      >({
        query: ({ id, ...body }) => ({
          url: "settings/sources/" + encodeURIComponent(id),
          method: "PUT",
          body,
        }),
        invalidatesTags: (_r, e) => (e ? [] : ["Sources", "Catalog", "Job"]),
      }),
      directories: b.query<Directories, string | null>({
        query: (path) =>
          "settings/directories" +
          (path ? "?" + new URLSearchParams({ path }) : ""),
      }),
      vision: b.query<VisionSettings, void>({
        query: () => "settings/vision",
        providesTags: ["Vision"],
      }),
      ollamaModels: b.query<{ models: string[] }, void>({
        query: () => "settings/vision/ollama/models",
        providesTags: ["Vision"],
      }),
    }),
  });
export const {
  useSourcesQuery,
  useAddSourceMutation,
  useRemoveSourceMutation,
  useUpdateAlbumSourceMutation,
  useDirectoriesQuery,
  useVisionQuery,
  useLazyOllamaModelsQuery,
} = settingsApi;
export const visionSaved = settingsApi.util.invalidateTags(["Vision", "Job"]);
