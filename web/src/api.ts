// All HTTP goes here. The empty default base means "same origin" (Razor shell in
// production, Vite dev proxy in development).
const baseUrl = import.meta.env.VITE_API_BASE ?? ''

/** A bookable room as `GET /api/rooms` lists it. */
export interface Room {
  id: number
  name: string
}

/**
 * One active booking. `startAt` and `endAt` are the server's ISO-8601 UTC instants, carried as the strings
 * it sent: the client neither parses, formats nor localises them.
 */
export interface Booking {
  id: number
  roomId: number
  roomName: string
  bookerName: string
  startAt: string
  endAt: string
}

/** The booking that blocks a requested interval, carried in the `booking` member of a conflict problem. */
export interface BookingConflict {
  id: number
  roomId: number
  roomName: string
  startAt: string
  endAt: string
}

/** The body of `POST /api/bookings`. The instants are sent exactly as given. */
export interface CreateBookingInput {
  bookerName: string
  roomId: number
  startAt: string
  endAt: string
}

export interface HealthResponse {
  status: string
}

/** Field-level violations, keyed by the camelCase wire name the server reports them under. */
export type FieldErrors = Record<string, string[]>

export interface ApiErrorOptions {
  status: number
  message: string
  code?: string
  fieldErrors?: FieldErrors
  conflict?: BookingConflict
}

/**
 * The one failure type of this client. It keeps what the UI needs to tell failures apart: the HTTP status,
 * the server's snake_case `code` extension (absent on bodies the framework rejected before the endpoint
 * ran), the per-field errors of a validation problem, the booking that blocked a conflict, and a message
 * that is always readable — even when the body was empty or not JSON at all.
 */
export class ApiError extends Error {
  readonly status: number
  readonly code: string | undefined
  readonly fieldErrors: FieldErrors
  readonly conflict: BookingConflict | undefined

  constructor(options: ApiErrorOptions) {
    super(options.message)
    this.name = 'ApiError'
    this.status = options.status
    this.code = options.code
    this.fieldErrors = options.fieldErrors ?? {}
    this.conflict = options.conflict
  }
}

/**
 * Sends one request and rejects with {@link ApiError} on any non-2xx answer, so every caller sees failures
 * in one shape.
 */
async function send(path: string, init?: RequestInit): Promise<Response> {
  const method = init?.method ?? 'GET'
  const response = await fetch(`${baseUrl}${path}`, {
    ...init,
    headers: { Accept: 'application/json', ...init?.headers },
  })

  if (!response.ok) {
    throw await toApiError(response, method, path)
  }

  return response
}

/** Sends one request whose success answer carries a JSON body. */
async function request<T>(path: string, init?: RequestInit): Promise<T> {
  return (await (await send(path, init)).json()) as T
}

/**
 * Turns a failed response into the client's error type. A problem body supplies the message (`detail`, then
 * `title`), the code and the field errors; a body that is empty, not JSON or not an object supplies none of
 * them, so the message falls back to the request line and status rather than to a parse failure.
 */
async function toApiError(response: Response, method: string, path: string): Promise<ApiError> {
  const problem = await readProblem(response)

  return new ApiError({
    status: response.status,
    message:
      asString(problem.detail) ??
      asString(problem.title) ??
      `${method} ${path} failed with ${response.status}`,
    code: asString(problem.code),
    fieldErrors: toFieldErrors(problem.errors),
    conflict: toConflict(problem.booking),
  })
}

/** Reads a problem body, degrading to an empty object when there is nothing parseable to read. */
async function readProblem(response: Response): Promise<Record<string, unknown>> {
  try {
    const body: unknown = await response.json()

    return isRecord(body) ? body : {}
  } catch {
    return {}
  }
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function asString(value: unknown): string | undefined {
  return typeof value === 'string' && value.length > 0 ? value : undefined
}

/**
 * Reads the RFC 7807 `errors` member. Framework-generated bodies key it by wire name or by JSON path
 * (`$.bookerName`), and neither always holds string arrays, so anything else is dropped rather than
 * rendered as `[object Object]`.
 */
function toFieldErrors(errors: unknown): FieldErrors {
  if (!isRecord(errors)) {
    return {}
  }

  const fieldErrors: FieldErrors = {}

  for (const [field, messages] of Object.entries(errors)) {
    if (!Array.isArray(messages)) {
      continue
    }

    const readable = messages.filter((message): message is string => typeof message === 'string')

    if (readable.length > 0) {
      fieldErrors[field] = readable
    }
  }

  return fieldErrors
}

/** Reads the blocking booking of a conflict problem, ignoring a member that is not the expected shape. */
function toConflict(value: unknown): BookingConflict | undefined {
  if (!isRecord(value)) {
    return undefined
  }

  const { id, roomId, roomName, startAt, endAt } = value

  if (
    typeof id !== 'number' ||
    typeof roomId !== 'number' ||
    typeof roomName !== 'string' ||
    typeof startAt !== 'string' ||
    typeof endAt !== 'string'
  ) {
    return undefined
  }

  return { id, roomId, roomName, startAt, endAt }
}

export function getHealth(): Promise<HealthResponse> {
  return request<HealthResponse>('/api/health')
}

/** Lists every bookable room in the server's stable identity order. */
export function listRooms(): Promise<Room[]> {
  return request<Room[]>('/api/rooms')
}

/**
 * Lists the active bookings that start on one UTC calendar date. `date` is already the wire format
 * (`yyyy-MM-dd`) and is sent as given, because the day the user picked is not the client's to recompute.
 */
export function listBookings(date: string): Promise<Booking[]> {
  return request<Booking[]>(`/api/bookings?date=${encodeURIComponent(date)}`)
}

/** Creates one booking, sending the instants exactly as the caller composed them. */
export function createBooking(input: CreateBookingInput): Promise<Booking> {
  return request<Booking>('/api/bookings', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(input),
  })
}

/** Cancels one booking, releasing its slot. The success answer is 204, so there is no body to read. */
export async function cancelBooking(id: number): Promise<void> {
  await send(`/api/bookings/${id}`, { method: 'DELETE' })
}
