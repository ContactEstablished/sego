/**
 * Small fetch wrapper for the local API. Errors carry plain-language text from the server's
 * ProblemDetails: `title` says what happened, `detail` says what to do next.
 */
export class UserFacingError extends Error {
  constructor(public readonly whatHappened: string, public readonly whatToDo: string) {
    super(whatHappened)
    this.name = 'UserFacingError'
  }
}

const NETWORK_ERROR = new UserFacingError(
  "The app's background service isn't responding.",
  'Close the app and open it again. If this keeps happening, restart your computer.',
)

async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  let response: Response
  try {
    const isForm = body instanceof FormData
    response = await fetch(path, {
      method,
      credentials: 'same-origin',
      headers: body === undefined || isForm ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
    })
  } catch {
    throw NETWORK_ERROR
  }

  if (!response.ok) {
    let title = 'Something went wrong.'
    let detail = 'Try again. If it keeps happening, restart the app.'
    try {
      const problem = (await response.json()) as { title?: string; detail?: string }
      title = problem.title ?? title
      detail = problem.detail ?? detail
    } catch { /* not JSON */ }
    throw new UserFacingError(title, detail)
  }

  if (response.status === 204) return undefined as T
  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const api = {
  get: <T>(path: string) => request<T>('GET', path),
  post: <T>(path: string, body?: unknown) => request<T>('POST', path, body),
  put: <T>(path: string, body?: unknown) => request<T>('PUT', path, body),
  patch: <T>(path: string, body?: unknown) => request<T>('PATCH', path, body),
  del: <T>(path: string) => request<T>('DELETE', path),
  upload: <T>(path: string, form: FormData) => request<T>('POST', path, form),
}

export function toUserError(e: unknown): UserFacingError {
  return e instanceof UserFacingError
    ? e
    : new UserFacingError('Something unexpected went wrong.', 'Try again. If it keeps happening, restart the app.')
}
