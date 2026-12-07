import { useState } from "react";
import { Button, IconButton, ListItemText, Menu, MenuItem, Tooltip } from "@mui/material";
import { LockOutlined, LockOpenOutlined } from "@mui/icons-material";
import { usePrivateAlbumsQuery, useSetAlbumPrivacyMutation } from "../settings/settingsApi";
import { errorText } from "../../app/api";
import { notice, useAppDispatch } from "../../app/store";
import type { Album } from "../catalog/types";

export const AlbumAccess = ({ album, overlay = false }: { album: Album; overlay?: boolean }) => {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const { data: rules, isError } = usePrivateAlbumsQuery(undefined, { skip: !anchor });
  const [save, result] = useSetAlbumPrivacyMutation();
  const dispatch = useAppDispatch();
  const label = album.isPrivate ? "Private album" : "Public album";
  const icon = album.isPrivate ? <LockOutlined fontSize="small" /> : <LockOpenOutlined fontSize="small" />;
  const explicit = rules?.some(rule => rule.albumId === album.albumId && rule.isPrivate);
  const update = async (isPrivate: boolean) => {
    if (!album.albumId) return;
    try {
      await save({ albumId: album.albumId, isPrivate }).unwrap();
      setAnchor(null);
    } catch (e) {
      dispatch(notice({ text: errorText(e), error: true }));
    }
  };
  return (
    <>
      {overlay ? (
        <Tooltip title={label + " · Change access"}>
          <IconButton className="album-access" size="small" onClick={e => setAnchor(e.currentTarget)}
            aria-label={"Change access for " + album.name} aria-haspopup="menu">
            {icon}
          </IconButton>
        </Tooltip>
      ) : (
        <Button size="small" startIcon={icon} onClick={e => setAnchor(e.currentTarget)} aria-haspopup="menu">
          {label}
        </Button>
      )}
      {anchor && <Menu open anchorEl={anchor} onClose={() => setAnchor(null)} slotProps={{ list: { "aria-label": "Album access" } }}>
        {isError ? <MenuItem disabled>Could not load album access</MenuItem> : <>
          <MenuItem role="menuitemradio" aria-checked={explicit === false} selected={explicit === false}
            disabled={!rules || result.isLoading} onClick={() => update(false)}>
            <ListItemText primary="Inherit access" secondary="Follow the section and parent albums" />
          </MenuItem>
          <MenuItem role="menuitemradio" aria-checked={explicit === true} selected={explicit === true}
            disabled={!rules || result.isLoading} onClick={() => update(true)}>
            <ListItemText primary="Require password" secondary="Keep this album and its contents private" />
          </MenuItem>
        </>}
      </Menu>}
    </>
  );
};
