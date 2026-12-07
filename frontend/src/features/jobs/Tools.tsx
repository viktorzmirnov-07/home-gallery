import { useState } from "react";
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  FormControlLabel,
  LinearProgress,
  MenuItem,
  Paper,
  Skeleton,
  TextField,
  Typography,
} from "@mui/material";
import {
  AutoAwesomeOutlined,
  AutorenewOutlined,
  ImageOutlined,
  MovieOutlined,
  StopOutlined,
} from "@mui/icons-material";
import { errorText, useJobMutation, useJobsQuery } from "../../app/api";
import type { Job, PreviewCount } from "../catalog/types";
const Status = ({ job }: { job: Job }) => (
  <Box role="status" sx={{ my: 1.5 }}>
    <Typography variant="body2" color="text.secondary">
      {job.message || job.phase || (job.active ? "Running" : "Ready")}
    </Typography>
    {job.active && (
      <LinearProgress
        sx={{ mt: 1 }}
        variant={job.total ? "determinate" : "indeterminate"}
        value={job.total ? (100 * (job.done ?? 0)) / job.total : undefined}
      />
    )}
    {job.total !== undefined && (
      <Typography variant="caption" color="text.secondary">
        {job.done ?? 0} / {job.total}
        {job.failed ? " · " + job.failed + " unavailable" : ""}
      </Typography>
    )}
  </Box>
);
const Progress = ({ label, count }: { label: string; count: PreviewCount }) => (
  <Box sx={{ my: 1.2 }}>
    <div className="page-head" style={{ marginBottom: 5 }}>
      <Typography variant="body2">{label}</Typography>
      <Typography variant="caption" color="text.secondary">
        {count.ready.toLocaleString()} / {count.total.toLocaleString()}
      </Typography>
    </div>
    <LinearProgress
      variant="determinate"
      value={count.total ? (100 * count.ready) / count.total : 0}
    />
    {count.failed > 0 && (
      <Typography variant="caption" color="warning.main">
        {count.failed} unavailable
      </Typography>
    )}
  </Box>
);
const Tools = () => {
  const { data, isError, error, refetch } = useJobsQuery(undefined, {
      pollingInterval: 3000,
      skipPollingIfUnfocused: true,
    }),
    [run, request] = useJobMutation();
  const [tagScope, setTagScope] = useState("sfw"),
    [videoScope, setVideoScope] = useState("nsfw"),
    [retag, setRetag] = useState(false);
  const scope = (
    label: string,
    value: string,
    change: (s: string) => void,
    disabled: boolean,
  ) => (
    <TextField
      label={label}
      select
      value={value}
      disabled={disabled}
      onChange={(e) => change(e.target.value)}
      sx={{ minWidth: 115 }}
    >
      <MenuItem value="sfw">SFW</MenuItem>
      <MenuItem value="nsfw">NSFW</MenuItem>
    </TextField>
  );
  return (
    <>
      <div className="page-head">
        <Typography variant="h4" component="h1">
          Library tools
        </Typography>
      </div>
      {isError ? (
        <Alert
          severity="error"
          action={<Button onClick={refetch}>Retry</Button>}
        >
          {errorText(error)}
        </Alert>
      ) : !data ? (
        <Skeleton variant="rounded" height={180} />
      ) : (
        <div className="tools-grid">
          <Paper variant="outlined" className="pane">
            <div className="inline">
              <ImageOutlined color="primary" />
              <Typography variant="h6">Index & previews</Typography>
            </div>
            <Status job={data.previews} />
            <Progress label="Thumbnails" count={data.previews.thumbnails} />
            <Progress label="Photo previews" count={data.previews.photos} />
            <Button
              startIcon={<AutorenewOutlined />}
              disabled={data.scanning || request.isLoading}
              onClick={() => run({ path: "scan" })}
            >
              {data.scanning ? "Scanning folders…" : "Rescan folders"}
            </Button>
          </Paper>
          <Paper variant="outlined" className="pane">
            <div className="inline">
              <MovieOutlined color="primary" />
              <Typography variant="h6">Video compatibility</Typography>
            </div>
            <Status job={data.videos} />
            <div className="job-actions">
              {scope(
                "Video folder",
                videoScope,
                setVideoScope,
                data.videos.active,
              )}
              {data.videos.active ? (
                <Button
                  startIcon={<StopOutlined />}
                  disabled={request.isLoading}
                  onClick={() => run({ path: "video/stop" })}
                >
                  Stop after current
                </Button>
              ) : (
                <Button
                  variant="outlined"
                  disabled={request.isLoading}
                  onClick={() =>
                    run({ path: "video/start", body: { scope: videoScope } })
                  }
                >
                  Prepare videos
                </Button>
              )}
            </div>
          </Paper>
          <Paper variant="outlined" className="pane">
            <div className="inline">
              <AutoAwesomeOutlined color="primary" />
              <Typography variant="h6">Vision tagging</Typography>
              <Chip
                label={
                  data.demo
                    ? "Demo"
                    : data.taggerReady
                      ? "Connected"
                      : "Offline"
                }
                color={data.taggerReady && !data.demo ? "success" : "default"}
              />
            </div>
            {data.demo ? (
              <Typography
                variant="body2"
                color="text.secondary"
                sx={{ my: 1.5 }}
              >
                Vision tagging is turned off in the demo.
              </Typography>
            ) : (
              <Status job={data.tag} />
            )}
            <div className="job-actions">
              {scope(
                "Tag folder",
                tagScope,
                setTagScope,
                !!data.demo || data.tag.active,
              )}
              <FormControlLabel
                label="Retag existing"
                control={
                  <Checkbox
                    size="small"
                    checked={retag}
                    disabled={!!data.demo || data.tag.active}
                    onChange={(e) => setRetag(e.target.checked)}
                  />
                }
              />
            </div>
            <div className="job-actions">
              {data.tag.active ? (
                <Button
                  startIcon={<StopOutlined />}
                  disabled={request.isLoading}
                  onClick={() => run({ path: "tag/stop" })}
                >
                  Stop after current
                </Button>
              ) : (
                <Button
                  variant="outlined"
                  disabled={
                    !!data.demo || !data.taggerReady || request.isLoading
                  }
                  onClick={() =>
                    run({ path: "tag/start", body: { scope: tagScope, retag } })
                  }
                >
                  Start tagging
                </Button>
              )}
            </div>
          </Paper>
        </div>
      )}
      {request.isError && (
        <Alert sx={{ mt: 2 }} severity="error">
          {errorText(request.error)}
        </Alert>
      )}
    </>
  );
};
export default Tools;
