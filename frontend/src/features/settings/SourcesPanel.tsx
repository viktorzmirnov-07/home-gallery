import { useState } from "react";
import {
  Alert,
  Box,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  IconButton,
  List,
  ListItem,
  ListItemIcon,
  ListItemText,
  Paper,
  Skeleton,
  Stack,
  Tooltip,
  Typography,
} from "@mui/material";
import {
  CreateNewFolderOutlined,
  EditOutlined,
  FolderCopyOutlined,
  FolderOutlined,
  LinkOffOutlined,
} from "@mui/icons-material";
import { errorText } from "../../app/api";
import { notice, useAppDispatch } from "../../app/store";
import { SourceDialog } from "./SourceDialog";
import {
  useRemoveSourceMutation,
  useSectionsQuery,
  useSourcesQuery,
  type Source,
  type SourceInput,
} from "./settingsApi";

export const SourcesPanel = () => {
  const { data: sections = [] } = useSectionsQuery();
  const labels = new Map(sections.map(s => [s.id, s.name]));
  const { data, isLoading, isError, error, refetch } = useSourcesQuery();
  const [adding, setAdding] = useState<SourceInput["kind"] | null>(null);
  const [target, setTarget] = useState<Source | null>(null);
  const [editing, setEditing] = useState<Source | null>(null);
  const [remove, result] = useRemoveSourceMutation();
  const dispatch = useAppDispatch();
  const disconnect = async () => {
    if (!target) return;
    try {
      await remove(target.id).unwrap();
      dispatch(notice({ text: "Folder disconnected." }));
      setTarget(null);
    } catch {
      /* Inline request error */
    }
  };
  if (isLoading) return <Skeleton variant="rounded" height={240} />;
  if (isError || !data)
    return (
      <Alert severity="error" action={<Button onClick={refetch}>Retry</Button>}>
        {errorText(error)}
      </Alert>
    );
  return (
    <Stack spacing={2}>
      {data.protectExternalOriginals && (
        <Alert severity="info">
          You can browse and tag files in linked folders. Gallery has read-only
          access to originals outside the main library folder.
        </Alert>
      )}
      {(["root", "album"] as const).map((kind) => {
        const entries = data.sources.filter(
          (source) => source.kind === kind && source.active !== false,
        );
        const label = kind === "root" ? "Scan folders" : "Album folders";
        return (
          <Paper
            component="section"
            key={kind}
            variant="outlined"
            className="pane"
          >
            <Box
              sx={{
                display: "flex",
                alignItems: "flex-start",
                justifyContent: "space-between",
                gap: 1,
                flexWrap: "wrap",
              }}
            >
              <Box>
                <Typography component="h2" variant="h6">
                  {label}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {kind === "root"
                    ? "Gallery scans these folders and their subfolders for media."
                    : "Link a folder as an album and choose how many levels of subalbums to show."}
                </Typography>
              </Box>
              <Button
                variant="outlined"
                startIcon={<CreateNewFolderOutlined />}
                onClick={() => setAdding(kind)}
              >
                {kind === "root" ? "Add scan folder" : "Add album folder"}
              </Button>
            </Box>
            {entries.length > 0 ? (
              <List disablePadding sx={{ mt: 1 }} aria-label={label}>
                {entries.map((source) => (
                  <Box
                    key={source.id}
                    component="li"
                    sx={{ listStyle: "none" }}
                  >
                    <Divider />
                    <ListItem
                      component="div"
                      disableGutters
                      sx={{ gap: 0.75, alignItems: "center" }}
                    >
                      <ListItemIcon
                        sx={{ minWidth: 28, color: "text.secondary" }}
                      >
                        {kind === "root" ? (
                          <FolderOutlined fontSize="small" />
                        ) : (
                          <FolderCopyOutlined fontSize="small" />
                        )}
                      </ListItemIcon>
                      <ListItemText
                        sx={{ overflowWrap: "anywhere", m: 0 }}
                        primary={
                          <Box
                            component="span"
                            sx={{
                              display: "flex",
                              alignItems: "center",
                              gap: 0.8,
                              flexWrap: "wrap",
                            }}
                          >
                            <Typography
                              component="span"
                              sx={{ fontWeight: 600 }}
                              variant="body2"
                            >
                              {source.name || labels.get(source.scope)}
                            </Typography>
                            <Chip
                              size="small"
                              variant="outlined"
                              label={labels.get(source.scope)}
                            />
                            {!source.available && (
                              <Chip
                                size="small"
                                color="warning"
                                label="Unavailable"
                              />
                            )}
                          </Box>
                        }
                        secondary={source.path}
                      />
                      {kind === "album" && (
                        <Tooltip title="Edit album settings">
                          <IconButton
                            size="small"
                            aria-label={"Edit " + source.name}
                            onClick={() => setEditing(source)}
                          >
                            <EditOutlined fontSize="small" />
                          </IconButton>
                        </Tooltip>
                      )}
                      <Tooltip title="Disconnect folder">
                        <IconButton
                          size="small"
                          aria-label={"Disconnect " + source.name}
                          onClick={() => {
                            result.reset();
                            setTarget(source);
                          }}
                        >
                          <LinkOffOutlined fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    </ListItem>
                  </Box>
                ))}
              </List>
            ) : (
              <Typography variant="body2" color="text.secondary" sx={{ mt: 2 }}>
                No {label.toLowerCase()} configured.
              </Typography>
            )}
          </Paper>
        );
      })}
      {adding && <SourceDialog kind={adding} close={() => setAdding(null)} />}
      {editing && (
        <SourceDialog
          kind="album"
          source={editing}
          close={() => setEditing(null)}
        />
      )}
      {target && (
        <Dialog
          open
          onClose={result.isLoading ? undefined : () => setTarget(null)}
          fullWidth
          maxWidth="xs"
        >
          <DialogTitle>Disconnect this folder?</DialogTitle>
          <DialogContent>
            <Typography
              variant="body2"
              sx={{ overflowWrap: "anywhere", mb: 1 }}
            >
              {target.path}
            </Typography>
            <Typography variant="body2" color="text.secondary">
              Gallery will stop scanning this source. The original files stay on
              disk.
            </Typography>
            {result.isError && (
              <Alert severity="error" sx={{ mt: 1 }}>
                {errorText(result.error)}
              </Alert>
            )}
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setTarget(null)} disabled={result.isLoading}>
              Cancel
            </Button>
            <Button
              color="warning"
              variant="contained"
              disabled={result.isLoading}
              onClick={disconnect}
            >
              Disconnect
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </Stack>
  );
};
