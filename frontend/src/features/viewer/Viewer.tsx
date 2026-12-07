import { useEffect, useMemo, useRef, useState } from "react";
import { useLocation, useNavigate, useSearchParams } from "react-router-dom";
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  ListItemIcon,
  Menu,
  MenuItem,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import {
  DeleteOutlined,
  DownloadOutlined,
  Favorite,
  FavoriteBorder,
  InfoOutlined,
  MoreHoriz,
  ViewCarouselOutlined,
  VisibilityOffOutlined,
  VisibilityOutlined,
} from "@mui/icons-material";
import Lightbox, {
  type Slide,
  type ThumbnailsRef,
} from "yet-another-react-lightbox";
import Zoom from "yet-another-react-lightbox/plugins/zoom";
import Thumbnails from "yet-another-react-lightbox/plugins/thumbnails";
import Fullscreen from "yet-another-react-lightbox/plugins/fullscreen";
import type {} from "yet-another-react-lightbox/plugins/video";
import "yet-another-react-lightbox/styles.css";
import "yet-another-react-lightbox/plugins/thumbnails.css";
import { mediaUrl, type MediaItem } from "../catalog/types";
import { useUnlocked } from "../../app/access";
import { useSessionQuery } from "../settings/settingsApi";
import { describeMediaDate } from "../catalog/mediaDate";
import { useMediaActions } from "../catalog/useMediaActions";
import { useMetadataMutation, errorText } from "../../app/api";
import { setStrip, useAppDispatch, useAppSelector } from "../../app/store";
import VideoPlayer from "./VideoPlayer";
type GallerySlide = Slide & { row: MediaItem };
const plugins = [Zoom, Thumbnails, Fullscreen];
const bytes = (n: number) =>
  n < 1024 * 1024
    ? Math.round(n / 1024) + " KB"
    : (n / 1024 / 1024).toFixed(1) + " MB";
