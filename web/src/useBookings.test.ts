import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import type { Booking, Room } from './api'
import { useBookings } from './useBookings'

const rooms: Room[] = [
  { id: 1, name: 'Room A' },
  { id: 2, name: 'Room B' },
]

function bookingOf(id: number, roomId: number, bookerName: string, startHour: number): Booking {
  const room = rooms.find((candidate) => candidate.id === roomId)?.name ?? 'Room A'
  const day = '2026-03-03'
  const start = `${String(startHour).padStart(2, '0')}:00:00`

  return {
    id,
    roomId,
    roomName: room,
    bookerName,
    startAt: `${day}T${start}Z`,
    endAt: `${day}T${String(startHour + 1).padStart(2, '0')}:00:00Z`,
  }
}

interface StubResponse {
  ok: boolean
  status: number
  json: () => Promise<unknown>
}

function respondWith(status: number, body: unknown): StubResponse {
  return { ok: status >= 200 && status < 300, status, json: async () => body }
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

/** Reads the requested day from the day-listing call, so a test can prove which day was re-read. */
function requestedDay(url: string): string | null {
  return new URL(url, 'http://localhost').searchParams.get('date')
}

/**
 * A minimal renderer for the composable: it renders the state, the error message, each booking's group
 * size and a refresh button, without pulling in the schedule components under test elsewhere.
 */
const Harness = defineComponent({
  setup() {
    const { bookings, state, error, hasLoaded, bookingsOf, selectDay, refresh } = useBookings()

    return { bookings, state, error, hasLoaded, bookingsOf, selectDay, refresh }
  },
  render() {
    return h('div', [
      h('p', { 'data-testid': 'state' }, this.state),
      h('p', { 'data-testid': 'loaded' }, String(this.hasLoaded)),
      h('p', { 'data-testid': 'error' }, this.error?.message ?? ''),
      h(
        'ul',
        this.bookings.map((booking) =>
          h('li', { key: booking.id, 'data-testid': 'booking' }, [
            h('span', { 'data-testid': 'name' }, booking.bookerName),
            h(
              'span',
              { 'data-testid': 'group-size' },
              String(this.bookingsOf(booking.roomId).length),
            ),
          ]),
        ),
      ),
      h('button', { 'data-testid': 'refresh', onClick: () => void this.refresh() }, 'refresh'),
      h(
        'button',
        { 'data-testid': 'next-day', onClick: () => void this.selectDay('2026-03-04') },
        'next day',
      ),
      h(
        'button',
        { 'data-testid': 'same-day', onClick: () => void this.selectDay('2026-03-03') },
        'same day',
      ),
    ])
  },
})

function mountHarness() {
  return mount(Harness)
}

describe('useBookings', () => {
  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
  })

  it('loads the rooms and the bookings of today in UTC', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    // The instant is 2026-03-03 in UTC and 2026-03-02 in a negative-offset zone, so this asserts the UTC day.
    vi.setSystemTime(new Date('2026-03-03T04:30:00Z'))

    const fetchMock = vi.fn(async (url: string) =>
      respondWith(200, url === '/api/rooms' ? rooms : [bookingOf(1, 1, 'Ada Lovelace', 10)]),
    )
    vi.stubGlobal('fetch', fetchMock)

    const wrapper = mountHarness()
    await flushPromises()

    expect(wrapper.get('[data-testid="state"]').text()).toBe('ready')
    expect(wrapper.get('[data-testid="name"]').text()).toBe('Ada Lovelace')
    expect(fetchMock).toHaveBeenCalledWith('/api/rooms', expect.anything())
    // The day-listing request carries the UTC date of the faked instant, not a local-date rendering of it.
    expect(fetchMock.mock.calls.map(([url]) => requestedDay(url as string))).toContain('2026-03-03')
  })

  it('replaces the previous day bookings when the day changes', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-03-03T12:00:00Z'))

    const fetchMock = vi.fn(async (url: string) => {
      if (url === '/api/rooms') {
        return respondWith(200, rooms)
      }

      return requestedDay(url) === '2026-03-04'
        ? respondWith(200, [bookingOf(2, 2, 'Grace Hopper', 9)])
        : respondWith(200, [bookingOf(1, 1, 'Ada Lovelace', 10)])
    })
    vi.stubGlobal('fetch', fetchMock)

    const wrapper = mountHarness()
    await flushPromises()
    expect(wrapper.get('[data-testid="name"]').text()).toBe('Ada Lovelace')

    await wrapper.get('[data-testid="next-day"]').trigger('click')
    await flushPromises()

    const names = wrapper.findAll('[data-testid="name"]').map((row) => row.text())
    expect(names).toEqual(['Grace Hopper'])
    expect(fetchMock.mock.calls.map(([url]) => requestedDay(url as string))).toContain('2026-03-04')
  })

  it('drops a response for a day the user already left', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-03-03T12:00:00Z'))

    // Every request stays pending until the test answers it, so the order responses arrive in is the test's
    // choice rather than the network's.
    const calls: { url: string; respond: (response: StubResponse) => void }[] = []
    const fetchMock = vi.fn(
      (url: string) =>
        new Promise<StubResponse>((resolve) => {
          calls.push({ url, respond: resolve })
        }),
    )
    vi.stubGlobal('fetch', fetchMock)

    const wrapper = mountHarness()

    // The user moves on before the first day answers at all.
    await wrapper.get('[data-testid="next-day"]').trigger('click')
    expect(calls.map((call) => call.url)).toEqual([
      '/api/rooms',
      '/api/bookings?date=2026-03-03',
      '/api/rooms',
      '/api/bookings?date=2026-03-04',
    ])

    // The second day is the one whose room list and listing arrive first.
    calls[2]?.respond(respondWith(200, rooms))
    calls[3]?.respond(respondWith(200, [bookingOf(2, 2, 'Grace Hopper', 9)]))
    await flushPromises()
    expect(wrapper.get('[data-testid="name"]').text()).toBe('Grace Hopper')

    // The abandoned day's listing now answers late; it must not overwrite the day on screen.
    calls[1]?.respond(respondWith(200, [bookingOf(1, 1, 'Ada Lovelace', 10)]))
    calls[0]?.respond(respondWith(200, rooms))
    await flushPromises()

    expect(wrapper.get('[data-testid="state"]').text()).toBe('ready')
    expect(wrapper.findAll('[data-testid="name"]').map((row) => row.text())).toEqual([
      'Grace Hopper',
    ])
  })

  it('groups bookings by room without merging them', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-03-03T12:00:00Z'))

    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) =>
        respondWith(
          200,
          url === '/api/rooms'
            ? rooms
            : [
                bookingOf(1, 1, 'Ada Lovelace', 10),
                bookingOf(2, 1, 'Grace Hopper', 11),
                bookingOf(3, 2, 'Alan Turing', 10),
              ],
        ),
      ),
    )

    const wrapper = mountHarness()
    await flushPromises()

    const sizes = wrapper.findAll('[data-testid="group-size"]').map((row) => row.text())
    expect(sizes).toEqual(['2', '2', '1'])
  })

  it('reports the day as not loaded after a failure, so a retry starts from a skeleton', async () => {
    let failing = true
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => {
        if (url === '/api/rooms') {
          return respondWith(200, rooms)
        }

        return failing
          ? respondWith(500, { title: 'Server error', detail: 'The day listing failed.' })
          : respondWith(200, [bookingOf(1, 1, 'Ada Lovelace', 10)])
      }),
    )

    const wrapper = mountHarness()
    await flushPromises()

    expect(wrapper.get('[data-testid="state"]').text()).toBe('error')
    expect(wrapper.get('[data-testid="loaded"]').text()).toBe('false')

    failing = false
    await wrapper.get('[data-testid="refresh"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="state"]').text()).toBe('ready')
    expect(wrapper.get('[data-testid="loaded"]').text()).toBe('true')
    expect(wrapper.get('[data-testid="name"]').text()).toBe('Ada Lovelace')
  })

  it('drops the previous day rows and starts unloaded while another day is picked', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-03-03T12:00:00Z'))

    // The listing for the picked day stays pending, so the state between the click and the answer is visible.
    const nextDay = deferred<StubResponse>()
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => {
        if (url === '/api/rooms') {
          return respondWith(200, rooms)
        }

        return requestedDay(url) === '2026-03-04'
          ? nextDay.promise
          : respondWith(200, [bookingOf(1, 1, 'Ada Lovelace', 10)])
      }),
    )

    const wrapper = mountHarness()
    await flushPromises()
    expect(wrapper.get('[data-testid="name"]').text()).toBe('Ada Lovelace')

    await wrapper.get('[data-testid="next-day"]').trigger('click')

    // The rows of the day the user left are gone rather than shown under the new day, and the day on screen is
    // reported as not loaded so the screen can show its skeleton instead of an empty schedule.
    expect(wrapper.findAll('[data-testid="name"]')).toHaveLength(0)
    expect(wrapper.get('[data-testid="state"]').text()).toBe('loading')
    expect(wrapper.get('[data-testid="loaded"]').text()).toBe('false')

    nextDay.resolve(respondWith(200, [bookingOf(2, 2, 'Grace Hopper', 9)]))
    await flushPromises()

    expect(wrapper.get('[data-testid="state"]').text()).toBe('ready')
    expect(wrapper.get('[data-testid="loaded"]').text()).toBe('true')
    expect(wrapper.findAll('[data-testid="name"]').map((row) => row.text())).toEqual([
      'Grace Hopper',
    ])
  })

  it('does not reload the day already on screen', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-03-03T12:00:00Z'))

    const fetchMock = vi.fn(async (url: string) =>
      respondWith(200, url === '/api/rooms' ? rooms : [bookingOf(1, 1, 'Ada Lovelace', 10)]),
    )
    vi.stubGlobal('fetch', fetchMock)

    const wrapper = mountHarness()
    await flushPromises()
    const requests = fetchMock.mock.calls.length

    await wrapper.get('[data-testid="same-day"]').trigger('click')
    await flushPromises()

    // Picking the day already on screen changes nothing, so it neither re-reads the day nor blanks the rows.
    expect(fetchMock.mock.calls.length).toBe(requests)
    expect(wrapper.get('[data-testid="loaded"]').text()).toBe('true')
    expect(wrapper.get('[data-testid="name"]').text()).toBe('Ada Lovelace')
  })

  it('does not keep the day loaded after a refresh fails, so a retry starts from a skeleton', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-03-03T12:00:00Z'))

    let failing = false
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => {
        if (url === '/api/rooms') {
          return respondWith(200, rooms)
        }

        return failing
          ? respondWith(500, { title: 'Server error', detail: 'The day listing failed.' })
          : respondWith(200, [bookingOf(1, 1, 'Ada Lovelace', 10)])
      }),
    )

    const wrapper = mountHarness()
    await flushPromises()
    expect(wrapper.get('[data-testid="loaded"]').text()).toBe('true')

    // A refresh of the day that was already loaded fails, so the rows are gone and nothing stands in for them.
    failing = true
    await wrapper.get('[data-testid="refresh"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="state"]').text()).toBe('error')
    expect(wrapper.get('[data-testid="loaded"]').text()).toBe('false')

    // The retry reports the day as not loaded, which is what puts the skeleton up instead of an empty schedule.
    failing = false
    await wrapper.get('[data-testid="refresh"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="state"]').text()).toBe('ready')
    expect(wrapper.get('[data-testid="loaded"]').text()).toBe('true')
    expect(wrapper.get('[data-testid="name"]').text()).toBe('Ada Lovelace')
  })

  it('shows an error state instead of an empty schedule when the day listing fails', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) =>
        url === '/api/rooms'
          ? respondWith(200, rooms)
          : respondWith(500, { title: 'Server error', detail: 'The day listing failed.' }),
      ),
    )

    const wrapper = mountHarness()
    await flushPromises()

    expect(wrapper.get('[data-testid="state"]').text()).toBe('error')
    expect(wrapper.get('[data-testid="error"]').text()).toBe('The day listing failed.')
    expect(wrapper.findAll('[data-testid="booking"]')).toHaveLength(0)
  })

  it('turns a rejected fetch into a readable error', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => {
        throw new TypeError('Failed to fetch')
      }),
    )

    const wrapper = mountHarness()
    await flushPromises()

    expect(wrapper.get('[data-testid="state"]').text()).toBe('error')
    expect(wrapper.get('[data-testid="error"]').text()).toContain('could not be loaded')
  })

  it('drops a cancelled booking on the refresh that follows it', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-03-03T12:00:00Z'))

    let bookings = [bookingOf(1, 1, 'Ada Lovelace', 10), bookingOf(2, 2, 'Grace Hopper', 9)]
    const fetchMock = vi.fn(async (url: string) =>
      respondWith(200, url === '/api/rooms' ? rooms : bookings),
    )
    vi.stubGlobal('fetch', fetchMock)

    const wrapper = mountHarness()
    await flushPromises()
    expect(wrapper.findAll('[data-testid="name"]').map((row) => row.text())).toEqual([
      'Ada Lovelace',
      'Grace Hopper',
    ])

    // The server cancels one booking; the client only learns that by refetching the same day.
    bookings = bookings.filter((booking) => booking.id !== 1)
    await wrapper.get('[data-testid="refresh"]').trigger('click')
    await flushPromises()

    expect(wrapper.findAll('[data-testid="name"]').map((row) => row.text())).toEqual([
      'Grace Hopper',
    ])
    expect(requestedDay(String(fetchMock.mock.calls.at(-1)?.[0]))).toBe('2026-03-03')
  })
})
