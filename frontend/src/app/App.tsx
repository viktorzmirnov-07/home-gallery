import { useEffect, useRef, useState, lazy, Suspense } from "react";
import {
  Navigate,
  NavLink,
  Route,
  Routes,
  useLocation,
  useParams,
} from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Divider,
  Drawer,
  IconButton,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  Snackbar,
  Typography,
  Skeleton,
} from "@mui/material";
import {
  CollectionsOutlined,
  PhotoLibraryOutlined,
  FavoriteBorder,
  MenuBookOutlined,
  LayersOutlined,
  BuildOutlined,
  Menu,
  Close,
  SettingsOutlined,
  VisibilityOffOutlined,
} from "@mui/icons-material";
import { galleryApi, useJobsQuery, useUndoMutation, errorText } from "./api";
import { notice, useAppDispatch, useAppSelector } from "./store";
import { startRoute } from "./startRoute";
import { Library } from "../features/catalog/Library";
const Albums = lazy(() => import("../features/albums/Albums"));
const Comics = lazy(() => import("../features/albums/ComicReader"));
const Duplicates = lazy(() => import("../features/duplicates/Duplicates"));
const Tools = lazy(() => import("../features/jobs/Tools"));
const Settings = lazy(() => import("../features/settings/Settings"));

const navigation = [
  { to: "/library", label: "All media", icon: PhotoLibraryOutlined },
  { to: "/favorites", label: "Favorites", icon: FavoriteBorder },
  { to: "/nsfw", label: "NSFW", icon: VisibilityOffOutlined },
  { to: "/comics", label: "Comics", icon: MenuBookOutlined },
  { to: "/duplicates", label: "Duplicates", icon: LayersOutlined },
  { to: "/tools", label: "Library tools", icon: BuildOutlined },
  { to: "/settings", label: "Settings", icon: SettingsOutlined },
];
const LegacyAlbumRedirect = () => {
  const { album } = useParams();
  const { search } = useLocation();
  const params = new URLSearchParams(search);
  const nsfw = params.get("scope") === "nsfw" || (album && !params.has("scope"));
  params.delete("scope");
  params.set("view", "albums");
  if (album) params.set("album", album);
  return <Navigate replace to={`${nsfw ? "/nsfw" : "/library"}?${params}`} />;
};
export const App = () => {
  const [open, setOpen] = useState(false),
    location = useLocation(),
    dispatch = useAppDispatch();
  const current = useAppSelector((s) => s.view.notice),
    [undo, undoState] = useUndoMutation();
  const { data: jobs } = useJobsQuery(undefined, {
    pollingInterval: 10000,
    skipPollingIfUnfocused: true,
  });
  const revision = useRef<number | undefined>(undefined);
  useEffect(() => {
    if (
      jobs &&
      revision.current !== undefined &&
      jobs.revision !== revision.current
    )
      dispatch(galleryApi.util.invalidateTags(["Catalog", "Duplicates"]));
    revision.current = jobs?.revision;
  }, [jobs, dispatch]);
  useEffect(() => {
    document.title =
      (navigation.find((n) => location.pathname.startsWith(n.to))?.label ??
        "Library") + " · Home Gallery";
  }, [location.pathname]);
  useEffect(() => {
    if (location.pathname === "/") return;
    const params = new URLSearchParams(location.search);
    params.delete("item");
    params.delete("panel");
    params.delete("review");
    try {
      localStorage.setItem(
        "home-gallery-route",
        location.pathname + (params.size ? "?" + params : ""),
      );
    } catch {
      /* Optional storage */
    }
  }, [location.pathname, location.search]);
  const nav = (
    <Box className="navigation">
      <Box className="brand">
        <CollectionsOutlined color="primary" />
        <Typography sx={{ fontWeight: 650 }}>Home Gallery</Typography>
        <IconButton
          className="mobile-only"
          aria-label="Close navigation"
          onClick={() => setOpen(false)}
        >
          <Close />
        </IconButton>
      </Box>
      <Divider />
      <List component="nav" aria-label="Gallery navigation">
        {navigation.map(({ to, label, icon: Icon }) => (
          <Box key={to}>
            {to === "/comics" || to === "/duplicates" ? (
              <Divider sx={{ my: 1 }} />
            ) : null}
            <ListItemButton
              component={NavLink}
              to={to}
              selected={location.pathname.startsWith(to)}
              onClick={() => setOpen(false)}
            >
              <ListItemIcon>
                <Icon fontSize="small" />
              </ListItemIcon>
              <ListItemText primary={label} />
            </ListItemButton>
          </Box>
        ))}
      </List>
    </Box>
  );
  return (
    <Box className="app">
      <Box component="aside" className="desktop-nav">
        {nav}
      </Box>
      <Drawer open={open} onClose={() => setOpen(false)}>
        {nav}
      </Drawer>
      <Box component="main" className="main">
        <Box className="mobile-brand">
          <IconButton
            aria-label="Open navigation"
            onClick={() => setOpen(true)}
          >
            <Menu />
          </IconButton>
          <CollectionsOutlined color="primary" fontSize="small" />
          <strong>Home Gallery</strong>
        </Box>
        <Suspense fallback={<Skeleton variant="rounded" height={140} />}>
          <Routes>
            <Route
              path="/"
              element={<Navigate replace to={startRoute(localStorage)} />}
            />
            <Route
              path="/sfw"
              element={<Navigate replace to={"/library" + location.search} />}
            />
            {["/library", "/favorites", "/nsfw"].map(
              (path) => (
                <Route key={path} path={path} element={<Library />} />
              ),
            )}
            <Route path="/albums/:album?" element={<LegacyAlbumRedirect />} />
            <Route path="/comics" element={<Albums comics />} />
            <Route path="/comics/:album" element={<Comics />} />
            <Route path="/duplicates" element={<Duplicates />} />
            <Route path="/tools" element={<Tools />} />
            <Route path="/settings" element={<Settings />} />
            <Route path="/settings/vision" element={<Settings vision />} />
            <Route path="*" element={<Navigate replace to="/library" />} />
          </Routes>
        </Suspense>
      </Box>
      <Snackbar
        open={!!current}
        key={current?.text + String(current?.token)}
        autoHideDuration={current?.token ? 12000 : 5500}
        onClose={(_, reason) => {
          if (reason !== "clickaway") dispatch(notice(null));
        }}
        sx={{ zIndex: 11000 }}
      >
        <Alert
          severity={current?.error ? "error" : "success"}
          action={
            current?.token ? (
              <Button
                color="inherit"
                disabled={undoState.isLoading}
                onClick={async () => {
                  try {
                    await undo(current.token!).unwrap();
                    dispatch(notice({ text: "Item restored" }));
                  } catch (e) {
                    dispatch(notice({ text: errorText(e), error: true }));
                  }
                }}
              >
                Undo
              </Button>
            ) : undefined
          }
        >
          {current?.text}
        </Alert>
      </Snackbar>
    </Box>
  );
};
