import { useEffect, useRef, useState, lazy, Suspense, type ReactNode } from "react";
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
  MenuBookOutlined,
  LayersOutlined,
  BuildOutlined,
  Menu,
  Close,
  SettingsOutlined,
  VisibilityOffOutlined,
} from "@mui/icons-material";
import { galleryApi, useJobsQuery, useSummaryQuery, useUndoMutation, errorText } from "./api";
import { notice, useAppDispatch, useAppSelector } from "./store";
import { LockOpenOutlined, LockOutlined } from "@mui/icons-material";
import { GalleryAccess } from "./access";
import { galleryPath } from "../features/catalog/types";
import { startRoute } from "./startRoute";
import { useSessionQuery } from "../features/settings/settingsApi";
import { sectionPath } from "../features/catalog/types";
import { Library } from "../features/catalog/Library";
const Albums = lazy(() => import("../features/albums/Albums"));
const Comics = lazy(() => import("../features/albums/ComicReader"));
const Duplicates = lazy(() => import("../features/duplicates/Duplicates"));
const Tools = lazy(() => import("../features/jobs/Tools"));
const Settings = lazy(() => import("../features/settings/Settings"));

const utilityLinks = [
  { to: "/duplicates", label: "Duplicates", icon: LayersOutlined },
  { to: "/tools", label: "Library tools", icon: BuildOutlined },
  { to: "/settings", label: "Settings", icon: SettingsOutlined },
];
const PublicAlbum = ({ scope, children }: { scope: string; children: ReactNode }) => {
  const location = useLocation();
  const { album: comic } = useParams();
  const params = new URLSearchParams(location.search);
  const name = comic ?? (params.get("view") === "albums" ? params.get("album") : null);
  const id = params.get("albumId");
  const { currentData, error, refetch } = useSummaryQuery({ scope }, { skip: !name });
  if (!name) return children;
  if (error) return <Alert severity="error" action={<Button onClick={refetch}>Retry</Button>}>{errorText(error)}</Alert>;
  if (!currentData) return <Skeleton variant="rounded" height={140} />;
  const albums = scope === "comics" ? currentData.comicsAlbums : currentData.albums;
  const available = albums.some(a => (!a.scope || a.scope === scope) && a.name === name && (!id || a.albumId === id));
  if (available) return children;
  return <Alert severity="info">This album is unavailable in public view.</Alert>;
};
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
  const { data: session, error: sectionError, refetch: retrySections } = useSessionQuery(undefined, {
    refetchOnFocus: true,
  });
  const sections = session?.sections;
  const unlocked = session?.unlocked === true;
  const unlockUrl = galleryPath("auth/login") + "?" + new URLSearchParams({ next: window.location.pathname + location.search });
  const lockGallery = async () => {
    try {
      const response = await fetch(galleryPath("auth/logout"), { method: "POST" });
      if (!response.ok) throw new Error();
    } catch {
      dispatch(notice({ text: "Could not lock Gallery. Try again.", error: true }));
      return;
    }
    try {
      localStorage.removeItem("home-gallery-route");
      localStorage.setItem("home-gallery-locked", String(Date.now()));
    } catch { /* Storage is optional. */ }
    window.location.replace(galleryPath(""));
  };
  useEffect(() => {
    const onLock = (event: StorageEvent) => {
      if (event.key === "home-gallery-locked") window.location.replace(galleryPath(""));
    };
    const restore = (event: PageTransitionEvent) => { if (event.persisted) window.location.reload(); };
    const conceal = (event: PageTransitionEvent) => {
      if (event.persisted) document.documentElement.style.visibility = "hidden";
    };
    window.addEventListener("storage", onLock);
    window.addEventListener("pageshow", restore);
    window.addEventListener("pagehide", conceal);
    return () => {
      window.removeEventListener("storage", onLock);
      window.removeEventListener("pageshow", restore);
      window.removeEventListener("pagehide", conceal);
    };
  }, []);
  const priorAccess = useRef<boolean | undefined>(undefined);
  useEffect(() => {
    if (!session) return;
    if (priorAccess.current !== undefined && priorAccess.current !== session.unlocked)
      window.location.replace(galleryPath(""));
    priorAccess.current = session.unlocked;
  }, [session]);
  const sectionLinks = (sections ?? []).map(({ id, name, visible }) => ({
    to: sectionPath(id), label: name, visible,
    icon: id === "comics" ? MenuBookOutlined : id === "nsfw" ? VisibilityOffOutlined : PhotoLibraryOutlined,
  }));
  const navigation = [...sectionLinks.filter(link => link.visible), ...(unlocked ? utilityLinks : [])];
  const firstSection = sectionLinks.find(link => link.visible)?.to;
  const previous = startRoute(localStorage);
  const previousPath = previous.split("?")[0];
  const wasHidden = sectionLinks.some(link =>
    !link.visible && (previousPath === link.to || previousPath.startsWith(link.to + "/")));
  const defaultRoute = firstSection ?? (unlocked ? "/settings/sections" : "/");
  const home = wasHidden || !unlocked ? defaultRoute : previous;
  const browse = (scope: string, page: ReactNode) => unlocked ? page : <PublicAlbum scope={scope}>{page}</PublicAlbum>;
  const pageName = [...sectionLinks, ...utilityLinks].find(link =>
    location.pathname === link.to || location.pathname.startsWith(link.to + "/"))?.label;
  const current = useAppSelector((s) => s.view.notice),
    [undo, undoState] = useUndoMutation();
  const { data: jobs } = useJobsQuery(undefined, {
    skip: !unlocked,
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
    document.title = (pageName ?? "Library") + " · Home Gallery";
  }, [pageName]);
  useEffect(() => {
    if (!unlocked || location.pathname === "/") return;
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
  }, [location.pathname, location.search, unlocked]);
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
        {session && (unlocked ? (
          <ListItemButton component="button" type="button" onClick={lockGallery} sx={{ width: "100%" }}>
            <ListItemIcon><LockOutlined fontSize="small" /></ListItemIcon>
            <ListItemText primary="Lock Gallery" />
          </ListItemButton>
        ) : (
          <ListItemButton component="a" href={unlockUrl}>
            <ListItemIcon><LockOpenOutlined fontSize="small" /></ListItemIcon>
            <ListItemText primary="Unlock Gallery" />
          </ListItemButton>
        ))}
      </List>
    </Box>
  );
  return (
    <GalleryAccess.Provider value={unlocked}>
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
          {sectionError ? <Alert severity="error" action={<Button onClick={retrySections}>Retry</Button>}>{errorText(sectionError)}</Alert>
            : !sections ? <Skeleton variant="rounded" height={140} /> : <Routes>
            <Route
              path="/"
              element={home === "/" ? <Alert severity="info">No public albums are available. <Button href={unlockUrl}>Unlock Gallery</Button></Alert> : <Navigate replace to={home} />}
            />
            <Route
              path="/sfw"
              element={<Navigate replace to={"/library" + location.search} />}
            />
            <Route path="/favorites" element={<Navigate replace to={firstSection ? firstSection + "?view=favorites" : defaultRoute} />} />
            {sections.map(section => (
              <Route
                key={section.id}
                path={sectionPath(section.id)}
                element={browse(section.id, section.id === "comics" && new URLSearchParams(location.search).get("view") !== "favorites"
                  ? <Albums comics title={section.name} />
                  : <Library sectionInfo={section} />)}
              />
            ))}
            <Route path="/albums/:album?" element={<LegacyAlbumRedirect />} />
            {sections.some(s => s.id === "comics") && <Route path="/comics/:album" element={browse("comics", <Comics />)} />}
            {unlocked && <>
            <Route path="/duplicates" element={<Duplicates />} />
            <Route path="/tools" element={<Tools />} />
            <Route path="/settings" element={<Settings />} />
            <Route path="/settings/sections" element={<Settings sections />} />
            <Route path="/settings/vision" element={<Settings vision />} />
            </>}
            <Route path="*" element={unlocked ? <Navigate replace to={defaultRoute} /> : (
              <Alert severity="info" action={<Button href={unlockUrl}>Unlock Gallery</Button>}>
                Unlock Gallery to open this page.
              </Alert>
            )} />
          </Routes>}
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
    </GalleryAccess.Provider>
  );
};
