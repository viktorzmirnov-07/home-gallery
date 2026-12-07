import { createRoot } from "react-dom/client";
import { Provider } from "react-redux";
import { BrowserRouter } from "react-router-dom";
import { ThemeProvider, createTheme, CssBaseline } from "@mui/material";
import { store } from "./app/store";
import { App } from "./app/App";
import { appBase } from "./features/catalog/types";
import "./app/gallery.css";

const theme = createTheme({
  palette: {
    mode: "dark",
    primary: { main: "#afc8ee" },
    secondary: { main: "#b5cba8" },
    background: { default: "#111418", paper: "#1b2026" },
    divider: "#343b44",
    text: { primary: "#eff2f6", secondary: "#aeb8c4" },
  },
  typography: {
    fontFamily: '"Segoe UI", Arial, sans-serif',
    button: { textTransform: "none", fontWeight: 600 },
    h4: {
      fontSize: "clamp(1.65rem,3vw,2.2rem)",
      fontWeight: 650,
      letterSpacing: "-.025em",
    },
    h6: { fontSize: "1.1rem", fontWeight: 650 },
  },
  shape: { borderRadius: 9 },
  components: {
    MuiButton: { defaultProps: { disableElevation: true } },
    MuiTextField: { defaultProps: { size: "small" } },
    MuiChip: { defaultProps: { size: "small" } },
    MuiPaper: { defaultProps: { elevation: 0 } },
  },
});
const basename = appBase(window.location.pathname);
const previousRoute = window.location.hash.slice(1);
if (/^\/(?:sections|library|sfw|nsfw|albums|favorites|comics|settings|duplicates|tools)(?:[/?]|$)/.test(previousRoute)) {
  window.history.replaceState(window.history.state, "", basename + previousRoute);
}
createRoot(document.getElementById("root")!).render(
  <Provider store={store}>
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <BrowserRouter basename={basename || "/"}>
        <App />
      </BrowserRouter>
    </ThemeProvider>
  </Provider>,
);
