import { defineConfig } from "@playwright/test";
import { existsSync } from "node:fs";
const edge =
  process.platform === "win32" &&
  [process.env["ProgramFiles(x86)"], process.env.ProgramFiles].some(
    (root) =>
      root && existsSync(root + "/Microsoft/Edge/Application/msedge.exe"),
  );
export default defineConfig({
  testDir: "./e2e",
  workers: 1,
  reporter: "list",
  use: {
    baseURL: "http://127.0.0.1:4378",
    channel: edge ? "msedge" : undefined,
    viewport: { width: 1440, height: 900 },
  },
  webServer: {
    command: "npm run serve:test",
    url: "http://127.0.0.1:4378",
    reuseExistingServer: false,
  },
});
