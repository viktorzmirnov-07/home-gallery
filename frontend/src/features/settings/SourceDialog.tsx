import { useState, type FormEvent } from "react";
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  MenuItem,
  Stack,
  TextField,
} from "@mui/material";
import { FolderOpenOutlined } from "@mui/icons-material";
import { errorText } from "../../app/api";
import { notice, useAppDispatch } from "../../app/store";
import { scopeLabels } from "../catalog/types";
import { DirectoryPicker } from "./DirectoryPicker";
import {
  useAddSourceMutation,
  useUpdateAlbumSourceMutation,
  type LibraryScope,
  type Source,
  type SourceInput,
} from "./settingsApi";

export const SourceDialog = ({
  kind,
  source,
  close,
}: {
  kind: SourceInput["kind"];
  source?: Source;
  close: () => void;
}) => {
  const isAlbum = kind === "album";
  const [path, setPath] = useState(source?.path ?? "");
  const [name, setName] = useState(source?.name ?? "");
  const [flatten, setFlatten] = useState(source?.depth === 0);
  const [depth, setDepth] = useState(String(source?.depth || 2));
  const [scope, setScope] = useState<LibraryScope>(source?.scope ?? "sfw");
  const [browsing, setBrowsing] = useState(false);
  const [add, createResult] = useAddSourceMutation(),
    [update, editResult] = useUpdateAlbumSourceMutation();
  const result = source ? editResult : createResult;
  const dispatch = useAppDispatch();
  const save = async (e: FormEvent) => {
    e.preventDefault();
    if (!path.trim() || result.isLoading) return;
    try {
      const levels = flatten ? 0 : Number(depth);
      if (source)
        await update({
          id: source.id,
          name: name.trim(),
          depth: levels,
        }).unwrap();
      else
        await add({
          kind,
          path: path.trim(),
          scope,
          ...(isAlbum
            ? { depth: levels, ...(name.trim() ? { name: name.trim() } : {}) }
            : {}),
        }).unwrap();
      dispatch(
        notice({
          text: source
            ? "Album settings saved."
            : isAlbum
              ? "Album folder added. Scanning for media."
              : "Scan folder added. Scanning for media.",
        }),
      );
      close();
    } catch {
      /* Inline request error */
    }
  };
  return (
    <>
      <Dialog
        open
        onClose={result.isLoading ? undefined : close}
        fullWidth
        maxWidth="sm"
      >
        <Box component="form" onSubmit={save}>
          <DialogTitle>
            {source
              ? "Edit album folder"
              : isAlbum
                ? "Add folder as album"
                : "Add scan folder"}
          </DialogTitle>
          <DialogContent dividers>
            <Stack spacing={2.4}>
              <Box sx={{ display: "flex", gap: 1, alignItems: "flex-start" }}>
                <TextField
                  autoFocus={!source}
                  fullWidth
                  required
                  label="Folder path"
                  value={path}
                  disabled={!!source}
                  onChange={(e) => setPath(e.target.value)}
                  helperText={
                    source
                      ? undefined
                      : "Choose a folder on the Gallery PC or enter its full path."
                  }
                />
                {!source && (
                  <Button
                    sx={{ minHeight: 40, flexShrink: 0 }}
                    variant="outlined"
                    startIcon={<FolderOpenOutlined />}
                    onClick={() => setBrowsing(true)}
                  >
                    Browse
                  </Button>
                )}
              </Box>
              <TextField
                select
                label="Library section"
                disabled={!!source}
                value={scope}
                onChange={(e) => setScope(e.target.value as LibraryScope)}
              >
                {(isAlbum
                  ? (["sfw", "nsfw"] as const)
                  : (["sfw", "nsfw", "comics"] as const)
                ).map((s) => (
                  <MenuItem key={s} value={s}>
                    {scopeLabels[s]}
                  </MenuItem>
                ))}
              </TextField>
              {isAlbum && (
                <>
                  <TextField
                    label="Album name"
                    value={name}
                    onChange={(e) => setName(e.target.value)}
                    helperText="Defaults to the folder name."
                  />
                  <FormControlLabel
                    label="Flatten into one album"
                    control={
                      <Checkbox
                        size="small"
                        checked={flatten}
                        onChange={(e) => setFlatten(e.target.checked)}
                      />
                    }
                  />
                  {!flatten && (
                    <TextField
                      type="number"
                      required
                      label="Subalbum depth"
                      value={depth}
                      onChange={(e) => setDepth(e.target.value)}
                      slotProps={{ htmlInput: { min: 1, step: 1 } }}
                      helperText="Two levels shows Travel and its Rome subalbum. The parent includes media from every level."
                    />
                  )}
                </>
              )}
              {result.isError && (
                <Alert severity="error">{errorText(result.error)}</Alert>
              )}
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button onClick={close} disabled={result.isLoading}>
              Cancel
            </Button>
            <Button
              type="submit"
              variant="contained"
              disabled={!path.trim() || result.isLoading}
            >
              {result.isLoading
                ? "Saving…"
                : source
                  ? "Save changes"
                  : isAlbum
                    ? "Add album folder"
                    : "Add scan folder"}
            </Button>
          </DialogActions>
        </Box>
      </Dialog>
      {browsing && (
        <DirectoryPicker
          initial={path.trim() || null}
          close={() => setBrowsing(false)}
          choose={(value) => {
            setPath(value);
            setBrowsing(false);
          }}
        />
      )}
    </>
  );
};
