import { Link as RouterLink } from "react-router-dom";
import {
  Box,
  Breadcrumbs,
  Link,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from "@mui/material";
import { useSummaryQuery } from "../../app/api";
import { AlbumGrid, albumLink } from "./AlbumGrid";

export const AlbumTree = ({
  id,
  direct,
  onDirect,
}: {
  id: string;
  direct: boolean;
  onDirect: (value: boolean) => void;
}) => {
  const { data } = useSummaryQuery({ scope: "all" });
  const albums = data?.albums ?? [];
  const current = albums.find((a) => a.albumId === id);
  const children = albums.filter((a) => a.parentId === id);
  if (!current) return null;
  const byId = new Map(albums.map((a) => [a.albumId, a]));
  const ancestors: typeof albums = [];
  let parent = current.parentId;
  while (parent && byId.has(parent)) {
    const ancestor = byId.get(parent)!;
    if (ancestors.includes(ancestor)) break;
    ancestors.unshift(ancestor);
    parent = ancestor.parentId;
  }
  return (
    <Box sx={{ mb: 2 }}>
      <Breadcrumbs
        aria-label="Album path"
        sx={{ mb: 1.5, overflowWrap: "anywhere" }}
      >
        <Link
          underline="hover"
          color="inherit"
          component={RouterLink}
          to="/albums"
        >
          Albums
        </Link>
        {ancestors.map((a) => (
          <Link
            key={a.albumId}
            underline="hover"
            color="inherit"
            component={RouterLink}
            to={albumLink(a, false)}
          >
            {a.name}
          </Link>
        ))}
        <Typography color="text.primary">{current.name}</Typography>
      </Breadcrumbs>
      {children.length > 0 && (
        <>
          <Typography
            component="h2"
            variant="subtitle1"
            sx={{ mb: 1, fontWeight: 600 }}
          >
            Subalbums
          </Typography>
          <AlbumGrid albums={children} />
        </>
      )}
      {(children.length > 0 || direct) && (
        <ToggleButtonGroup
          size="small"
          aria-label="Album contents"
          exclusive
          value={direct ? "direct" : "all"}
          onChange={(_, value) => value && onDirect(value === "direct")}
          sx={{ mt: 1.75 }}
        >
          <ToggleButton value="all">Include subalbums</ToggleButton>
          <ToggleButton value="direct">This folder only</ToggleButton>
        </ToggleButtonGroup>
      )}
    </Box>
  );
};