const MediaDetails = ({
  item,
  close,
}: {
  item: MediaItem;
  close: () => void;
}) => {
  const { data: session } = useSessionQuery();
  const sections = session?.sections ?? [];
  const unlocked = useUnlocked();
  const [tags, setTags] = useState(item.customTags.join(", ")),
    [save, req] = useMetadataMutation();
  const date = describeMediaDate(item);
  const groups = [
    ...(!unlocked ? [["Custom tags", item.customTags] as const] : []),
    ["Folder", item.folderTags],
    ["Library", item.libraryTags.map(tag => sections.find(s => s.id === tag)?.name ?? tag)],
  ] as const;
  return (
    <Dialog open onClose={close} fullWidth maxWidth="xs" sx={{ zIndex: 10003 }}>
      <DialogTitle>Media details</DialogTitle>
      <DialogContent dividers>
        <Typography sx={{ overflowWrap: "anywhere", fontWeight: 600 }}>
          {item.name}
        </Typography>
        <Typography
          color="text.secondary"
          sx={{ overflowWrap: "anywhere", mb: date ? 0.5 : 2 }}
          variant="body2"
        >
          {item.rel} · {bytes(item.size)}
        </Typography>
        {date && (
          <Typography variant="body2" sx={{ mb: 2 }}>
            <Typography component="span" variant="inherit" color="text.secondary">
              {date.label}
            </Typography>
            {" · "}<time dateTime={date.value} title={date.value}>{date.detail}</time>
          </Typography>
        )}
        {unlocked && <TextField
          label="Custom tags"
          helperText="Separate tags with commas"
          value={tags}
          fullWidth
          multiline
          onChange={(e) => setTags(e.target.value)}
        />}
        {groups.map(
          ([label, values]) =>
            values.length > 0 && (
              <div key={label}>
                <Typography variant="subtitle2" sx={{ my: 1 }}>
                  {label}
                </Typography>
                <div className="inline">
                  {values.map((t) => (
                    <Chip key={t} label={t} />
                  ))}
                </div>
              </div>
            ),
        )}
        {req.isError && <Alert severity="error">{errorText(req.error)}</Alert>}
      </DialogContent>
      <DialogActions>
        <Button onClick={close}>Close</Button>
        {unlocked && <Button
          disabled={req.isLoading}
          onClick={async () => {
            try {
              await save({
                id: item.id,
                customTags: [
                  ...new Set(
                    tags
                      .split(",")
                      .map((t) => t.trim())
                      .filter(Boolean),
                  ),
                ],
              }).unwrap();
              close();
            } catch {
              /* Error displayed above. */
            }
          }}
        >
          Save tags
        </Button>}
      </DialogActions>
    </Dialog>
  );
};
const Viewer = ({
  items,
  id,
  close,
  change,
  more,
}: {
  items: MediaItem[];
  id: string;
  close: () => void;
  change: (id: string) => void;
  more?: () => void;
}) => {
  const unlocked = useUnlocked();
  const index = items.findIndex((i) => i.id === id),
    item = items[index],
    dispatch = useAppDispatch(),
    strip = useAppSelector((s) => s.view.strip),
    actions = useMediaActions();
  const [menu, setMenu] = useState<HTMLElement | null>(null),
    [confirmTrash, setConfirmTrash] = useState(false),
    [viewerReady, setViewerReady] = useState(false),
    [hidden, setHidden] = useState(false),
    stripRef = useRef<ThumbnailsRef>(null);
  const [params, setParams] = useSearchParams();
  const { state } = useLocation();
  const navigate = useNavigate();
  const detailsOpen = params.get("panel") === "details";
  const toggleDetails = (open: boolean) => {
    if (!open && state?.galleryDetailsOpener) {
      void navigate(-1);
      return;
    }
    const next = new URLSearchParams(params);
    if (open) next.set("panel", "details");
    else next.delete("panel");
    setParams(next, { replace: !open, state: { ...state, galleryDetailsOpener: open } });
  };
  const slides = useMemo<GallerySlide[]>(
    () =>
      items.map((row) =>
        row.kind === "video"
          ? {
              row,
              type: "video",
              poster: mediaUrl(row, "thumb"),
              sources: [{ src: mediaUrl(row, "play"), type: "video/mp4" }],
            }
          : { row, type: "image", src: mediaUrl(row), alt: row.name },
      ),
    [items],
  );
  const prefetch = useRef(new Set<string>()),
    controller = useRef<AbortController | null>(null);
  useEffect(() => () => controller.current?.abort(), [id]);
  useEffect(() => {
    if (index >= items.length - 2) more?.();
  }, [index, items.length, more]);
  const warm = () => {
    const connection = (
      navigator as Navigator & {
        connection?: { saveData?: boolean; effectiveType?: string };
      }
    ).connection;
    if (
      connection?.saveData ||
      /2g/.test(connection?.effectiveType ?? "") ||
      item.kind !== "image"
    )
      return;
    controller.current ??= new AbortController();
    if (controller.current.signal.aborted)
      controller.current = new AbortController();
    const signal = controller.current.signal;
    for (const neighbor of [items[index + 1], items[index - 1]]) {
      if (neighbor?.kind !== "image") continue;
      const url = mediaUrl(neighbor);
      if (prefetch.current.has(url)) continue;
      if (prefetch.current.size >= 4)
        prefetch.current.delete(prefetch.current.values().next().value!);
      prefetch.current.add(url);
      void fetch(url, {
        headers: { "X-Gallery-Prefetch": "1" },
        signal,
        priority: "low",
      })
        .then(async (r) => {
          if (r.ok) await r.arrayBuffer();
          else prefetch.current.delete(url);
        })
        .catch(() => prefetch.current.delete(url));
    }
  };
  const flipStrip = () => {
    if (strip) stripRef.current?.hide();
    else stripRef.current?.show();
    dispatch(setStrip(!strip));
  };
  const btn = (label: string, action: () => void, icon: React.ReactNode) => (
    <Tooltip key={label} title={label}>
      <IconButton aria-label={label} onClick={action}>
        {icon}
      </IconButton>
    </Tooltip>
  );
  return (
    <>
      <Lightbox
        open
        index={index}
        close={() => {
          if (!confirmTrash && !detailsOpen && !menu) close();
        }}
        slides={slides}
        plugins={plugins}
        className={hidden ? "viewer-hidden" : ""}
        carousel={{
          preload: 0,
          finite: true,
          imageProps: { fetchPriority: "high" },
        }}
        zoom={{ scrollToZoom: true, maxZoomPixelRatio: 4 }}
        thumbnails={{
          ref: stripRef,
          hidden: !strip,
          width: 65,
          height: 47,
          padding: 0,
          borderRadius: 4,
        }}
        controller={{ closeOnBackdropClick: false }}
        on={{
          // Mount the details dialog after the lightbox has made its existing siblings inert.
          entering: () => setViewerReady(true),
          view: ({ index: i }) => {
            if (items[i] && items[i].id !== id) change(items[i].id);
          },
        }}
        toolbar={{
          buttons: [
            unlocked && btn(
              item.favorite ? "Remove favorite" : "Add favorite",
              () => actions.favorite(item),
              item.favorite ? (
                <Favorite sx={{ color: "#ffadc0" }} />
              ) : (
                <FavoriteBorder />
              ),
            ),
            btn("Media details", () => toggleDetails(true), <InfoOutlined />),
            "zoom",
            "fullscreen",
            <Tooltip key="more" title="More actions">
              <IconButton
                aria-label="More actions"
                onClick={(e) => setMenu(e.currentTarget)}
              >
                <MoreHoriz />
              </IconButton>
            </Tooltip>,
            "close",
          ],
        }}
        render={{
          slide: ({ slide, offset }) => {
            const row = (slide as GallerySlide).row;
            if (row.kind === "video" && offset === 0)
              return (
                <VideoPlayer
                  key={row.id}
                  item={row}
                  navigate={(by) => {
                    if (items[index + by]) change(items[index + by].id);
                  }}
                />
              );
          },
          slideContainer: ({ slide, children }) => (
            <div
              style={{ display: "contents" }}
              onLoadCapture={(e) => {
                if (
                  (slide as GallerySlide).row.id === id &&
                  (e.target as HTMLImageElement).currentSrc ===
                    new URL(mediaUrl(item), location.href).href
                )
                  warm();
              }}
            >
              {children}
            </div>
          ),
          slideFooter: ({ slide }) => (
            <span className="viewer-title ellip">
              {(slide as GallerySlide).row.name}
            </span>
          ),
          thumbnail: ({ slide }) => (
            <img
              alt={(slide as GallerySlide).row.name}
              src={mediaUrl((slide as GallerySlide).row, "thumb")}
              style={{ width: "100%", height: "100%", objectFit: "cover" }}
            />
          ),
        }}
      />
      {hidden && (
        <div className="restore-control">
          <IconButton
            aria-label="Show controls"
            onClick={() => setHidden(false)}
          >
            <VisibilityOutlined />
          </IconButton>
        </div>
      )}
      <Menu
        sx={{ zIndex: 10002 }}
        open={!!menu}
        anchorEl={menu}
        onClose={() => setMenu(null)}
      >
        <MenuItem
          onClick={() => {
            flipStrip();
            setMenu(null);
          }}
        >
          <ListItemIcon>
            <ViewCarouselOutlined />
          </ListItemIcon>
          {strip ? "Hide" : "Show"} thumbnails
        </MenuItem>
        <MenuItem
          onClick={() => {
            setMenu(null);
            setHidden(true);
          }}
        >
          <ListItemIcon>
            <VisibilityOffOutlined />
          </ListItemIcon>
          Hide controls
        </MenuItem>
        <MenuItem
          component="a"
          href={mediaUrl(item, "original") + "&download=1"}
          download
          onClick={() => setMenu(null)}
        >
          <ListItemIcon>
            <DownloadOutlined />
          </ListItemIcon>
          Download original
        </MenuItem>
        {unlocked && <MenuItem
          disabled={item.originalReadOnly}
          onClick={() => {
            setMenu(null);
            setConfirmTrash(true);
          }}
        >
          <ListItemIcon>
            <DeleteOutlined color="error" />
          </ListItemIcon>
          {item.originalReadOnly ? "Original is read-only" : "Move to trash"}
        </MenuItem>}
      </Menu>
      {detailsOpen && viewerReady && (
        <MediaDetails key={id} item={item} close={() => toggleDetails(false)} />
      )}
      {confirmTrash && (
        <Dialog open sx={{ zIndex: 10003 }} onClose={() => setConfirmTrash(false)}>
          <DialogTitle>Move to trash?</DialogTitle>
          <DialogContent sx={{ overflowWrap: "anywhere" }}>
            {item.name}
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setConfirmTrash(false)}>Cancel</Button>
            <Button
              color="error"
              disabled={actions.busy}
              onClick={async () => {
                const next = items[index + 1] ?? items[index - 1];
                if (await actions.remove(item)) {
                  setConfirmTrash(false);
                  if (next) change(next.id);
                  else close();
                }
              }}
            >
              Move to trash
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </>
  );
};
export default Viewer;
