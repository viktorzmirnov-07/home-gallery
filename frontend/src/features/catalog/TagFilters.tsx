import { useState } from "react";
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  TextField,
  Typography,
} from "@mui/material";
import { errorText, useSummaryQuery } from "../../app/api";
import type { Filters, TagGroup } from "./types";
const groups: Record<TagGroup, string> = {
  customTags: "Custom tags",
  folderTags: "Folder tags",
  libraryTags: "Library tags",
};

export const TagFilters = ({
  filters,
  sectionName,
  change,
  close,
}: {
  filters: Filters;
  sectionName: string;
  change: (tags: string[]) => void;
  close: () => void;
}) => {
  const [search, setSearch] = useState("");
  const {
    currentData: summary,
    isError,
    error,
    refetch,
  } = useSummaryQuery({ ...filters, tags: [] });
  return (
    <Dialog open onClose={close} fullWidth maxWidth="sm">
      <DialogTitle>Filter by tags</DialogTitle>
      <DialogContent dividers>
        <TextField
          type="search"
          fullWidth
          label="Find tags"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          sx={{ mb: 2 }}
        />
        {isError ? (
          <Alert
            severity="error"
            action={<Button onClick={refetch}>Retry</Button>}
          >
            {errorText(error)}
          </Alert>
        ) : !summary ? (
          <CircularProgress size={24} />
        ) : (
          Object.entries(groups).map(([key, label]) => {
            const labelFor = (tag: string) => key === "libraryTags" && tag === filters.scope ? sectionName : tag;
            const matches = summary.tagGroups[key as TagGroup].filter(([tag]) =>
              labelFor(tag).toLowerCase().includes(search.toLowerCase()),
            );
            return (
              <Box key={key} sx={{ mb: 2 }}>
                <Typography variant="subtitle2" sx={{ mb: 1 }}>
                  {label}
                </Typography>
                <div className="inline">
                  {matches.length ? (
                    matches
                      .slice(0, 150)
                      .map(([tag, n]) => (
                        <Chip
                          key={tag}
                          clickable
                          color={
                            filters.tags.includes(tag) ? "primary" : "default"
                          }
                          label={labelFor(tag) + " · " + n}
                          onClick={() =>
                            change(
                              filters.tags.includes(tag)
                                ? filters.tags.filter((t) => t !== tag)
                                : [...filters.tags, tag],
                            )
                          }
                        />
                      ))
                  ) : (
                    <Typography variant="body2" color="text.secondary">
                      No matching tags
                    </Typography>
                  )}
                </div>
                {matches.length > 150 && (
                  <Typography variant="caption" color="text.secondary">
                    Showing 150 of {matches.length} tags. Search to narrow the
                    list.
                  </Typography>
                )}
              </Box>
            );
          })
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={() => change([])} disabled={!filters.tags.length}>
          Clear filters
        </Button>
        <Button onClick={close}>Done</Button>
      </DialogActions>
    </Dialog>
  );
};
