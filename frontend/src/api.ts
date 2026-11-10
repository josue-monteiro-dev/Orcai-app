export type Session = {
  accessToken: string;
  expiresAt: string;
  name: string;
  isAdmin?: boolean;
};
export type Business = {
  id: string;
  name: string;
  document: string | null;
  email: string | null;
  phone: string | null;
  whatsApp: string | null;
  logoUrl: string | null;
  address: string | null;
};
let session: Session | null = null;
export function getSession() {
  return session;
}
export function setSession(value: Session | null) {
  session = value;
}
export async function refreshSession(): Promise<Session | null> {
  // Too many requests is not a signed-out session: wait and try again instead of sending the person to the login.
  for (let attempt = 0; attempt < 3; attempt++) {
    try {
      const response = await fetch("/api/auth/refresh", {
        method: "POST",
        credentials: "include",
      });
      if (response.status === 429) {
        await new Promise((resolve) => setTimeout(resolve, 1500 * (attempt + 1)));
        continue;
      }
      if (!response.ok) return null;
      const refreshed = (await response.json()) as Session;
      setSession(refreshed);
      return refreshed;
    } catch {
      return null;
    }
  }
  return null;
}
export class ApiError extends Error {
  status: number;
  /** Fields the API rejected, such as "totpCode". */
  fields: string[];
  constructor(message: string, status: number, fields: string[] = []) {
    super(message);
    this.status = status;
    this.fields = fields;
  }
}
export async function api<T>(path: string, options?: RequestInit): Promise<T> {
  let response: Response;
  try {
    response = await fetch("/api" + path, {
      ...options,
      credentials: "include",
      headers: {
        // A file upload lets the browser set the multipart boundary.
        ...(options?.body instanceof FormData ? {} : { "Content-Type": "application/json" }),
        ...(session ? { Authorization: "Bearer " + session.accessToken } : {}),
        ...options?.headers,
      },
    });
  } catch {
    throw new ApiError(
      "Não foi possível conectar. Verifique sua conexão e tente novamente.",
      0,
    );
  }
  if (!response.ok) {
    const body = await response.json().catch(() => ({}));
    if (response.status === 401 && session) {
      setSession(null);
      window.dispatchEvent(new Event("session-expired"));
    }
    const validation = body.errors
      ? Object.values(body.errors).flat().join(" ")
      : null;
    throw new ApiError(
      validation ||
        body.detail ||
        (response.status === 401
          ? "E-mail ou senha inválidos."
          : response.status === 429
            ? "Muitas tentativas. Aguarde um minuto."
            : response.status >= 502 && response.status <= 504
              ? "O serviço está indisponível no momento. Tente novamente em instantes."
              : "Não foi possível concluir. Tente novamente."),
      response.status,
      body.errors ? Object.keys(body.errors) : [],
    );
  }
  if (response.status === 204) return undefined as T;
  return response.json() as Promise<T>;
}
