import { useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  MenuItem,
  Paper,
  TextField,
  Typography,
} from "@mui/material";
import {
  AutoAwesomeOutlined,
  CloudUploadOutlined,
  SettingsOutlined,
  StopOutlined,
} from "@mui/icons-material";
import { useSectionsQuery, useVisionQuery } from "../settings/settingsApi";
import { useJobMutation, errorText } from "../../app/api";
import type { Jobs } from "../catalog/types";

interface Run {
  scope: string;
  retag: boolean;
  provider: string;
  model: string;
}
export const TaggingPanel = ({
  jobs,
  children,
}: {
  jobs: Jobs;
  children: ReactNode;
}) => {
  const { data: sections = [] } = useSectionsQuery();
  const cloudSection = sections.find(s => s.id === "sfw")?.name;
  const { data: settings, error } = useVisionQuery();
  const selected = settings?.providers.find((p) => p.id === settings.provider);
  const running = jobs.tag.active;
  const active = settings?.providers.find((p) => p.id === jobs.tag.provider);
  const provider = running && active ? active : selected;
  const model = running ? (jobs.tag.model ?? provider?.model) : provider?.model;
  const [tagScope, setScope] = useState<Run["scope"]>("sfw"),
    [retag, setRetag] = useState(false),
    [confirmation, setConfirmation] = useState<Run | null>(null);
  const [run, request] = useJobMutation();
  const scope = selected?.cloud ? "sfw" : tagScope;
  const start = () => {
    if (!selected || !jobs.taggerReady) return;
    const body = { scope, retag, provider: selected.id, model: selected.model };
    if (selected.cloud) setConfirmation(body);
    else void run({ path: "tag/start", body });
  };
  return (
    <Paper variant="outlined" className="pane">
      <div className="inline">
        <AutoAwesomeOutlined color="primary" />
        <Typography variant="h6">Vision tagging</Typography>
        {provider && (
          <Chip
            label={provider.cloud ? "Cloud API" : "Local"}
            variant="outlined"
            color={provider.cloud ? "info" : "success"}
          />
        )}
      </div>
      {provider && (
        <Typography variant="body2" sx={{ mt: 1.25, overflowWrap: "anywhere" }}>
          {provider.label}
          {model && " · " + model}
        </Typography>
      )}
      {error && (
        <Alert severity="error" sx={{ mt: 1 }}>
          {errorText(error)}
        </Alert>
      )}
      {!running && selected && !jobs.taggerReady && (
        <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>
          Configure the provider and vision model to start tagging.
        </Typography>
      )}
      {running || jobs.tag.done || jobs.tag.failed || jobs.tag.lastError
        ? children
        : null}
      {jobs.tag.lastError && (
        <Alert severity="warning" sx={{ mt: 1 }}>
          {jobs.tag.lastError}
        </Alert>
      )}
      <div className="job-actions">
        <TextField
          select
          label="Tag folder"
          value={scope}
          disabled={running || selected?.cloud}
          onChange={(e) => setScope(e.target.value as Run["scope"])}
          sx={{ minWidth: 120 }}
        >
          {sections.filter(s => s.id !== "comics").map(s => (
            <MenuItem key={s.id} value={s.id} disabled={selected?.cloud && s.id !== "sfw"}>{s.name}</MenuItem>
          ))}
        </TextField>
        <FormControlLabel
          label="Retag existing"
          control={
            <Checkbox
              size="small"
              checked={retag}
              disabled={running}
              onChange={(e) => setRetag(e.target.checked)}
            />
          }
        />
      </div>
      {selected?.cloud && !running && (
        <Typography sx={{ mt: 1 }} variant="caption" color="text.secondary">
          Cloud tagging is available for {cloudSection} only. Other sections use a
          local model.
        </Typography>
      )}
      <div className="job-actions">
        {running ? (
          <Button
            startIcon={<StopOutlined />}
            disabled={request.isLoading}
            onClick={() => run({ path: "tag/stop" })}
          >
            Stop after current
          </Button>
        ) : (
          <Button
            startIcon={selected?.cloud ? <CloudUploadOutlined /> : undefined}
            variant="outlined"
            disabled={!jobs.taggerReady || !selected || request.isLoading}
            onClick={start}
          >
            {selected?.cloud ? "Review cloud tagging" : "Start tagging"}
          </Button>
        )}
        <Button
          component={Link}
          to="/settings/vision"
          startIcon={<SettingsOutlined />}
        >
          Provider settings
        </Button>
      </div>
      {request.isError && (
        <Alert severity="error" sx={{ mt: 1 }}>
          {errorText(request.error)}
        </Alert>
      )}
      {confirmation && (
        <Dialog
          open
          onClose={() => setConfirmation(null)}
          fullWidth
          maxWidth="xs"
        >
          <DialogTitle>
            Send previews to{" "}
            {
              settings?.providers.find((p) => p.id === confirmation.provider)
                ?.label
            }
            ?
          </DialogTitle>
          <DialogContent>
            <Typography variant="body2" sx={{ overflowWrap: "anywhere" }}>
              Gallery will send image previews and sampled video frames from{" "}
              <strong>{sections.find(s => s.id === confirmation.scope)?.name}</strong> to{" "}
              <strong>{confirmation.model}</strong> for tagging. This includes private albums
              in that section. Provider API charges may apply.
            </Typography>
            <Box sx={{ mt: 1 }}>
              <Chip
                size="small"
                label={
                  confirmation.retag
                    ? "Includes previously tagged media"
                    : "Untagged media only"
                }
              />
            </Box>
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setConfirmation(null)}>Cancel</Button>
            <Button
              variant="contained"
              onClick={() => {
                const body = confirmation;
                setConfirmation(null);
                void run({ path: "tag/start", body });
              }}
            >
              Start cloud tagging
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </Paper>
  );
};
