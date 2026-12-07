import { useState, type FormEvent } from "react";
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Chip,
  FormControlLabel,
  Checkbox,
  MenuItem,
  Paper,
  Skeleton,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import {
  CloudOutlined,
  ComputerOutlined,
  RefreshOutlined,
} from "@mui/icons-material";
import { errorText } from "../../app/api";
import { notice, useAppDispatch } from "../../app/store";
import { galleryPath } from "../catalog/types";
import {
  useLazyOllamaModelsQuery,
  useVisionQuery,
  visionSaved,
  type VisionSettings,
  type Provider,
} from "./settingsApi";

const ProviderForm = ({
  provider,
  settings,
}: {
  provider: Provider;
  settings: VisionSettings;
}) => {
  const [model, setModel] = useState(provider.model),
    [apiKey, setApiKey] = useState(""),
    [forget, setForget] = useState(false),
    [ollamaUrl, setOllamaUrl] = useState(settings.ollamaUrl);
  const [saving, setSaving] = useState(false),
    [error, setError] = useState("");
  const [loadModels, installed] = useLazyOllamaModelsQuery();
  const dispatch = useAppDispatch();
  const ollama = provider.id === "ollama";
  const legacy = provider.id === "comfy";
  const discover = async () => {
    try {
      const result = await loadModels().unwrap();
      if (result.models.length === 1)
        setModel((value) => value || result.models[0]);
    } catch {
      /* Error stays beside the model selector. */
    }
  };
  const save = async (e: FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setError("");
    try {
      // Keep API credentials out of Redux actions and DevTools.
      const res = await fetch(galleryPath("api/settings/vision"), {
        method: "PUT",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          provider: provider.id,
          ...(!legacy ? { model: model.trim() } : {}),
          ...(apiKey.trim() ? { apiKey: apiKey.trim() } : {}),
          ...(forget ? { clearKey: true } : {}),
          ...(ollama ? { ollamaUrl: ollamaUrl.trim() } : {}),
        }),
      });
      if (!res.ok) {
        const body = await res.json().catch(() => null);
        throw new Error(body?.error || "Could not save vision settings.");
      }
      setApiKey("");
      setForget(false);
      dispatch(visionSaved);
      dispatch(notice({ text: "Vision settings saved." }));
    } catch (ex) {
      setError(
        ex instanceof Error ? ex.message : "Could not save vision settings.",
      );
    } finally {
      setSaving(false);
    }
  };
  return (
    <Box component="form" onSubmit={save}>
      <Stack spacing={2.4}>
        <Typography variant="body2" color="text.secondary">
          {provider.cloud
            ? "Cloud tagging is available for All media only. Starting a job sends image previews and sampled video frames to " +
              provider.label +
              ". API usage may incur charges."
            : ollama
              ? "Ollama processes image previews and video frames on the Gallery PC."
              : "ComfyUI uses the installed local vision workflow and shares the Bridge GPU."}
        </Typography>
        {ollama && (
          <TextField
            fullWidth
            label="Ollama address"
            value={ollamaUrl}
            required
            onChange={(e) => setOllamaUrl(e.target.value)}
            helperText="Use the loopback address of your local Ollama server."
          />
        )}
        {!legacy &&
          (ollama ? (
            <Box>
              <Autocomplete
                freeSolo
                openOnFocus
                options={installed.data?.models ?? []}
                value={model || null}
                inputValue={model}
                onOpen={() => {
                  if (
                    !installed.data &&
                    !installed.isFetching &&
                    ollamaUrl.trim() === settings.ollamaUrl
                  )
                    void discover();
                }}
                onInputChange={(_, value) => setModel(value)}
                onChange={(_, value) => setModel(value ?? "")}
                renderInput={(params) => (
                  <TextField
                    {...params}
                    label="Vision model"
                    slotProps={{
                      ...params.slotProps,
                      inputLabel: {
                        ...params.slotProps.inputLabel,
                        shrink: true,
                      },
                    }}
                    helperText="Enter an installed vision model or choose one from the list."
                  />
                )}
              />
              <Button
                sx={{ mt: 0.5 }}
                startIcon={<RefreshOutlined />}
                disabled={
                  installed.isFetching ||
                  ollamaUrl.trim() !== settings.ollamaUrl
                }
                onClick={() => void discover()}
              >
                {installed.isFetching
                  ? "Loading models…"
                  : "List installed models"}
              </Button>
              {ollamaUrl.trim() !== settings.ollamaUrl && (
                <Typography
                  variant="caption"
                  sx={{ display: "block" }}
                  color="text.secondary"
                >
                  Save the address to list models from that server.
                </Typography>
              )}
              {installed.isSuccess && !installed.isFetching && (
                <Typography
                  role="status"
                  sx={{ display: "block" }}
                  variant="caption"
                  color="text.secondary"
                >
                  {installed.data.models.length === 1
                    ? "1 vision model available."
                    : installed.data.models.length
                      ? installed.data.models.length +
                        " vision models available."
                      : "No installed vision models found."}
                </Typography>
              )}
              {installed.isError && (
                <Alert severity="warning">{errorText(installed.error)}</Alert>
              )}
            </Box>
          ) : (
            <TextField
              fullWidth
              label="Vision model"
              value={model}
              onChange={(e) => setModel(e.target.value)}
              helperText="Enter a model ID that accepts images."
              required
            />
          ))}
        {provider.cloud && (
          <Box>
            <TextField
              fullWidth
              type="password"
              label="API key"
              autoComplete="new-password"
              value={apiKey}
              onChange={(e) => setApiKey(e.target.value)}
              disabled={forget}
              helperText={
                provider.hasKey
                  ? "A key is saved on the Gallery PC. Leave this field empty to keep it."
                  : "Stored on the Gallery PC for this provider."
              }
            />
            {provider.hasKey && (
              <FormControlLabel
                sx={{ mt: 0.5 }}
                label="Remove saved key"
                control={
                  <Checkbox
                    size="small"
                    checked={forget}
                    onChange={(e) => {
                      setForget(e.target.checked);
                      setApiKey("");
                    }}
                  />
                }
              />
            )}
          </Box>
        )}
        {legacy && !provider.available && (
          <Alert severity="info">
            Configure the existing ComfyUI integration on the Gallery PC to use
            this provider.
          </Alert>
        )}
        {error && <Alert severity="error">{error}</Alert>}
        <Box>
          <Button
            variant="contained"
            type="submit"
            disabled={saving || (legacy && !provider.available)}
          >
            {saving ? "Saving…" : "Save vision settings"}
          </Button>
        </Box>
      </Stack>
    </Box>
  );
};
const SettingsForm = ({ settings }: { settings: VisionSettings }) => {
  const [selection, setSelection] = useState(settings.provider);
  const current =
    settings.providers.find((p) => p.id === selection) ?? settings.providers[0];
  if (!current)
    return <Alert severity="info">No vision providers are available.</Alert>;
  return (
    <Paper variant="outlined" className="pane">
      <Stack spacing={2.3}>
        <Box>
          <Typography variant="h6" component="h2">
            Tagging provider
          </Typography>
          <Typography variant="body2" color="text.secondary">
            Used when you start a vision job in Library tools.
          </Typography>
        </Box>
        <Box
          sx={{
            display: "flex",
            gap: 1.5,
            alignItems: "center",
            flexWrap: "wrap",
          }}
        >
          <TextField
            sx={{ flex: "1 1 240px" }}
            select
            label="Provider"
            value={current.id}
            onChange={(e) => setSelection(e.target.value)}
          >
            {settings.providers.map((p) => (
              <MenuItem key={p.id} value={p.id}>
                {p.label}
              </MenuItem>
            ))}
          </TextField>
          <Chip
            icon={current.cloud ? <CloudOutlined /> : <ComputerOutlined />}
            label={current.cloud ? "Cloud API" : "Local"}
            variant="outlined"
            color={current.cloud ? "info" : "success"}
          />
        </Box>
        <ProviderForm key={current.id} provider={current} settings={settings} />
      </Stack>
    </Paper>
  );
};
export const VisionPanel = () => {
  const { data, isLoading, isError, error, refetch } = useVisionQuery();
  if (isLoading) return <Skeleton variant="rounded" height={300} />;
  if (isError || !data)
    return (
      <Alert severity="error" action={<Button onClick={refetch}>Retry</Button>}>
        {errorText(error)}
      </Alert>
    );
  return <SettingsForm settings={data} />;
};
