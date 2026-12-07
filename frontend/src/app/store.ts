import {
  configureStore,
  createSlice,
  type PayloadAction,
} from "@reduxjs/toolkit";
import { setupListeners } from "@reduxjs/toolkit/query";
import { useDispatch, useSelector } from "react-redux";
import { galleryApi } from "./api";
import type { Sort, Kind } from "../features/catalog/types";
interface Notice {
  text: string;
  token?: string;
  error?: boolean;
}
interface View {
  kind: Kind;
  sort: Sort;
  strip: boolean;
  notice: Notice | null;
}
const settings = (): View => {
  const defaults: View = {
    kind: "all",
    sort: "newest",
    strip: false,
    notice: null,
  };
  try {
    const saved = JSON.parse(localStorage.getItem("home-gallery-view") || "{}");
    if (["all", "image", "video"].includes(saved.kind))
      defaults.kind = saved.kind;
    if (
      [
        "newest",
        "name-asc",
        "name-desc",
        "duration-asc",
        "duration-desc",
      ].includes(saved.sort)
    )
      defaults.sort = saved.sort;
    defaults.strip = localStorage.getItem("home-viewer-thumbnails") === "true";
  } catch {
    /* Storage can be disabled. */
  }
  return defaults;
};
const view = createSlice({
  name: "view",
  initialState: settings(),
  reducers: {
    setKind: (s, a: PayloadAction<Kind>) => {
      s.kind = a.payload;
    },
    setSort: (s, a: PayloadAction<Sort>) => {
      s.sort = a.payload;
    },
    setStrip: (s, a: PayloadAction<boolean>) => {
      s.strip = a.payload;
    },
    notice: (s, a: PayloadAction<Notice | null>) => {
      s.notice = a.payload;
    },
  },
});
export const { setKind, setSort, setStrip, notice } = view.actions;
export const store = configureStore({
  reducer: { view: view.reducer, [galleryApi.reducerPath]: galleryApi.reducer },
  middleware: (g) => g().concat(galleryApi.middleware),
});
let previous = store.getState().view;
store.subscribe(() => {
  const v = store.getState().view;
  if (
    v.kind !== previous.kind ||
    v.sort !== previous.sort ||
    v.strip !== previous.strip
  )
    try {
      localStorage.setItem(
        "home-gallery-view",
        JSON.stringify({ kind: v.kind, sort: v.sort }),
      );
      localStorage.setItem("home-viewer-thumbnails", String(v.strip));
    } catch {
      /* Browsing still works without preferences. */
    }
  previous = v;
});
setupListeners(store.dispatch);
export const useAppDispatch = useDispatch.withTypes<typeof store.dispatch>();
export const useAppSelector =
  useSelector.withTypes<ReturnType<typeof store.getState>>();
