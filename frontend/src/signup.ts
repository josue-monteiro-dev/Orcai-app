const key = "orcai.referral";

/** Keeps the ?ref= code of the link that brought the visitor, so sign-up can credit whoever shared it. */
export function rememberReferral() {
  try {
    const code = new URLSearchParams(window.location.search).get("ref")?.trim();
    if (code && /^[A-Za-z0-9]{4,12}$/.test(code)) localStorage.setItem(key, code.toUpperCase());
  } catch {
    // Storage blocked: the referral is simply not credited.
  }
}

export function storedReferral(): string | undefined {
  try {
    return localStorage.getItem(key) ?? undefined;
  } catch {
    return undefined;
  }
}

/** Trades with a starter catalog; the API ignores anything else. */
export const segments = [
  ["", "Outra área"],
  ["refrigeracao", "Ar-condicionado e refrigeração"],
  ["eletrica", "Elétrica"],
  ["hidraulica", "Hidráulica"],
] as const;
