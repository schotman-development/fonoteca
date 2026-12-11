import { ApiError } from '../../api/http.ts'

/** The sentence for a failed request: the server's own, or that it could not be reached. */
export const problemOf = (error: unknown) =>
  error instanceof ApiError ? error.message : 'The server could not be reached.'
