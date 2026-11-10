import React from "react";
import ReactDOM from "react-dom/client";
import { BrowserRouter } from "react-router-dom";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { GoogleOAuthProvider } from "@react-oauth/google";
import App from "./App";
import { AppThemeProvider } from "./theme";
import "./index.css";
import { rememberReferral } from "./signup";

rememberReferral();

const googleClientId = import.meta.env.VITE_GOOGLE_CLIENT_ID as string | undefined;
const client = new QueryClient({
  defaultOptions: { queries: { retry: false, refetchOnWindowFocus: false } },
});
ReactDOM.createRoot(document.getElementById("root")!).render(
  <React.StrictMode>
    <AppThemeProvider>
      <QueryClientProvider client={client}>
        <BrowserRouter>
          {googleClientId ? (
            <GoogleOAuthProvider clientId={googleClientId} locale="pt-BR">
              <App />
            </GoogleOAuthProvider>
          ) : (
            <App />
          )}
        </BrowserRouter>
      </QueryClientProvider>
    </AppThemeProvider>
  </React.StrictMode>,
);
