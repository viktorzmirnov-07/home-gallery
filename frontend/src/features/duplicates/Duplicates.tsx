import { useCallback, useEffect, useRef, useState } from "react";
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  LinearProgress,
  MenuItem,
  Paper,
  Skeleton,
  TextField,
  Typography,
} from "@mui/material";
import {
  Close,
  CompareOutlined,
  SkipNextOutlined,
  Undo,
} from "@mui/icons-material";
import {
  errorText,
  useDupesQuery,
  useItemQuery,
  useJobMutation,
  useTrashMutation,
  useUndoMutation,
} from "../../app/api";
import { mediaUrl, type DuplicateGroup } from "../catalog/types";
import { keepSide, openGroup, type Review } from "./review";
const Side = ({
  id,
  side,
  onLoad,
  keep,
  disabled,
}: {
  id: string;
  side: "left" | "right";
  onLoad: (id: string, originalReadOnly: boolean) => void;
  keep: () => void;
  disabled: boolean;
}) => {
  const result = useItemQuery(id),
    item = result.currentData,
    [failed, setFailed] = useState(false),
    [tryNumber, setTryNumber] = useState(0);
  const src = item
    ? mediaUrl(item, item.kind === "image" ? "view" : "thumb") +
      (tryNumber ? "&retry=" + tryNumber : "")
    : "";
  return (
    <Paper variant="outlined" sx={{ overflow: "hidden", minWidth: 0 }}>
      {result.isError ? (
        <Alert severity="error">{errorText(result.error)}</Alert>
      ) : !item ? (
        <Skeleton variant="rectangular" height={180} />
      ) : (
        <>
          {failed ? (
            <Alert
              severity="warning"
              action={
                <Button
                  onClick={() => {
                    setFailed(false);
                    setTryNumber(tryNumber + 1);
                  }}
                >
                  Retry
                </Button>
              }
            >
              Preview unavailable
            </Alert>
          ) : (
            <img
              className="dupe-image"
              alt={item.name}
              src={src}
              onLoad={() => onLoad(id, !!item.originalReadOnly)}
              onError={() => setFailed(true)}
            />
          )}
          <div className="dupe-footer">
            <strong>{item.name}</strong>
            {item.originalReadOnly && (
              <Typography variant="caption" color="warning.main">
                Read-only original
              </Typography>
            )}
            <Typography
              variant="caption"
              sx={{ overflowWrap: "anywhere" }}
              color="text.secondary"
            >
              {item.rel} · {Math.max(1, Math.round(item.size / 1024))} KB
            </Typography>
            <Button variant="outlined" onClick={keep} disabled={disabled}>
              Keep {side}
            </Button>
          </div>
        </>
      )}
    </Paper>
  );
};
const Comparison = ({
  groups,
  close,
}: {
  groups: DuplicateGroup[];
  close: () => void;
}) => {
  const [review, setReview] = useState(() => openGroup(groups)),
    [recovery, setRecovery] = useState<{
      token: string;
      previous: Review;
    } | null>(null);
  const [loaded, setLoaded] = useState<Record<string, boolean>>({}),
    [failure, setFailure] = useState(""),
    [trash, trashState] = useTrashMutation(),
    [undo, undoState] = useUndoMutation(),
    lock = useRef(false);
  const ready = !!review && review.left in loaded && review.right in loaded,
    busy = trashState.isLoading || undoState.isLoading;
  const keep = useCallback(
    async (side: "left" | "right") => {
      if (
        !review ||
        !ready ||
        lock.current ||
        loaded[side === "left" ? review.right : review.left]
      )
        return;
      lock.current = true;
      setFailure("");
      try {
        const { token } = await trash(
          side === "left" ? review.right : review.left,
        ).unwrap();
        setRecovery({ token, previous: review });
        setReview(keepSide(groups, review, side));
      } catch (e) {
        setFailure(errorText(e));
      } finally {
        lock.current = false;
      }
    },
    [review, ready, groups, trash, loaded],
  );
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if (e.repeat || e.altKey || e.ctrlKey || e.metaKey) return;
      if (e.key === "ArrowLeft" || e.key === "ArrowRight") {
        e.preventDefault();
        void keep(e.key === "ArrowLeft" ? "left" : "right");
      }
    };
    window.addEventListener("keydown", key);
    return () => window.removeEventListener("keydown", key);
  }, [keep]);
  const onLoad = useCallback(
    (id: string, originalReadOnly: boolean) =>
      setLoaded((v) =>
        v[id] === originalReadOnly ? v : { ...v, [id]: originalReadOnly },
      ),
    [],
  );
  return (
    <Dialog
      open
      fullWidth
      maxWidth="lg"
      onClose={() => {
        if (!busy) close();
      }}
    >
      <DialogTitle>
        <div className="section-head" style={{ margin: 0 }}>
          <span>{review ? "Compare duplicates" : "Review complete"}</span>
          <IconButton
            aria-label="Close comparison"
            disabled={busy}
            onClick={close}
          >
            <Close />
          </IconButton>
        </div>
      </DialogTitle>
      <DialogContent dividers>
        {review ? (
          <>
            <Typography variant="body2" color="text.secondary" sx={{ mb: 1.5 }}>
              Group {review.group + 1} of {groups.length} · Keep one and move
              the other to trash.
            </Typography>
            <div className="comparison">
              {(["left", "right"] as const).map((side) => (
                <Side
                  key={review[side]}
                  id={review[side]}
                  side={side}
                  onLoad={onLoad}
                  keep={() => keep(side)}
                  disabled={
                    !ready ||
                    busy ||
                    loaded[side === "left" ? review.right : review.left]
                  }
                />
              ))}
            </div>
          </>
        ) : (
          <Typography>No more pairs in this review.</Typography>
        )}
        {failure && <Alert severity="error">{failure}</Alert>}
      </DialogContent>
      <DialogActions>
        <Button
          startIcon={<Undo />}
          disabled={!recovery || busy}
          onClick={async () => {
            if (!recovery || lock.current) return;
            lock.current = true;
            try {
              await undo(recovery.token).unwrap();
              setReview(recovery.previous);
              setRecovery(null);
              setFailure("");
            } catch (e) {
              setFailure(errorText(e));
            } finally {
              lock.current = false;
            }
          }}
        >
          Undo
        </Button>
        {review && (
          <Button
            endIcon={<SkipNextOutlined />}
            disabled={busy}
            onClick={() => setReview(openGroup(groups, review.group + 1))}
          >
            Next group
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
};
const Duplicates = () => {
  const { data, currentData, isLoading, error, refetch } = useDupesQuery(
      undefined,
      { pollingInterval: 3500, skipPollingIfUnfocused: true },
    ),
    [start, request] = useJobMutation();
  const [scope, setScope] = useState("all"),
    [limit, setLimit] = useState(() => {
      try {
        return (
          Number(localStorage.getItem("home-gallery-duplicate-match")) || 95
        );
      } catch {
        return 95;
      }
    }),
    [snapshot, setSnapshot] = useState<DuplicateGroup[] | null>(null);
  const valid = Number.isFinite(limit) && limit >= 80 && limit <= 100,
    groups = currentData?.groups ?? [];
  return (
    <>
      <div className="page-head">
        <Typography variant="h4" component="h1">
          Duplicates
        </Typography>
        {data && (
          <Typography variant="body2" color="text.secondary">
            {groups.length} groups
          </Typography>
        )}
      </div>
      <Paper variant="outlined" className="pane">
        <Typography variant="h6" sx={{ mb: 2 }}>
          Scan for duplicates
        </Typography>
        <div className="toolbar" style={{ margin: 0 }}>
          <TextField
            select
            label="Library"
            sx={{ minWidth: 135 }}
            value={scope}
            onChange={(e) => setScope(e.target.value)}
            disabled={data?.active}
          >
            {["all", "sfw", "nsfw"].map((s) => (
              <MenuItem value={s} key={s}>
                {s === "all"
                  ? "All folders"
                  : s === "sfw"
                    ? "All media"
                    : "NSFW"}
              </MenuItem>
            ))}
          </TextField>
          <TextField
            type="number"
            label="Minimum match (%)"
            value={Number.isNaN(limit) ? "" : limit}
            error={!valid}
            slotProps={{ htmlInput: { min: 80, max: 100 } }}
            onChange={(e) =>
              setLimit(e.target.value === "" ? NaN : Number(e.target.value))
            }
            disabled={data?.active}
            sx={{ width: 165 }}
          />
          {data?.active ? (
            <Button
              variant="outlined"
              disabled={request.isLoading || data.stop}
              onClick={() => start({ path: "duplicates/stop" })}
            >
              Stop scan
            </Button>
          ) : (
            <Button
              variant="contained"
              disabled={!valid || request.isLoading}
              onClick={() => {
                try {
                  localStorage.setItem(
                    "home-gallery-duplicate-match",
                    String(limit),
                  );
                } catch {
                  /* Optional preference */
                }
                void start({
                  path: "duplicates/start",
                  body: { scope, threshold: limit },
                });
              }}
            >
              Scan library
            </Button>
          )}
        </div>
        {data?.message && (
          <Typography variant="body2" color="text.secondary" sx={{ mt: 1.5 }}>
            {data.message}
          </Typography>
        )}
        {data?.active && <LinearProgress sx={{ mt: 1 }} />}
      </Paper>
      {(error || request.error) && (
        <Alert
          severity="error"
          action={<Button onClick={refetch}>Retry</Button>}
        >
          {errorText(error || request.error)}
        </Alert>
      )}
      <div className="section-head">
        <Typography variant="h6">Matched groups</Typography>
        {groups.length > 0 && (
          <Button
            startIcon={<CompareOutlined />}
            onClick={() => setSnapshot(groups)}
          >
            Review all
          </Button>
        )}
      </div>
      {isLoading ? (
        <Skeleton variant="rounded" height={110} />
      ) : groups.length ? (
        <div className="stack">
          {groups.map((g, i) => (
            <Paper variant="outlined" className="pane" key={g.ids.join(",")}>
              <div className="section-head" style={{ margin: 0 }}>
                <div className="inline">
                  <Typography sx={{ fontWeight: 600 }}>
                    Group {i + 1}
                  </Typography>
                  <Chip
                    label={
                      g.type === "exact"
                        ? "Identical"
                        : g.match + "% visual match"
                    }
                  />
                  <Typography variant="body2" color="text.secondary">
                    {g.ids.length} files
                  </Typography>
                </div>
                <Button onClick={() => setSnapshot([g])}>Compare</Button>
              </div>
            </Paper>
          ))}
        </div>
      ) : (
        <Paper variant="outlined" className="empty">
          <CompareOutlined />
          <Typography variant="body1">No duplicate groups to review</Typography>
        </Paper>
      )}
      {snapshot && (
        <Comparison groups={snapshot} close={() => setSnapshot(null)} />
      )}
    </>
  );
};
export default Duplicates;
