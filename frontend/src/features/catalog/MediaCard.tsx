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
import { useUnlocked } from "../../app/access";
import { useMediaActions } from "./useMediaActions";
import { describeMediaDate } from "./mediaDate";
import { mediaUrl, mediaTime, type MediaItem } from "./types";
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
  sectionName,
}: {
  sectionName: string;
  item: MediaItem;
  open: () => void;
}) => {
  const actions = useMediaActions();
  const unlocked = useUnlocked();
  const date = describeMediaDate(item);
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
            component="div"
            className="card-meta"
          >
            {date && (
              <time dateTime={date.value} title={date.label + " · " + date.detail}>
                {date.day}
              </time>
            )}
            <span className="ellip" title={item.album || sectionName}>
              {item.album || sectionName}
            </span>
          </Typography>
        </div>
      </CardActionArea>
      {unlocked && <Tooltip title={item.favorite ? "Remove favorite" : "Add favorite"}>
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
      </Tooltip>}
    </Card>
  );
};
