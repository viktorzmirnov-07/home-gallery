import { Link } from "react-router-dom";
import { Box, Tab, Tabs, Typography } from "@mui/material";
import { FolderOutlined, AutoAwesomeOutlined } from "@mui/icons-material";
import { SourcesPanel } from "./SourcesPanel";
import { VisionPanel } from "./VisionPanel";

const Settings = ({ vision = false }: { vision?: boolean }) => (
  <>
    <div className="page-head">
      <Typography component="h1" variant="h4">
        Settings
      </Typography>
    </div>
    <Tabs
      value={vision ? "vision" : "folders"}
      aria-label="Gallery settings"
      sx={{ borderBottom: 1, borderColor: "divider", mb: 2.5 }}
    >
      <Tab
        value="folders"
        label="Library folders"
        icon={<FolderOutlined fontSize="small" />}
        iconPosition="start"
        component={Link}
        to="/settings"
      />
      <Tab
        value="vision"
        label="Vision tagging"
        icon={<AutoAwesomeOutlined fontSize="small" />}
        iconPosition="start"
        component={Link}
        to="/settings/vision"
      />
    </Tabs>
    <Box sx={{ maxWidth: 920 }}>
      {vision ? <VisionPanel /> : <SourcesPanel />}
    </Box>
  </>
);
export default Settings;
