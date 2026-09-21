export type Session = { accessToken: string; expiresAt: string; name: string };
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
export class ApiError extends Error {
  status: number;
  constructor(message: string, status: number) {
    super(message);
    this.status = status;
  }
}
export async function api<T>(path: string, options?: RequestInit): Promise<T> {
  let response: Response;
  try {
    response = await fetch("/api" + path, {
      ...options,
      headers: {
        "Content-Type": "application/json",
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
            : "Não foi possível concluir. Tente novamente."),
      response.status,
    );
  }
  if (response.status === 204) return undefined as T;
  return response.json() as Promise<T>;
}
