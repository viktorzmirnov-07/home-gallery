import { Link } from "react-router-dom";
import { Card, CardActionArea, Typography } from "@mui/material";
import { FolderOutlined } from "@mui/icons-material";
import { Cover } from "../catalog/MediaCard";
import { scopeLabels, type Album } from "../catalog/types";

export const albumLink = (album: Album, comics: boolean) => {
  const params = new URLSearchParams();
  if (!comics) params.set("scope", album.scope ?? "nsfw");
  if (album.albumId) params.set("albumId", album.albumId);
  return (
    (comics ? "/comics/" : "/albums/") +
    encodeURIComponent(album.name) +
    (params.size ? "?" + params : "")
  );
};
export const AlbumGrid = ({
  albums,
  comics = false,
}: {
  albums: Album[];
  comics?: boolean;
}) => (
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
              {a.count} {comics ? "pages" : "items"}
              {!comics && a.scope && " · " + scopeLabels[a.scope]}
            </Typography>
          </div>
        </CardActionArea>
      </Card>
    ))}
  </div>
);
