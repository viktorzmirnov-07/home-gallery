import { useState } from "react";
import {
  Link as RouterLink,
  Navigate,
  useLocation,
  useNavigate,
} from "react-router-dom";
import { AccountTreeOutlined } from "@mui/icons-material";
import {
  Box,
  Breadcrumbs,
  Button,
  Link,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from "@mui/material";
import { useUnlocked } from "../../app/access";
import { useSummaryQuery } from "../../app/api";
import { sectionPath, type Album } from "../catalog/types";
import { SourceDialog } from "../settings/SourceDialog";
import { useSourcesQuery, type Source } from "../settings/settingsApi";
import { AlbumAccess } from "./AlbumAccess";
import { AlbumGrid, albumLink } from "./AlbumGrid";
import { childFolderPath, resolveAlbumBookmark } from "./albumBookmarks";

export const AlbumTree = ({
  id,
  name,
  scope,
  direct,
  onDirect,
}: {
  id?: string;
  name: string;
  scope: string;
  direct: boolean;
  onDirect: (value: boolean) => void;
}) => {
  const { currentData } = useSummaryQuery({ scope });
  const unlocked = useUnlocked();
  const { data: sources } = useSourcesQuery(undefined, { skip: !unlocked });
  const [editing, setEditing] = useState(false);
  const navigate = useNavigate();
  const location = useLocation();
  const albumLocation = (target: Album) => {
    const params = new URLSearchParams(location.search);
    params.set("album", target.name);
    if (target.albumId) params.set("albumId", target.albumId);
    return { pathname: location.pathname, search: params.toString() };
  };
  const current = resolveAlbumBookmark(
    scope,
    name,
    id,
    currentData?.albums ?? [],
    sources?.sources,
  );
  if (!current) return null;
  if (current.albumId !== id || current.name !== name) {
    return (
      <Navigate replace to={albumLocation(current)} state={location.state} />
    );
  }
  const albums = (currentData?.albums ?? []).filter((a) => a.scope === scope);
  const children = albums.filter((a) => a.parentId === id);
  const byId = new Map(albums.map((a) => [a.albumId, a]));
  const ancestors: typeof albums = [];
  let parent = current.parentId;
  while (parent && byId.has(parent)) {
    const ancestor = byId.get(parent)!;
    if (ancestors.includes(ancestor)) break;
    ancestors.unshift(ancestor);
    parent = ancestor.parentId;
  }
  const root = ancestors[0] ?? current;
  const owner = sources?.sources.find(
    (s) =>
      s.active &&
      s.scope === scope &&
      (s.kind === "album"
        ? root.albumId === `${s.id}:`
        : scope !== "sfw" && root.albumId === `${s.id}:${root.name}`),
  );
  // Grouped scan roots group their immediate folders as flat albums.
  const folder =
    owner?.kind === "root"
      ? {
          scope: owner.scope,
          path: childFolderPath(owner.path, root.name),
          name: root.name,
          depth: 0,
        }
      : owner;
  const showSavedAlbum = (saved: Source) => {
    const target =
      owner?.kind === "root"
        ? { ...root, name: saved.name, albumId: `${saved.id}:` }
        : (ancestors[saved.depth] ?? current);
    if (target.albumId !== id)
      navigate(albumLocation(target), { replace: true, state: location.state });
  };
  return (
    <Box sx={{ mb: 2 }}>
      <Box
        sx={{
          display: "flex",
          flexWrap: "wrap",
          alignItems: "center",
          justifyContent: "space-between",
          gap: 1,
          mb: 1.5,
        }}
      >
        <Breadcrumbs aria-label="Album path" sx={{ overflowWrap: "anywhere" }}>
          <Link
            underline="hover"
            color="inherit"
            component={RouterLink}
            to={{
              pathname: sectionPath(scope),
              search: "?view=albums",
            }}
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
        <div className="inline">
          {unlocked && current.albumId && <AlbumAccess album={current} />}
          {folder && (
          <Button
            size="small"
            startIcon={<AccountTreeOutlined />}
            onClick={() => setEditing(true)}
          >
            Edit album depth
          </Button>
          )}
        </div>
      </Box>
      {editing && folder && (
        <SourceDialog
          kind="album"
          source={owner?.kind === "album" ? owner : undefined}
          editDepth={{ folder, onSaved: showSavedAlbum }}
          close={() => setEditing(false)}
        />
      )}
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
