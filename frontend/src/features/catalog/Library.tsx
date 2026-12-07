import { lazy, Suspense, useEffect, useMemo, useRef, useState } from "react";
import {
  Link,
  useLocation,
  useNavigate,
  useSearchParams,
} from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  IconButton,
  InputAdornment,
  MenuItem,
  Paper,
  Skeleton,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from "@mui/material";
import {
  ArrowBack,
  FilterAltOutlined,
  PhotoLibraryOutlined,
  Search,
} from "@mui/icons-material";
import { skipToken } from "@reduxjs/toolkit/query";
import { useItemQuery, useMediaInfiniteQuery, errorText } from "../../app/api";
import {
  setKind,
  setSort,
  useAppDispatch,
  useAppSelector,
} from "../../app/store";
import { isSort, sortLabels, type Kind, type Scope, type Sort, type Filters } from "./types";
import { MediaCard } from "./MediaCard";
import { TagFilters } from "./TagFilters";
import { AlbumTree } from "../albums/AlbumTree";
const Albums = lazy(() => import("../albums/Albums"));
const Viewer = lazy(() => import("../viewer/Viewer"));
export const Library = () => {
  const { pathname, state } = useLocation(),
    navigate = useNavigate(),
    [params, setParams] = useSearchParams();
  const { kind, sort: savedSort } = useAppSelector((s) => s.view),
    dispatch = useAppDispatch();
  const linkedSort = params.get("sort");
  const sort = isSort(linkedSort) ? linkedSort : savedSort;
  const changeSort = (value: Sort) => {
    if (value === sort) return;
    const next = new URLSearchParams(params);
    if (!isSort(linkedSort)) {
      // Save the current order in this history entry before changing the preference.
      next.set("sort", sort);
      setParams(next, { replace: true, state, preventScrollReset: true });
    }
    next.set("sort", value);
    setParams(next, { preventScrollReset: true });
    dispatch(setSort(value));
  };
  const section = pathname.replace(/\/+$/, "");
  const scopedLibrary = section === "/library" || section === "/nsfw";
  const albumView = scopedLibrary && params.get("view") === "albums";
  const album = albumView ? params.get("album") || undefined : undefined;
  const albumIndex = albumView && !album;
  const title =
    album ??
    ({
      "/library": "All media",
      "/nsfw": "NSFW",
      "/favorites": "Favorites",
    }[section] ||
      "Library");
  const scope: Scope = section === "/library" ? "sfw" : section === "/nsfw" ? "nsfw" : "all";
  const albumId = album ? params.get("albumId") || undefined : undefined;
  const exactAlbum = !!albumId && params.get("direct") === "1";
  const q = params.get("q") ?? "",
    serialized = params.getAll("tag").join("\u0000"),
    tags = useMemo(
      () => (serialized ? serialized.split("\u0000") : []),
      [serialized],
    );
  const [search, setSearch] = useState(q),
    [tagOpen, setTagOpen] = useState(false);
  useEffect(() => {
    setSearch(q);
  }, [q]);
  useEffect(() => {
    if (albumIndex || search === q) return;
    const timer = setTimeout(
      () =>
        setParams(
          (p) => {
            const n = new URLSearchParams(p);
            if (search) n.set("q", search);
            else n.delete("q");
            return n;
          },
          { replace: true },
        ),
      250,
    );
    return () => clearTimeout(timer);
  }, [albumIndex, search, q, setParams]);
  const filters: Filters = useMemo(
    () => ({
      scope,
      kind,
      sort,
      q,
      album,
      albumId,
      exactAlbum,
      tags,
      favorites: section === "/favorites",
    }),
    [scope, kind, sort, q, album, albumId, exactAlbum, tags, section],
  );
  const result = useMediaInfiniteQuery(albumIndex ? skipToken : filters);
  const items = useMemo(
    () => result.currentData?.pages.flatMap((p) => p.items) ?? [],
    [result.currentData],
  );
  const total = result.currentData?.pages[0]?.total,
    selected = albumIndex ? null : params.get("item");
  const detail = useItemQuery(
    selected && !items.some((i) => i.id === selected) ? selected : skipToken,
  );
  const shown = useMemo(
    () =>
      selected && !items.some((i) => i.id === selected) && detail.currentData
        ? [...items, detail.currentData]
        : items,
    [detail.currentData, items, selected],
  );
  const changeItem = (id: string | null) => {
    if (id === selected) return;
    const depth = state?.galleryViewerDepth;
    const hasOpener = Number.isSafeInteger(depth) && depth > 0;
    if (!id && hasOpener) {
      void navigate(-depth);
      return;
    }
    const next = new URLSearchParams(params);
    next.delete("panel");
    if (id) next.set("item", id);
    else next.delete("item");
    // A directly opened photo has no Gallery entry to return to.
    const nextDepth = selected ? (hasOpener ? depth + 1 : 0) : 1;
    setParams(next, {
      replace: !id,
      preventScrollReset: true,
      state: id && nextDepth ? { galleryViewerDepth: nextDepth } : null,
    });
  };
  const sentinel = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (
      !sentinel.current ||
      !result.hasNextPage ||
      result.isFetching ||
      result.isError ||
      !window.IntersectionObserver ||
      selected
    )
      return;
    const observer = new IntersectionObserver(
      ([e]) => {
        if (e.isIntersecting) void result.fetchNextPage();
      },
      { rootMargin: "280px" },
    );
    observer.observe(sentinel.current);
    return () => observer.disconnect();
  }, [
    result.hasNextPage,
    result.isFetching,
    result.fetchNextPage,
    result.isError,
    selected,
  ]);
  const changeTags = (next: string[]) =>
    setParams(
      (p) => {
        const n = new URLSearchParams(p);
        n.delete("tag");
        next.forEach((t) => n.append("tag", t));
        return n;
      },
      { replace: true },
    );
  const header = (
    <div className="page-head">
      <div className="inline">
        {album && (
          <IconButton
            component={Link}
            to={section + "?view=albums"}
            aria-label="Back to albums"
          >
            <ArrowBack />
          </IconButton>
        )}
        <Typography variant="h4" component="h1">
          {title}
        </Typography>
      </div>
      <div className="inline">
        {!albumIndex && total !== undefined && (
          <Typography color="text.secondary" variant="body2">
            {total.toLocaleString()} {total === 1 ? "item" : "items"}
          </Typography>
        )}
        {scopedLibrary && (
          <ToggleButtonGroup
            exclusive
            size="small"
            aria-label="Library view"
            value={albumView ? "albums" : "full"}
            onChange={(_, value: "full" | "albums" | null) => {
              if (!value) return;
              const next = new URLSearchParams(params);
              if (value === "albums") next.set("view", value);
              else next.delete("view");
              for (const key of ["album", "albumId", "direct", "item", "panel", "find"]) {
                next.delete(key);
              }
              setParams(next);
            }}
          >
            <ToggleButton value="full">Full view</ToggleButton>
            <ToggleButton value="albums">Album view</ToggleButton>
          </ToggleButtonGroup>
        )}
      </div>
    </div>
  );
  if (albumIndex && scope !== "all") {
    return (
      <>
        {header}
        <Suspense fallback={<Skeleton variant="rounded" height={160} />}>
          <Albums key={scope} scope={scope} />
        </Suspense>
      </>
    );
  }
  return (
    <>
      {header}
      {album && scope !== "all" && (
        <AlbumTree
          id={albumId}
          name={album}
          scope={scope}
          direct={exactAlbum}
          onDirect={(value) =>
            setParams((p) => {
              const next = new URLSearchParams(p);
              if (value) next.set("direct", "1");
              else next.delete("direct");
              return next;
            })
          }
        />
      )}
      <div className="toolbar">
        <TextField
          className="search"
          sx={{ flex: "1 1 240px" }}
          label="Search media"
          type="search"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          slotProps={{
            input: {
              startAdornment: (
                <InputAdornment position="start">
                  <Search fontSize="small" />
                </InputAdornment>
              ),
            },
          }}
        />
        <TextField
          select
          label="Type"
          value={kind}
          sx={{ minWidth: 108 }}
          onChange={(e) => dispatch(setKind(e.target.value as Kind))}
        >
          {Object.entries({
            all: "All media",
            image: "Photos",
            video: "Videos",
          }).map(([k, v]) => (
            <MenuItem key={k} value={k}>
              {v}
            </MenuItem>
          ))}
        </TextField>
        <TextField
          select
          label="Sort"
          value={sort}
          sx={{ minWidth: 140 }}
          onChange={(e) => changeSort(e.target.value as Sort)}
        >
          {Object.entries(sortLabels).map(([k, v]) => (
            <MenuItem value={k} key={k}>
              {v}
            </MenuItem>
          ))}
        </TextField>
        <Button
          startIcon={<FilterAltOutlined />}
          variant={tags.length ? "contained" : "outlined"}
          onClick={() => setTagOpen(true)}
        >
          Tags{tags.length ? " (" + tags.length + ")" : ""}
        </Button>
      </div>
      {tags.length > 0 && (
        <Box className="inline" sx={{ mb: 2 }}>
          {tags.map((t) => (
            <Chip
              key={t}
              label={t}
              onDelete={() => changeTags(tags.filter((v) => v !== t))}
            />
          ))}
        </Box>
      )}
      {result.isError && (
        <Alert
          severity="error"
          action={<Button onClick={() => result.refetch()}>Retry</Button>}
        >
          {errorText(result.error)}
        </Alert>
      )}
      <div className="media-grid">
        {(search !== q || !result.currentData) && !result.isError
          ? Array.from({ length: 12 }, (_, i) => (
              <Skeleton key={i} variant="rounded" height={168} />
            ))
          : items.map((item) => (
              <MediaCard
                key={item.id}
                item={item}
                open={() => changeItem(item.id)}
              />
            ))}
      </div>
      {total === 0 && (
        <Paper variant="outlined" className="empty">
          <PhotoLibraryOutlined />
          <Typography variant="h6">
            {q || tags.length || kind !== "all"
              ? "No matching media"
              : pathname === "/favorites"
                ? "No favorites yet"
                : "No media here yet"}
          </Typography>
          <Typography color="text.secondary" variant="body2">
            {q || tags.length || kind !== "all"
              ? "Try changing your search or filters."
              : pathname === "/favorites"
                ? "Tap a heart on a photo or video to save it here."
                : "Open Library tools to scan configured folders."}
          </Typography>
        </Paper>
      )}
      <div ref={sentinel} style={{ textAlign: "center", padding: "12px 0" }}>
        {result.hasNextPage && (
          <Button
            onClick={() => result.fetchNextPage()}
            disabled={result.isFetching}
          >
            {result.isFetching ? "Loading…" : "Load more"}
          </Button>
        )}
      </div>
      {tagOpen && (
        <TagFilters
          filters={filters}
          change={changeTags}
          close={() => setTagOpen(false)}
        />
      )}
      {selected && shown.some((i) => i.id === selected) && (
        <Suspense fallback={<CircularProgress size={24} />}>
          <Viewer
            items={shown}
            id={selected}
            close={() => changeItem(null)}
            change={changeItem}
            more={
              result.hasNextPage && !result.isFetching
                ? () => {
                    void result.fetchNextPage();
                  }
                : undefined
            }
          />
        </Suspense>
      )}
      {selected && detail.isError && (
        <Alert
          severity="warning"
          action={<Button onClick={() => changeItem(null)}>Close</Button>}
        >
          This item is unavailable.
        </Alert>
      )}
    </>
  );
};
