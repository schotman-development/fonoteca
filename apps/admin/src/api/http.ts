const SIGNED_OUT = 'fonoteca:signed-out'

/** A non-2xx answer; the server sends problem details, whose title is the sentence to show. */
export class ApiError extends Error {
  readonly status: number

  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

/** Same origin always: Vite proxies `/api` in development and the server serves the app in production. */
export async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  const response = await fetch(path, {
    method,
    credentials: 'include',
    headers: body === undefined ? {} : { 'Content-Type': 'application/json' },
    body: body === undefined ? null : JSON.stringify(body),
  })
  if (response.status === 401) window.dispatchEvent(new Event(SIGNED_OUT))
  if (!response.ok) throw new ApiError(response.status, await problemTitle(response))
  return response.status === 204 ? (undefined as T) : ((await response.json()) as T)
}

async function problemTitle(response: Response): Promise<string> {
  try {
    const problem: unknown = await response.json()
    if (typeof problem === 'object' && problem !== null && 'title' in problem) {
      return String(problem.title)
    }
  } catch {
    // Not JSON; the status text is all there is.
  }
  return response.statusText
}

/** Calls `listener` whenever a request finds nobody signed in; returns the unsubscribe. */
export function onSignedOut(listener: () => void): () => void {
  window.addEventListener(SIGNED_OUT, listener)
  return () => window.removeEventListener(SIGNED_OUT, listener)
}
