import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  ApiError,
  type Booking,
  type CreateBookingInput,
  cancelBooking,
  createBooking,
  listBookings,
  listRooms,
} from './api'

const startAt = '2026-03-02T10:00:00Z'
const endAt = '2026-03-02T11:00:00Z'

const booking: Booking = {
  id: 7,
  roomId: 1,
  roomName: 'Room A',
  bookerName: 'Ada Lovelace',
  startAt,
  endAt,
}

const createInput: CreateBookingInput = {
  bookerName: 'Ada Lovelace',
  roomId: 1,
  startAt,
  endAt,
}

interface StubbedResponse {
  ok: boolean
  status: number
  json: () => Promise<unknown>
}

/** A response whose body parses to the given value, the way a real 2xx answer looks. */
function respondWith(status: number, body: unknown): StubbedResponse {
  return { ok: status >= 200 && status < 300, status, json: async () => body }
}

/** A failed response whose body cannot be parsed, the way an HTML error page or an empty body looks. */
function respondWithUnparseableBody(status: number, reason: string): StubbedResponse {
  return {
    ok: false,
    status,
    json: async () => {
      throw new SyntaxError(reason)
    },
  }
}

function stubFetch(response: StubbedResponse) {
  const fetchMock = vi.fn().mockResolvedValue(response)
  vi.stubGlobal('fetch', fetchMock)

  return fetchMock
}

function lastCall(fetchMock: ReturnType<typeof vi.fn>) {
  const call = fetchMock.mock.calls.at(-1)

  return {
    url: call?.[0] as string,
    init: (call?.[1] ?? {}) as RequestInit,
  }
}

function headersOf(init: RequestInit): Record<string, string> {
  return init.headers as Record<string, string>
}

/** Runs a request that must fail, and returns its {@link ApiError} for inspection. */
async function failureOf(request: Promise<unknown>): Promise<ApiError> {
  const error: unknown = await request.then(
    () => {
      throw new Error('expected the request to reject')
    },
    (reason: unknown) => reason,
  )

  if (!(error instanceof ApiError)) {
    throw new Error(`expected an ApiError, received ${String(error)}`)
  }

  return error
}

