import { useState } from "react";
import {
  Card,
  CardActionArea,
  IconButton,
  Tooltip,
  Typography,
} from "@mui/material";
import {
  Favorite,
  FavoriteBorder,
  ImageNotSupportedOutlined,
  PlayArrowRounded,
} from "@mui/icons-material";
import { useMediaActions } from "./useMediaActions";
import { mediaUrl, mediaTime, scopeLabels, type MediaItem } from "./types";
export const Cover = ({ row }: { row: Pick<MediaItem, "id" | "mtime"> }) => {
  const [failed, setFailed] = useState(false);
  return (
    <div className="cover">
      {failed ? (
        <div className="cover-placeholder">
          <ImageNotSupportedOutlined />
        </div>
      ) : (
        <img
          src={mediaUrl(row, "thumb")}
          loading="lazy"
          alt=""
          onError={() => setFailed(true)}
        />
      )}
    </div>
  );
};
export const MediaCard = ({
  item,
  open,
}: {
  item: MediaItem;
  open: () => void;
}) => {
  const actions = useMediaActions();
  return (
    <Card className="media-card" variant="outlined">
      <CardActionArea onClick={open} aria-label={"Open " + item.name}>
        <div style={{ position: "relative" }}>
          <Cover row={item} />
          {item.kind === "video" && (
            <span className="duration">
              <PlayArrowRounded sx={{ fontSize: 16 }} />
              {mediaTime(item.duration) || "Video"}
            </span>
          )}
        </div>
        <div className="card-caption">
          <strong className="ellip" title={item.name}>
            {item.name}
          </strong>
          <Typography
            variant="caption"
            color="text.secondary"
            className="ellip"
          >
            {item.album || scopeLabels[item.scope]}
          </Typography>
        </div>
      </CardActionArea>
      <Tooltip title={item.favorite ? "Remove favorite" : "Add favorite"}>
        <IconButton
          size="small"
          className="media-fav"
          aria-label={(item.favorite ? "Unfavorite " : "Favorite ") + item.name}
          aria-pressed={!!item.favorite}
          onClick={() => actions.favorite(item)}
          disabled={actions.busy}
        >
          {item.favorite ? (
            <Favorite fontSize="small" sx={{ color: "#ffadc0" }} />
          ) : (
            <FavoriteBorder fontSize="small" />
          )}
        </IconButton>
      </Tooltip>
    </Card>
  );
};
