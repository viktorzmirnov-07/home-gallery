import { useState } from "react";
import { useSearchParams } from "react-router-dom";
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

const Albums = ({
  scope = "sfw",
  comics = false,
}: {
  scope?: "sfw" | "nsfw";
  comics?: boolean;
}) => {
  const { currentData, isFetching, isError, error, refetch } = useSummaryQuery(
    comics ? { scope: "comics", kind: "image" } : { scope },
  );
  const [params, setParams] = useSearchParams();
  const query = params.get("find") ?? "";
  const [adding, setAdding] = useState(false);
  const search = query.trim().toLowerCase();
  const all = comics ? currentData?.comicsAlbums : currentData?.albums;
  const albums = (all ?? []).filter(
    (a) =>
      (comics || a.scope === scope) &&
      (comics || search || !a.parentId) &&
      a.name.toLowerCase().includes(search),
  );
  const count = currentData && (
    <Typography variant="body2" color="text.secondary">
      {albums.length} {albums.length === 1 ? "album" : "albums"}
    </Typography>
  );
  return (
    <>
      {comics && (
        <div className="page-head">
          <Typography variant="h4" component="h1">
            Comics
          </Typography>
          {count}
        </div>
      )}
      <div className="toolbar">
        <TextField
          type="search"
          label="Find an album"
          value={query}
          onChange={(e) => {
            const next = new URLSearchParams(params);
            if (e.target.value) next.set("find", e.target.value);
            else next.delete("find");
            setParams(next, { replace: true });
          }}
          sx={{ flex: "1 1 190px", maxWidth: 360 }}
        />
        {!comics && (
          <>
            <Button
              variant="outlined"
              startIcon={<CreateNewFolderOutlined />}
              onClick={() => setAdding(true)}
            >
              Add album folder
            </Button>
            {count}
          </>
        )}
      </div>
      {adding && (
        <SourceDialog
          kind="album"
          initialScope={scope}
          close={() => setAdding(false)}
        />
      )}
      {isError ? (
        <Alert
          severity="error"
          action={<Button onClick={refetch}>Retry</Button>}
        >
          {errorText(error)}
        </Alert>
      ) : isFetching && !currentData ? (
        <div className="media-grid">
          {Array.from({ length: 8 }, (_, i) => (
            <Skeleton key={i} variant="rounded" height={180} />
          ))}
        </div>
      ) : (
        <AlbumGrid albums={albums} comics={comics} />
      )}
      {currentData && !isError && !albums.length && (
        <Paper variant="outlined" className="empty">
          {search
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