describe('api client', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('lists rooms', async () => {
    const fetchMock = stubFetch(respondWith(200, [{ id: 1, name: 'Room A' }]))

    await expect(listRooms()).resolves.toEqual([{ id: 1, name: 'Room A' }])

    const { url, init } = lastCall(fetchMock)
    expect(url).toBe('/api/rooms')
    expect(init.method).toBeUndefined()
    expect(headersOf(init)).toMatchObject({ Accept: 'application/json' })
  })

  it('lists one UTC day through the date query parameter', async () => {
    const fetchMock = stubFetch(respondWith(200, [booking]))

    await expect(listBookings('2026-03-02')).resolves.toEqual([booking])

    const { url, init } = lastCall(fetchMock)
    expect(url).toBe('/api/bookings?date=2026-03-02')
    expect(init.method).toBeUndefined()
    expect(init.body).toBeUndefined()
  })

  it('creates a booking, sending the instants it was given unchanged', async () => {
    const fetchMock = stubFetch(respondWith(201, booking))

    await expect(createBooking(createInput)).resolves.toEqual(booking)

    const { url, init } = lastCall(fetchMock)
    expect(url).toBe('/api/bookings')
    expect(init.method).toBe('POST')
    expect(headersOf(init)).toMatchObject({
      Accept: 'application/json',
      'Content-Type': 'application/json',
    })
    expect(JSON.parse(init.body as string)).toEqual(createInput)
    // The wire body holds the instant as the caller wrote it: no Date round-trip to re-format it.
    expect(init.body).toContain('"startAt":"2026-03-02T10:00:00Z"')
    expect(init.body).toContain('"endAt":"2026-03-02T11:00:00Z"')
  })

  it('cancels a booking and resolves without reading a body from the 204', async () => {
    const json = vi.fn().mockRejectedValue(new SyntaxError('Unexpected end of JSON input'))
    const fetchMock = stubFetch({ ok: true, status: 204, json })

    await expect(cancelBooking(7)).resolves.toBeUndefined()

    const { url, init } = lastCall(fetchMock)
    expect(url).toBe('/api/bookings/7')
    expect(init.method).toBe('DELETE')
    expect(init.body).toBeUndefined()
    expect(json).not.toHaveBeenCalled()
  })

  it('returns booking instants exactly as the server sent them', async () => {
    const wireInstant = '2026-03-02T10:00:00Z'
    const wireEnd = '2026-03-02T11:30:00Z'
    stubFetch(respondWith(200, [{ ...booking, startAt: wireInstant, endAt: wireEnd }]))

    const [listed] = await listBookings('2026-03-02')

    expect(listed?.startAt).toBe(wireInstant)
    expect(listed?.endAt).toBe(wireEnd)
  })

  it('rejects a validation failure with the status, a readable message and field errors', async () => {
    stubFetch(
      respondWith(400, {
        type: 'https://tools.ietf.org/html/rfc9110#section-15.5.1',
        title: 'One or more validation errors occurred.',
        status: 400,
        code: 'validation_failed',
        errors: {
          bookerName: ['A booker name is required.'],
          endAt: ['The end must be later than the start.'],
        },
        traceId: '0HN7QK3F8G0Q1:00000001',
      }),
    )

    const error = await failureOf(createBooking({ ...createInput, bookerName: '' }))

    expect(error).toBeInstanceOf(Error)
    expect(error.status).toBe(400)
    expect(error.message).toBe('One or more validation errors occurred.')
    expect(error.code).toBe('validation_failed')
    expect(error.fieldErrors).toEqual({
      bookerName: ['A booker name is required.'],
      endAt: ['The end must be later than the start.'],
    })
  })

  it('tolerates a framework 400 that carries no code extension', async () => {
    stubFetch(
      respondWith(400, {
        type: 'https://tools.ietf.org/html/rfc9110#section-15.5.1',
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: {
          request: [
            'The JSON value could not be converted to Riva.Api.Contracts.CreateBookingRequest.',
          ],
          '$.bookerName': ['The JSON value could not be converted to System.String.'],
        },
        traceId: '0HN7QK3F8G0Q1:00000002',
      }),
    )

    const error = await failureOf(createBooking(createInput))

    expect(error.status).toBe(400)
    expect(error.code).toBeUndefined()
    expect(error.message).toBe('One or more validation errors occurred.')
    expect(Object.keys(error.fieldErrors).sort()).toEqual(['$.bookerName', 'request'])
  })

  it('exposes the conflict code and the blocking booking', async () => {
    stubFetch(
      respondWith(409, {
        type: 'https://tools.ietf.org/html/rfc9110#section-15.5.10',
        title: 'Room already booked.',
        status: 409,
        detail: 'The room is booked from 2026-03-02T10:00:00Z to 2026-03-02T11:00:00Z.',
        code: 'booking_conflict',
        booking: { id: 7, roomId: 1, roomName: 'Room A', startAt, endAt },
      }),
    )

    const error = await failureOf(createBooking(createInput))

    expect(error.status).toBe(409)
    expect(error.code).toBe('booking_conflict')
    expect(error.message).toBe(
      'The room is booked from 2026-03-02T10:00:00Z to 2026-03-02T11:00:00Z.',
    )
    expect(error.conflict).toEqual({ id: 7, roomId: 1, roomName: 'Room A', startAt, endAt })
    expect(error.conflict?.startAt).toBe(startAt)
    expect(error.conflict?.endAt).toBe(endAt)
    expect(error.fieldErrors).toEqual({})
  })

  it('distinguishes an already-cancelled conflict by its code, not its prose', async () => {
    stubFetch(
      respondWith(409, {
        type: 'https://tools.ietf.org/html/rfc9110#section-15.5.10',
        title: 'Booking already cancelled.',
        status: 409,
        detail: 'Booking 7 was already cancelled, so its slot was already free.',
        code: 'already_cancelled',
      }),
    )

    const error = await failureOf(cancelBooking(7))

    expect(error.status).toBe(409)
    expect(error.code).toBe('already_cancelled')
    expect(error.conflict).toBeUndefined()
    expect(error.fieldErrors).toEqual({})
  })

  it('degrades a non-JSON error body to a readable message', async () => {
    stubFetch(respondWithUnparseableBody(502, 'Unexpected token < in JSON at position 0'))

    const error = await failureOf(listRooms())

    expect(error.status).toBe(502)
    expect(error.message).toBe('GET /api/rooms failed with 502')
    expect(error.code).toBeUndefined()
    expect(error.fieldErrors).toEqual({})
  })

  it('degrades an empty error body to a readable message', async () => {
    stubFetch(respondWithUnparseableBody(500, 'Unexpected end of JSON input'))

    const error = await failureOf(cancelBooking(7))

    expect(error.status).toBe(500)
    expect(error.message).toBe('DELETE /api/bookings/7 failed with 500')
  })

  it('degrades a JSON error body that is not a problem document to a readable message', async () => {
    stubFetch(respondWith(503, ['database_busy']))

    const error = await failureOf(listBookings('2026-03-02'))

    expect(error.status).toBe(503)
    expect(error.message).toBe('GET /api/bookings?date=2026-03-02 failed with 503')
    expect(error.code).toBeUndefined()
  })
})
