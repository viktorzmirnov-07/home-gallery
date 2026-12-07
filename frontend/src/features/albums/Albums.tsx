import { useState } from "react";

import {
  Alert,
  Button,
  Paper,
  Skeleton,
  TextField,
  Typography,
} from "@mui/material";
import { useSummaryQuery, errorText } from "../../app/api";
import { AlbumGrid } from "./AlbumGrid";
import { CreateNewFolderOutlined } from "@mui/icons-material";
import { SourceDialog } from "../settings/SourceDialog";

const Albums = ({ comics = false }: { comics?: boolean }) => {
  const { data, isLoading, isError, error, refetch } = useSummaryQuery({
      scope: comics ? "comics" : "all",
      ...(comics ? { kind: "image" as const } : {}),
    }),
    [query, setQuery] = useState(""),
    [adding, setAdding] = useState(false);
  const all = (comics ? data?.comicsAlbums : data?.albums) ?? [],
    albums = all.filter(
      (a) =>
        (query || comics || !a.parentId) &&
        a.name.toLowerCase().includes(query.trim().toLowerCase()),
    );
  return (
    <>
      <div className="page-head">
        <Typography variant="h4" component="h1">
          {comics ? "Comics" : "Albums"}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          {albums.length} {albums.length === 1 ? "album" : "albums"}
        </Typography>
      </div>
      <div className="toolbar">
        <TextField
          type="search"
          label="Find an album"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          sx={{ flex: "1 1 190px", maxWidth: 360 }}
        />
        {!comics && (
          <Button
            variant="outlined"
            startIcon={<CreateNewFolderOutlined />}
            onClick={() => setAdding(true)}
          >
            Add album folder
          </Button>
        )}
      </div>
      {adding && <SourceDialog kind="album" close={() => setAdding(false)} />}
      {isError ? (
        <Alert
          severity="error"
          action={<Button onClick={refetch}>Retry</Button>}
        >
          {errorText(error)}
        </Alert>
      ) : isLoading ? (
        <div className="media-grid">
          {Array.from({ length: 8 }, (_, i) => (
            <Skeleton key={i} variant="rounded" height={180} />
          ))}
        </div>
      ) : (
        <AlbumGrid albums={albums} comics={comics} />
      )}
      {data && !albums.length && (
        <Paper variant="outlined" className="empty">
          {query
            ? "No matching albums."
            : comics
              ? "Add images to a subfolder in Comics to create an album."
              : "Choose Add album folder to include a directory."}
        </Paper>
      )}
    </>
  );
};
export default Albums;
