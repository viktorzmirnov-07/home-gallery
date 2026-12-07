import { fileURLToPath } from "node:url";
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  base: "./",
  plugins: [react()],
  build: {
    rolldownOptions: {
      output: {
        codeSplitting: {
          groups: [
            {
              name: "react-runtime",
              test: /[\\/]node_modules[\\/](?:react|react-dom|scheduler)[\\/]/,
            },
            {
              name: "material-ui",
              test: /[\\/]node_modules[\\/](?:@mui|@emotion)[\\/]/,
            },
          ],
        },
      },
    },
  },
  resolve: {
    alias: {
      "gallery-player-sprite?url": fileURLToPath(
        new URL("./node_modules/plyr/dist/plyr.svg", import.meta.url),
      ),
    },
  },
});
