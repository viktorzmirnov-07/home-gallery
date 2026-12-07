import { useState } from "react";
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  Skeleton,
  Typography,
} from "@mui/material";
import {
  ArrowUpwardOutlined,
  FolderOutlined,
  StorageOutlined,
  ChevronRight,
} from "@mui/icons-material";
import { errorText } from "../../app/api";
import { useDirectoriesQuery } from "./settingsApi";

export const DirectoryPicker = ({
  initial,
  choose,
  close,
}: {
  initial: string | null;
  choose: (path: string) => void;
  close: () => void;
}) => {
  const [path, setPath] = useState(initial);
  const {
    currentData: data,
    isError,
    error,
    isFetching,
    refetch,
  } = useDirectoriesQuery(path);
  return (
    <Dialog open onClose={close} fullWidth maxWidth="sm">
      <DialogTitle>Choose a folder</DialogTitle>
      <DialogContent dividers>
        <Box sx={{ display: "flex", alignItems: "center", gap: 1, mb: 1 }}>
          <IconButton
            aria-label="Up one folder"
            disabled={!path}
            onClick={() => setPath(data?.parent ?? null)}
          >
            <ArrowUpwardOutlined />
          </IconButton>
          <Typography variant="body2" sx={{ overflowWrap: "anywhere" }}>
            {data?.path ?? path ?? "Available locations"}
          </Typography>
        </Box>
        {isError ? (
          <Alert
            severity="error"
            action={<Button onClick={refetch}>Retry</Button>}
          >
            {errorText(error)}
          </Alert>
        ) : !data ? (
          <Skeleton variant="rounded" height={160} />
        ) : (
          <List aria-label="Folders" disablePadding sx={{ minHeight: 84 }}>
            {data.directories.map((dir) => (
              <ListItemButton key={dir.path} onClick={() => setPath(dir.path)}>
                <ListItemIcon sx={{ minWidth: 38 }}>
                  {path ? <FolderOutlined /> : <StorageOutlined />}
                </ListItemIcon>
                <ListItemText
                  primary={dir.name}
                  sx={{ overflowWrap: "anywhere" }}
                />
                <ChevronRight fontSize="small" />
              </ListItemButton>
            ))}
            {!data.directories.length && (
              <Typography sx={{ p: 1.5 }} color="text.secondary">
                No subfolders.
              </Typography>
            )}
          </List>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={close}>Cancel</Button>
        <Button
          variant="contained"
          disabled={!data?.path || isFetching || isError}
          onClick={() => data?.path && choose(data.path)}
        >
          Use this folder
        </Button>
      </DialogActions>
    </Dialog>
  );
};
