import { useMemo, useSyncExternalStore, type ReactNode } from "react";
import { CssBaseline, IconButton, ThemeProvider, Tooltip, createTheme } from "@mui/material";
import { DarkModeOutlined, LightModeOutlined } from "@mui/icons-material";

type Mode = "dark" | "light";
const STORAGE_KEY = "orcai-theme";

function readStoredMode(): Mode {
  try {
    return localStorage.getItem(STORAGE_KEY) === "light" ? "light" : "dark";
  } catch {
    return "dark";
  }
}

let mode = readStoredMode();
const listeners = new Set<() => void>();
document.documentElement.dataset.theme = mode;

function setMode(next: Mode) {
  mode = next;
  document.documentElement.dataset.theme = next;
  try {
    localStorage.setItem(STORAGE_KEY, next);
  } catch {
    // Without storage the choice still applies until the page is closed.
  }
  listeners.forEach((listener) => listener());
}

function useMode() {
  return useSyncExternalStore(
    (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    () => mode,
  );
}

const palettes = {
  dark: {
    primary: { main: "#00e676", contrastText: "#03180d" },
    secondary: { main: "#079447" },
    background: { default: "#07110d", paper: "#101f17" },
    text: { primary: "#f5faf7", secondary: "#a6b8ad" },
  },
  light: {
    primary: { main: "#067a3b", contrastText: "#ffffff" },
    secondary: { main: "#079447" },
    background: { default: "#f4f8f5", paper: "#ffffff" },
    text: { primary: "#0f1f17", secondary: "#4d6357" },
  },
};

export function AppThemeProvider({ children }: { children: ReactNode }) {
  const current = useMode();
  const theme = useMemo(
    () =>
      createTheme({
        palette: { mode: current, ...palettes[current] },
        typography: {
          fontFamily: '"Trebuchet MS", "Segoe UI", sans-serif',
          button: { textTransform: "none", fontWeight: 700 },
        },
        shape: { borderRadius: 12 },
        components: {
          MuiButton: {
            defaultProps: { disableElevation: true },
            styleOverrides: { root: { padding: "12px 22px" } },
          },
          MuiTextField: { defaultProps: { fullWidth: true, variant: "outlined" } },
        },
      }),
    [current],
  );
  return (
    <ThemeProvider theme={theme}>
      <CssBaseline />
      {children}
    </ThemeProvider>
  );
}

export function ThemeToggle() {
  const current = useMode();
  const label = current === "dark" ? "Usar tema claro" : "Usar tema escuro";
  return (
    <Tooltip title={label}>
      <IconButton
        aria-label={label}
        color="inherit"
        onClick={() => setMode(current === "dark" ? "light" : "dark")}
      >
        {current === "dark" ? <LightModeOutlined /> : <DarkModeOutlined />}
      </IconButton>
    </Tooltip>
  );
}
