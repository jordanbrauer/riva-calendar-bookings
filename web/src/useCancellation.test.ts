import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Booking } from './api'
import { useCancellation } from './useCancellation'

const booking: Booking = {
  id: 7,
  roomId: 1,
  roomName: 'Room A',
  bookerName: 'Ada Lovelace',
  startAt: '2026-03-03T10:00:00Z',
  endAt: '2026-03-03T11:00:00Z',
}

const otherBooking: Booking = {
  ...booking,
  id: 8,
  roomId: 2,
  roomName: 'Room B',
  bookerName: 'Grace Hopper',
  startAt: '2026-03-03T09:00:00Z',
  endAt: '2026-03-03T10:00:00Z',
}

interface StubResponse {
  ok: boolean
  status: number
  json: () => Promise<unknown>
}

function respondWith(status: number, body: unknown = {}): StubResponse {
  return { ok: status >= 200 && status < 300, status, json: async () => body }
}

interface FetchCall {
  url: string
  init?: RequestInit
}

interface Deferred<T> {
  promise: Promise<T>
  resolve: (value: T) => void
}

/** A response the test settles by hand, so "while the request is in flight" is a state the test controls. */
function deferred<T>(): Deferred<T> {
  let resolve!: (value: T) => void
  const promise = new Promise<T>((settle) => {
    resolve = settle
  })

  return { promise, resolve }
}

/** Stubs `fetch` and records every call, so "no duplicate request" is provable by the call log. */
function stubFetch(handler: (url: string, init?: RequestInit) => Promise<StubResponse>) {
  const calls: FetchCall[] = []
  const mock = vi.fn(async (url: string, init?: RequestInit) => {
    calls.push({ url, init })

    return handler(url, init)
  })
  vi.stubGlobal('fetch', mock)

  return { calls, deletes: () => calls.filter((call) => call.init?.method === 'DELETE') }
}

/** The composable only needs a refresh callback, so a test needs no component to mount. */
function cancellationOver(refresh = vi.fn(async () => {})) {
  return { refresh, ...useCancellation(refresh) }
}

describe('useCancellation', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('cancels the clicked booking and refreshes the schedule on success', async () => {
    const fetch = stubFetch(async () => respondWith(204))
    const { cancel, feedback, cancellingIds, refresh } = cancellationOver()

    await cancel(booking)

    expect(fetch.deletes()).toHaveLength(1)
    expect(fetch.deletes()[0]?.url).toBe('/api/bookings/7')
    expect(refresh).toHaveBeenCalledTimes(1)
    expect(feedback.value).toEqual({
      tone: 'success',
      text: 'Cancelled the 10:00–11:00 UTC Room A booking for Ada Lovelace.',
    })
    expect(cancellingIds.value).toEqual([])
  })

  it('sends one request for a repeated click on a booking whose cancel is in flight', async () => {
    const response = deferred<StubResponse>()
    const fetch = stubFetch(() => response.promise)
    const { cancel, feedback, cancellingIds, refresh } = cancellationOver()

    const first = cancel(booking)
    // The second click happens while the first request is still unanswered. It must add no request and no
    // second in-flight entry; `void` keeps the test from waiting on a request it expects never to be sent.
    expect(cancellingIds.value).toEqual([7])
    void cancel(booking)

    expect(fetch.deletes()).toHaveLength(1)

    response.resolve(respondWith(204))
    await first

    expect(fetch.deletes()).toHaveLength(1)
    expect(refresh).toHaveBeenCalledTimes(1)
    expect(cancellingIds.value).toEqual([])
    expect(feedback.value?.tone).toBe('success')
  })

  it('cancels a different booking while one request is in flight', async () => {
    const responses = new Map<number, Deferred<StubResponse>>([
      [7, deferred<StubResponse>()],
      [8, deferred<StubResponse>()],
    ])
    const fetch = stubFetch((url) => {
      const id = Number(url.split('/').at(-1))

      return responses.get(id)?.promise ?? Promise.resolve(respondWith(204))
    })
    const { cancel, cancellingIds } = cancellationOver()

    const first = cancel(booking)
    const second = cancel(otherBooking)

    expect(cancellingIds.value).toEqual([7, 8])
    expect(fetch.deletes().map((call) => call.url)).toEqual(['/api/bookings/7', '/api/bookings/8'])

    responses.get(7)?.resolve(respondWith(204))
    responses.get(8)?.resolve(respondWith(204))
    await Promise.all([first, second])

    expect(cancellingIds.value).toEqual([])
  })

  it('reports an already-cancelled booking and refreshes the stale schedule', async () => {
    const fetch = stubFetch(async () =>
      respondWith(409, {
        title: 'Booking already cancelled.',
        status: 409,
        detail: 'Booking 7 was already cancelled, so its slot was already free.',
        code: 'already_cancelled',
      }),
    )
    const { cancel, feedback, refresh } = cancellationOver()

    await cancel(booking)

    expect(fetch.deletes()).toHaveLength(1)
    expect(refresh).toHaveBeenCalledTimes(1)
    expect(feedback.value?.tone).toBe('failure')
    expect(feedback.value?.text).toContain('The schedule was out of date')
    expect(feedback.value?.text).toContain('was already cancelled')
    expect(feedback.value?.text).toContain('10:00–11:00 UTC Room A booking for Ada Lovelace')
    expect(feedback.value?.text).toContain('has been refreshed')
  })

  it('reports a booking that no longer exists and refreshes the stale schedule', async () => {
    stubFetch(async () =>
      respondWith(404, {
        title: 'Booking not found.',
        status: 404,
        detail: 'No booking with identity 7 exists.',
        code: 'booking_not_found',
      }),
    )
    const { cancel, feedback, refresh } = cancellationOver()

    await cancel(booking)

    expect(refresh).toHaveBeenCalledTimes(1)
    expect(feedback.value?.tone).toBe('failure')
    expect(feedback.value?.text).toContain('no longer exists')
    expect(feedback.value?.text).toContain('10:00–11:00 UTC Room A booking for Ada Lovelace')
    expect(feedback.value?.text).toContain('has been refreshed')
  })

  it('reports a busy database with the server message and refreshes anyway', async () => {
    stubFetch(async () =>
      respondWith(503, {
        title: 'Database busy.',
        status: 503,
        detail:
          'The database stayed locked for longer than this request could wait; retry the request.',
        code: 'database_busy',
      }),
    )
    const { cancel, feedback, refresh } = cancellationOver()

    await cancel(booking)

    expect(refresh).toHaveBeenCalledTimes(1)
    expect(feedback.value?.tone).toBe('failure')
    expect(feedback.value?.text).toContain('Could not cancel')
    expect(feedback.value?.text).toContain('retry the request')
  })

  it('reports a request that never reached the server and still refreshes', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => {
        throw new TypeError('Failed to fetch')
      }),
    )
    const { cancel, feedback, refresh } = cancellationOver()

    await cancel(booking)

    expect(refresh).toHaveBeenCalledTimes(1)
    expect(feedback.value?.tone).toBe('failure')
    expect(feedback.value?.text).toContain('Could not cancel')
    expect(feedback.value?.text).toContain('Check that the application is running')
  })

  it('clears the previous outcome when the next cancellation starts', async () => {
    const response = deferred<StubResponse>()
    let second = false
    stubFetch(() => (second ? response.promise : Promise.resolve(respondWith(204))))
    const { cancel, feedback } = cancellationOver()

    await cancel(booking)
    expect(feedback.value?.tone).toBe('success')

    second = true
    const next = cancel(otherBooking)
    expect(feedback.value).toBeNull()

    response.resolve(respondWith(204))
    await next
  })
})
