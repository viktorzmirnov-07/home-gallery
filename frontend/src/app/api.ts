import { createApi, fetchBaseQuery } from "@reduxjs/toolkit/query/react";
import { galleryPath, withFilters } from "../features/catalog/types";
import type {
  Filters,
  MediaItem,
  Page,
  Summary,
  Jobs,
  DuplicateJob,
} from "../features/catalog/types";

const pageSize = 60;
const request = fetchBaseQuery({ baseUrl: galleryPath("api/") });
export const galleryApi = createApi({
  reducerPath: "galleryApi",
  baseQuery: async (args, api, extra) => {
    const result = await request(args, api, extra);
    if (result.error?.status === 401 && api.endpoint !== "session") {
      // Reload with a fresh session before rendering any previously unlocked data.
      window.location.reload();
    }
    return result;
  },
  tagTypes: ["Catalog", "Job", "Duplicates"],
  endpoints: (b) => ({
    media: b.infiniteQuery<Page, Filters, number>({
      infiniteQueryOptions: {
        initialPageParam: 0,
        getNextPageParam: (last, _pages, offset) =>
          last.items.length && offset + last.items.length < last.total
            ? offset + last.items.length
            : undefined,
      },
      query: ({ queryArg, pageParam }) =>
        "items?" + withFilters(queryArg, pageParam, pageSize),
      providesTags: ["Catalog"],
    }),
    comic: b.query<MediaItem[], { album: string; albumId?: string }>({
      async queryFn({ album, albumId }, _api, _extra, fetch) {
        const items: MediaItem[] = [];
        let total = Infinity;
        while (items.length < total) {
          const res = await fetch(
            "items?" +
              withFilters(
                { scope: "comics", kind: "image", album, albumId },
                items.length,
                5000,
              ),
          );
          if (res.error) return { error: res.error };
          const page = res.data as Page;
          items.push(...page.items);
          total = page.total;
          if (!page.items.length) break;
        }
        return { data: items };
      },
      providesTags: ["Catalog"],
    }),
    summary: b.query<Summary, Partial<Filters>>({
      query: (f) => "summary?" + withFilters(f),
      providesTags: ["Catalog"],
    }),
    item: b.query<MediaItem, string>({
      query: (id) => "item/" + encodeURIComponent(id),
      providesTags: ["Catalog"],
    }),
    jobs: b.query<Jobs, void>({ query: () => "status", providesTags: ["Job"] }),
    dupes: b.query<DuplicateJob, void>({
      query: () => "duplicates",
      providesTags: ["Duplicates"],
    }),
    metadata: b.mutation<
      MediaItem,
      { id: string; favorite?: boolean; customTags?: string[] }
    >({
      query: (body) => ({ url: "metadata", method: "POST", body }),
      invalidatesTags: (_r, e) => (e ? [] : ["Catalog"]),
    }),
    trash: b.mutation<{ token: string }, string>({
      query: (id) => ({ url: "delete", method: "POST", body: { id } }),
      invalidatesTags: (_r, e) => (e ? [] : ["Catalog", "Duplicates"]),
    }),
    undo: b.mutation<MediaItem, string>({
      query: (token) => ({ url: "undo", method: "POST", body: { token } }),
      invalidatesTags: (_r, e) => (e ? [] : ["Catalog", "Duplicates"]),
    }),
    job: b.mutation<
      unknown,
      {
        path:
          | "scan"
          | "tag/start"
          | "tag/stop"
          | "video/start"
          | "video/stop"
          | "duplicates/start"
          | "duplicates/stop";
        body?: object;
      }
    >({
      query: ({ path, body }) => ({
        url: path,
        method: "POST",
        body: body ?? {},
      }),
      invalidatesTags: (_r, e) => (e ? [] : ["Job", "Duplicates"]),
    }),
  }),
});
export const {
  useMediaInfiniteQuery,
  useComicQuery,
  useSummaryQuery,
  useItemQuery,
  useJobsQuery,
  useDupesQuery,
  useMetadataMutation,
  useTrashMutation,
  useUndoMutation,
  useJobMutation,
} = galleryApi;
export const errorText = (err: unknown) => {
  const e = err as { data?: unknown; error?: string };
  if (e?.data && typeof e.data === "object" && "error" in e.data)
    return String(e.data.error);
  if (typeof e?.data === "string" && e.data.length < 250) return e.data;
  return e?.error || "Could not complete the request. Please try again.";
};
