import { useEffect, useState, type ReactNode } from "react";
import Brand from "./Brand";
import { LegalLinks } from "./Legal";
import { ThemeToggle } from "./theme";

const SLIDE_INTERVAL_MS = 6000;

const SLIDES = [
  {
    title: "Crie.",
    caption: "Seu serviço, com apresentação profissional, em poucos minutos.",
  },
  {
    title: "Envie.",
    caption: "Um link para compartilhar com seu cliente pelo WhatsApp.",
  },
  {
    title: "Aprove.",
    caption: "Uma decisão simples para o cliente, sem criar outra conta.",
  },
  {
    title: "Receba.",
    caption: "Suas cobranças organizadas em um só lugar.",
  },
];

/** Two-column authentication layout: rotating brand panel beside the form. */
export default function AuthHeroLayout({ children }: { children: ReactNode }) {
  const [index, setIndex] = useState(0);

  useEffect(() => {
    if (window.matchMedia("(prefers-reduced-motion: reduce)").matches) return;
    const timer = window.setInterval(
      () => setIndex((current) => (current + 1) % SLIDES.length),
      SLIDE_INTERVAL_MS,
    );
    return () => window.clearInterval(timer);
  }, []);

  const active = SLIDES[index];

  return (
    <div className="auth-page">
      <div className="auth-shell">
        <aside className="auth-hero">
          <div className="auth-hero-glow" />
          <div className="auth-hero-brand">
            <Brand />
          </div>
          <div className="auth-hero-content">
            <span className="auth-hero-eyebrow">MENOS BUROCRACIA. MAIS NEGÓCIO.</span>
            <div key={index} className="auth-hero-copy">
              <h2>{active.title}</h2>
              <p>{active.caption}</p>
            </div>
            <div className="auth-hero-dots">
              {SLIDES.map((slide, i) => (
                <button
                  key={slide.title}
                  type="button"
                  aria-label={slide.title}
                  aria-current={i === index}
                  className={i === index ? "active" : undefined}
                  onClick={() => setIndex(i)}
                />
              ))}
            </div>
          </div>
        </aside>
        <main className="auth-panel">
          <div className="auth-panel-top">
            <div className="auth-panel-brand">
              <Brand />
            </div>
            <ThemeToggle />
          </div>
          {children}
          <LegalLinks />
        </main>
      </div>
    </div>
  );
}
