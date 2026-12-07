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
  Typography,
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
  initialScope = "sfw",
  editDepth,
  close,
}: {
  kind: SourceInput["kind"];
  source?: Source;
  initialScope?: LibraryScope;
  editDepth?: {
    folder: Pick<Source, "path" | "name" | "scope" | "depth">;
    onSaved: (saved: Source) => void;
  };
  close: () => void;
}) => {
  const isAlbum = kind === "album";
  const folder = source ?? editDepth?.folder;
  const [path, setPath] = useState(folder?.path ?? "");
  const [name, setName] = useState(folder?.name ?? "");
  const [flatten, setFlatten] = useState(folder?.depth === 0);
  const [depth, setDepth] = useState(String(folder?.depth || 2));
  const [scope, setScope] = useState<LibraryScope>(
    folder?.scope ?? initialScope,
  );
  const [browsing, setBrowsing] = useState(false);
  const [add, createResult] = useAddSourceMutation(),
    [update, editResult] = useUpdateAlbumSourceMutation();
  const result = source ? editResult : createResult;
  const dispatch = useAppDispatch();
  const levels = flatten ? 0 : Number(depth);
  const canSave =
    path.trim() &&
    !result.isLoading &&
    (!editDepth || levels !== editDepth.folder.depth);
  const save = async (e: FormEvent) => {
    e.preventDefault();
    if (!canSave) return;
    try {
      const saved = source
        ? await update({
            id: source.id,
            name: name.trim(),
            depth: levels,
          }).unwrap()
        : await add({
            kind,
            path: path.trim(),
            scope,
            ...(isAlbum
              ? { depth: levels, ...(name.trim() ? { name: name.trim() } : {}) }
              : {}),
          }).unwrap();
      dispatch(
        notice({
          text:
            source || editDepth
              ? "Album settings saved."
              : isAlbum
                ? "Album folder added. Scanning for media."
                : "Scan folder added. Scanning for media.",
        }),
      );
      editDepth?.onSaved(saved);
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
            {editDepth
              ? "Edit album depth"
              : source
                ? "Edit album folder"
                : isAlbum
                  ? "Add folder as album"
                  : "Add scan folder"}
          </DialogTitle>
          <DialogContent dividers>
            <Stack spacing={2.4}>
              {editDepth ? (
                <Typography>
                  Choose how many subfolder levels appear under{" "}
                  <strong>{name}</strong>.
                </Typography>
              ) : (
                <>
                  <Box
                    sx={{ display: "flex", gap: 1, alignItems: "flex-start" }}
                  >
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
                    <TextField
                      label="Album name"
                      value={name}
                      onChange={(e) => setName(e.target.value)}
                      helperText="Defaults to the folder name."
                    />
                  )}
                </>
              )}
              {isAlbum && (
                <>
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
                      helperText="For example, a depth of 2 shows Travel and its Rome subalbum. The parent includes media from every level."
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
            <Button type="submit" variant="contained" disabled={!canSave}>
              {result.isLoading
                ? "Saving…"
                : source || editDepth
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
