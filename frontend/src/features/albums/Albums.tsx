import { useState } from "react";
import { Link } from "react-router-dom";
import {
  Alert,
  Button,
  Card,
  CardActionArea,
  Paper,
  Skeleton,
  TextField,
  Typography,
} from "@mui/material";
import { useSummaryQuery, errorText } from "../../app/api";
import { Cover } from "../catalog/MediaCard";
const Albums = ({ comics = false }: { comics?: boolean }) => {
  const { data, isLoading, isError, error, refetch } = useSummaryQuery({
      scope: comics ? "comics" : "nsfw",
      ...(comics ? { kind: "image" as const } : {}),
    }),
    [query, setQuery] = useState("");
  const all = (comics ? data?.comicsAlbums : data?.albums) ?? [],
    albums = all.filter((a) =>
      a.name.toLowerCase().includes(query.toLowerCase()),
    );
  return (
    <>
      <div className="page-head">
        <Typography variant="h4" component="h1">
          {comics ? "Comics" : "Albums"}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          {all.length} albums
        </Typography>
      </div>
      <TextField
        type="search"
        label="Find an album"
        value={query}
        onChange={(e) => setQuery(e.target.value)}
        sx={{ mb: 2, width: "min(100%,360px)" }}
      />
      {isError ? (
        <Alert
          severity="error"
          action={<Button onClick={refetch}>Retry</Button>}
        >
          {errorText(error)}
        </Alert>
      ) : (
        <div className="media-grid">
          {isLoading
            ? Array.from({ length: 8 }, (_, i) => (
                <Skeleton key={i} variant="rounded" height={180} />
              ))
            : albums.map((a) => (
                <Card variant="outlined" className="media-card" key={a.name}>
                  <CardActionArea
                    component={Link}
                    to={
                      (comics ? "/comics/" : "/albums/") +
                      encodeURIComponent(a.name)
                    }
                  >
                    <Cover row={{ id: a.cover, mtime: a.mtime }} />
                    <div className="card-caption">
                      <strong className="ellip">{a.name}</strong>
                      <Typography variant="caption" color="text.secondary">
                        {a.count} {comics ? "pages" : "items"}
                      </Typography>
                    </div>
                  </CardActionArea>
                </Card>
              ))}
        </div>
      )}
      {data && !albums.length && (
        <Paper variant="outlined" className="empty">
          {query
            ? "No matching albums."
            : comics
              ? "Add images to a subfolder in Comics to create an album."
              : "Folders in your NSFW library appear here as albums."}
        </Paper>
      )}
    </>
  );
};
export default Albums;
