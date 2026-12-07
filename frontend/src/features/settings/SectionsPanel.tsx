import { useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import {
  Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel,
  IconButton, List, ListItem, ListItemText, Paper, Stack, Switch, TextField, Tooltip, Typography,
} from "@mui/material";
import { Add, EditOutlined, FolderOpenOutlined } from "@mui/icons-material";
import { errorText } from "../../app/api";
import { sectionPath } from "../catalog/types";
import { useSectionsQuery, useSaveSectionMutation, type GallerySection } from "./settingsApi";

export const SectionsPanel = () => {
  const { data: sections = [] } = useSectionsQuery();
  const [save, result] = useSaveSectionMutation();
  const [draft, edit] = useState<Omit<GallerySection, "id"> & { id?: string } | null>(null);
  const open = (section?: GallerySection) => {
    result.reset();
    edit(section ?? { name: "", visible: true, isPrivate: true });
  };
  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!draft?.name.trim()) return;
    try { await save(draft).unwrap(); edit(null); } catch { /* The form shows the error. */ }
  };
  return (
    <Paper variant="outlined" className="pane">
      <Stack direction="row" sx={{ alignItems: "center", justifyContent: "space-between", gap: 1 }}>
        <Typography component="h2" variant="h6">Library sections</Typography>
        <Button startIcon={<Add />} onClick={() => open()}>Add section</Button>
      </Stack>
      <Typography variant="body2" color="text.secondary">Choose which sections appear in navigation. Open hidden sections here.</Typography>
      <List>
        {sections.map(section => <ListItem key={section.id} disableGutters divider>
          <ListItemText primary={section.name} secondary={[section.isPrivate ? "Private" : "Public", section.visible ? "Shown in navigation" : "Hidden from navigation"].join(" · ")} />
          <Tooltip title="Open section"><IconButton component={Link} to={sectionPath(section.id)} aria-label={"Open " + section.name}><FolderOpenOutlined /></IconButton></Tooltip>
          <Tooltip title="Edit section"><IconButton onClick={() => open(section)} aria-label={"Edit " + section.name}><EditOutlined /></IconButton></Tooltip>
        </ListItem>)}
      </List>
      {draft && <Dialog open fullWidth maxWidth="xs" onClose={result.isLoading ? undefined : () => edit(null)}>
        <form onSubmit={submit}>
          <DialogTitle>{draft.id ? "Edit section" : "Add section"}</DialogTitle>
          <DialogContent dividers>
            <Stack spacing={1.5}>
              <TextField required autoFocus label="Section name" value={draft.name} slotProps={{ htmlInput: { maxLength: 80 } }}
                onChange={e => edit({ ...draft, name: e.target.value })} />
              <FormControlLabel label="Require password to view this section" control={<Switch checked={draft.isPrivate}
                onChange={e => edit({ ...draft, isPrivate: e.target.checked })} />} />
              <FormControlLabel label="Show in navigation" control={<Switch checked={draft.visible}
                onChange={e => edit({ ...draft, visible: e.target.checked })} />} />
              {result.error && <Alert severity="error">{errorText(result.error)}</Alert>}
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button disabled={result.isLoading} onClick={() => edit(null)}>Cancel</Button>
            <Button type="submit" variant="contained" disabled={!draft.name.trim() || result.isLoading}>Save</Button>
          </DialogActions>
        </form>
      </Dialog>}
    </Paper>
  );
};
