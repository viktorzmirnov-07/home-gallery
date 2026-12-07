import { galleryApi } from "../../app/api";
import type { Scope } from "../catalog/types";

export type LibraryScope = Exclude<Scope, "all">;
export interface GallerySection {
  id: string;
  name: string;
  visible: boolean;
  isPrivate: boolean;
}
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
interface OpenAiConnectionResult {
  status:
    | "connected"
    | "invalid_key"
    | "restricted"
    | "model_unavailable"
    | "rate_limited"
    | "unavailable"
    | "unconfigured";
  model: string;
  message: string;
}
const settingsApi = galleryApi
  .enhanceEndpoints({ addTagTypes: ["Sources", "Vision", "Sections"] })
  .injectEndpoints({
    endpoints: (b) => ({
      session: b.query<{ unlocked: boolean; sections: GallerySection[] }, void>({
        query: () => "session",
        providesTags: ["Sections"],
      }),
      sections: b.query<GallerySection[], void>({
        query: () => "settings/sections",
        providesTags: ["Sections"],
      }),
      saveSection: b.mutation<GallerySection, Omit<GallerySection, "id"> & { id?: string }>({
        query: ({ id, ...body }) => ({
          url: id ? "settings/sections/" + encodeURIComponent(id) : "settings/sections",
          method: id ? "PUT" : "POST",
          body,
        }),
        invalidatesTags: (_result, error) => error ? [] : ["Sections", "Catalog"],
      }),
      privateAlbums: b.query<{ albumId: string; isPrivate: boolean }[], void>({
        query: () => "settings/album-privacy",
        providesTags: ["Catalog"],
      }),
      setAlbumPrivacy: b.mutation<unknown, { albumId: string; isPrivate: boolean }>({
        query: body => ({ url: "settings/album-privacy", method: "PUT", body }),
        invalidatesTags: (_result, error) => error ? [] : ["Catalog"],
      }),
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
      testOpenAiConnection: b.mutation<OpenAiConnectionResult, void>({
        query: () => ({ url: "settings/vision/openai/test", method: "POST" }),
      }),
      ollamaModels: b.query<{ models: string[] }, void>({
        query: () => "settings/vision/ollama/models",
        providesTags: ["Vision"],
      }),
    }),
  });
export const {
  useSessionQuery,
  useSectionsQuery,
  useSaveSectionMutation,
  usePrivateAlbumsQuery,
  useSetAlbumPrivacyMutation,
  useSourcesQuery,
  useAddSourceMutation,
  useRemoveSourceMutation,
  useUpdateAlbumSourceMutation,
  useDirectoriesQuery,
  useVisionQuery,
  useTestOpenAiConnectionMutation,
  useLazyOllamaModelsQuery,
} = settingsApi;
export const visionSaved = settingsApi.util.invalidateTags(["Vision", "Job"]);
