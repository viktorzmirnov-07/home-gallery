import { useState, useLayoutEffect } from "react";
import { Link, useParams, useSearchParams } from "react-router-dom";
import { Alert, Button, IconButton, Skeleton, Typography } from "@mui/material";
import { ArrowBack } from "@mui/icons-material";
import { useComicQuery, errorText } from "../../app/api";
import { mediaUrl, type MediaItem } from "../catalog/types";
const positions = new Map<string, number>();
const ComicPage = ({ item, eager }: { item: MediaItem; eager: boolean }) => {
  const [attempt, setAttempt] = useState(0),
    [failed, setFailed] = useState(false);
  return failed ? (
    <Alert
      severity="warning"
      action={
        <Button
          onClick={() => {
            setAttempt(attempt + 1);
            setFailed(false);
          }}
        >
          Retry
        </Button>
      }
    >
      Could not load {item.name}
    </Alert>
  ) : (
    <img
      className="comic-page"
      loading={eager ? "eager" : "lazy"}
      decoding="async"
      alt={item.name}
      src={mediaUrl(item) + (attempt ? "&retry=" + attempt : "")}
      onError={() => setFailed(true)}
    />
  );
};
const ComicReader = () => {
  const { album = "" } = useParams(),
    [params] = useSearchParams(),
    albumId = params.get("albumId") || undefined,
    readerId = albumId ?? album,
    result = useComicQuery({ album, albumId });
  useLayoutEffect(() => {
    if (!result.data) return;
    const saved = positions.get(readerId) ?? 0;
    const reader = document.querySelector(".comic-stack");
    let observer: ResizeObserver | undefined;
    if (saved && reader && typeof ResizeObserver !== "undefined") {
      observer = new ResizeObserver(() => {
        window.scrollTo(0, saved);
        if (window.scrollY >= saved - 1) observer?.disconnect();
      });
      observer.observe(reader);
    } else window.scrollTo(0, saved);
    const cancel = () => observer?.disconnect();
    window.addEventListener("wheel", cancel, { once: true });
    window.addEventListener("touchstart", cancel, { once: true });
    return () => {
      positions.set(readerId, window.scrollY);
      observer?.disconnect();
      window.removeEventListener("wheel", cancel);
      window.removeEventListener("touchstart", cancel);
    };
  }, [readerId, !!result.data]);
  return (
    <>
      <div className="page-head">
        <div className="inline">
          <IconButton aria-label="Back to comics" component={Link} to="/comics">
            <ArrowBack />
          </IconButton>
          <Typography variant="h4" component="h1">
            {album}
          </Typography>
        </div>
        {result.data && (
          <Typography variant="body2" color="text.secondary">
            {result.data.length} pages
          </Typography>
        )}
      </div>
      {result.isLoading ? (
        <Skeleton variant="rounded" height="60vh" />
      ) : result.isError ? (
        <Alert
          severity="error"
          action={<Button onClick={result.refetch}>Retry</Button>}
        >
          {errorText(result.error)}
        </Alert>
      ) : (
        <div className="comic-stack">
          {result.data?.length ? (
            result.data.map((item, i) => (
              <ComicPage key={item.id} item={item} eager={i < 2} />
            ))
          ) : (
            <Alert severity="info">No images remain in this album.</Alert>
          )}
        </div>
      )}
    </>
  );
};
export default ComicReader;
