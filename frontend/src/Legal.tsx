import { useEffect, type ReactNode } from "react";
import { Alert } from "@mui/material";
import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { api } from "./api";
import Brand from "./Brand";
import { ThemeToggle } from "./theme";

export type LegalCode = "privacy" | "terms";
export type LegalDocument = { text: string; version: number; publishedAt: string | null };
export const legalTitles: Record<LegalCode, string> = {
  privacy: "Política de Privacidade",
  terms: "Termos de Uso",
};

export function LegalLinks() {
  return (
    <nav className="legal-links" aria-label="Documentos legais">
      <Link to="/privacidade">Política de privacidade</Link>
      <Link to="/termos">Termos de uso</Link>
    </nav>
  );
}

/** Plain text with "## " headings and "- " list items; everything else is a paragraph. */
function LegalText({ text }: { text: string }) {
  const blocks: ReactNode[] = text
    .trim()
    .split(/\n\s*\n/)
    .map((block, index) => {
      const lines = block.split("\n").map((line) => line.trim());
      if (lines[0].startsWith("## ")) return <h2 key={index}>{lines[0].slice(3)}</h2>;
      if (lines.every((line) => line.startsWith("- ")))
        return (
          <ul key={index}>
            {lines.map((line, i) => (
              <li key={i}>{line.slice(2)}</li>
            ))}
          </ul>
        );
      return <p key={index}>{lines.join(" ")}</p>;
    });
  return <div className="legal-text">{blocks}</div>;
}

/** Public /privacidade and /termos pages. The administrator publishes the text in Administração. */
export function LegalPage({ code }: { code: LegalCode }) {
  const title = legalTitles[code];
  const document = useQuery({
    queryKey: ["public-legal", code],
    queryFn: () => api<LegalDocument>(`/public/legal/${code}`),
  });
  useEffect(() => {
    window.document.title = `${title} · Orçaí`;
    return () => {
      window.document.title = "Orçaí — Crie. Envie. Aprove. Receba.";
    };
  }, [title]);
  return (
    <div className="legal-page">
      <header>
        <Brand />
        <ThemeToggle />
      </header>
      <main>
        <h1>{title}</h1>
        {document.isPending && <p role="status">Carregando…</p>}
        {document.isError && <Alert severity="error">{document.error.message}</Alert>}
        {document.data &&
          (document.data.text.trim() ? (
            <>
              {document.data.publishedAt && (
                <small>
                  Versão {document.data.version}, publicada em{" "}
                  {new Date(document.data.publishedAt).toLocaleDateString("pt-BR")}
                </small>
              )}
              <LegalText text={document.data.text} />
            </>
          ) : (
            <p>Este documento ainda não foi publicado.</p>
          ))}
        <LegalLinks />
      </main>
    </div>
  );
}
