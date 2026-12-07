import { Link } from "react-router-dom";
import { Card, CardActionArea, Typography } from "@mui/material";
import { useUnlocked } from "../../app/access";
import { AlbumAccess } from "./AlbumAccess";
import { FolderOutlined } from "@mui/icons-material";
import { Cover } from "../catalog/MediaCard";
import { sectionPath, type Album } from "../catalog/types";

export const albumLink = (album: Album, comics: boolean) => {
  const params = new URLSearchParams();
  if (!comics) {
    params.set("view", "albums");
    params.set("album", album.name);
  }
  if (album.albumId) params.set("albumId", album.albumId);
  const path = comics
    ? "/comics/" + encodeURIComponent(album.name)
    : sectionPath(album.scope ?? "sfw");
  return path + (params.size ? "?" + params : "");
};
export const AlbumGrid = ({
  albums,
  comics = false,
}: {
  albums: Album[];
  comics?: boolean;
}) => {
  const unlocked = useUnlocked();
  return (
  <div className="media-grid">
    {albums.map((a) => (
      <Card
        variant="outlined"
        className="media-card"
        key={a.albumId ?? (a.scope ?? "") + a.name}
      >
        <CardActionArea component={Link} to={albumLink(a, comics)}>
          {a.cover ? (
            <Cover row={{ id: a.cover, mtime: a.mtime }} />
          ) : (
            <div className="cover">
              <div className="cover-placeholder">
                <FolderOutlined sx={{ fontSize: 40 }} />
              </div>
            </div>
          )}
          <div className="card-caption">
            <strong className="ellip">{a.name}</strong>
            <Typography variant="caption" color="text.secondary">
              {a.count} {comics ? "page" : "item"}{a.count !== 1 && "s"}
            </Typography>
          </div>
        </CardActionArea>
        {unlocked && a.albumId && <AlbumAccess album={a} overlay />}
      </Card>
    ))}
  </div>
  );
};
