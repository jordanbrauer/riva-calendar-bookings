import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App.vue'
import type { Booking, Room } from './api'

// A transient message schedules an expiry timer, so every mount is torn down with its test.
enableAutoUnmount(afterEach)

const rooms: Room[] = [
  { id: 1, name: 'Room A' },
  { id: 2, name: 'Room B' },
  { id: 3, name: 'Room C' },
]

function bookingOf(
  id: number,
  roomId: number,
  bookerName: string,
  startHour: number,
  day = '2026-03-03',
): Booking {
  const room = rooms.find((candidate) => candidate.id === roomId)?.name ?? 'Room A'
  const start = `${String(startHour).padStart(2, '0')}:00:00`
  const end = `${String(startHour + 1).padStart(2, '0')}:00:00`

  return {
    id,
    roomId,
    roomName: room,
    bookerName,
    startAt: `${day}T${start}Z`,
    endAt: `${day}T${end}Z`,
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

/** Reads the requested day from the day-listing call, so a test can prove which day was fetched. */
function requestedDay(url: string): string | null {
  return new URL(url, 'http://localhost').searchParams.get('date')
}

/**
 * Stubs the two schedule requests. `bookingsFor` receives the requested UTC day, which is how a test proves
 * the day control reaches the API and that a day change replaces the rows on screen. `roomList` overrides
 * the rooms the server returns.
 */
function stubApi(bookingsFor: (day: string | null) => unknown, roomList: Room[] = rooms) {
  const fetchMock = vi.fn(async (url: string) =>
    url === '/api/rooms'
      ? respondWith(200, roomList)
      : respondWith(200, bookingsFor(requestedDay(url))),
  )
  vi.stubGlobal('fetch', fetchMock)

  return fetchMock
}

/** The section rendered for one room, found by its heading. */
function sectionOf(wrapper: ReturnType<typeof mount>, roomName: string) {
  const section = wrapper.findAll('[data-testid="room"]').find((candidate) => {
    return candidate.get('h2').text() === roomName
  })

  if (!section) {
    throw new Error(`no section rendered for ${roomName}`)
  }

  return section
}

describe('App', () => {
  beforeEach(() => {
    // Only Date is faked, so the promise-based awaits in the tests still use real timers. The instant's UTC
    // date is 2026-03-03 while its date in a negative-offset zone is still 2026-03-02, so the day assertions
    // below distinguish a UTC default from a local one wherever the suite runs.
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-03-03T04:30:00Z'))
  })

  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
  })

  it("renders every room as its own section holding that day's bookings in UTC", async () => {
    stubApi(() => [
      bookingOf(1, 1, 'Ada Lovelace', 10),
      bookingOf(2, 1, 'Grace Hopper', 11),
      bookingOf(3, 3, 'Alan Turing', 14),
    ])

    const wrapper = mount(App)
    await flushPromises()

    expect(wrapper.findAll('[data-testid="room"]')).toHaveLength(rooms.length)

    const roomA = sectionOf(wrapper, 'Room A')
    expect(roomA.findAll('[data-testid="booking"]')).toHaveLength(2)
    expect(roomA.text()).toContain('10:00–11:00 UTC')
    expect(roomA.text()).toContain('Ada Lovelace')
    expect(roomA.text()).toContain('11:00–12:00 UTC')
    expect(roomA.text()).toContain('Grace Hopper')

    const roomC = sectionOf(wrapper, 'Room C')
    expect(roomC.get('[data-testid="booking"]').text()).toContain('14:00–15:00 UTC')
    expect(roomC.text()).toContain('Alan Turing')
  })

  it('defaults the day control to today in UTC and fetches that day', async () => {
    const fetchMock = stubApi(() => [])

    const wrapper = mount(App)
    await flushPromises()

    expect(wrapper.get<HTMLInputElement>('input[type="date"]').element.value).toBe('2026-03-03')
    expect(fetchMock.mock.calls.map(([url]) => requestedDay(url as string))).toContain('2026-03-03')
  })

  it('refetches the picked day and replaces the previous day bookings', async () => {
    const fetchMock = stubApi((day) =>
      day === '2026-03-04'
        ? [bookingOf(2, 2, 'Grace Hopper', 9, '2026-03-04')]
        : [bookingOf(1, 1, 'Ada Lovelace', 10)],
    )

    const wrapper = mount(App)
    await flushPromises()
    expect(wrapper.text()).toContain('Ada Lovelace')

    await wrapper.get<HTMLInputElement>('input[type="date"]').setValue('2026-03-04')
    await flushPromises()

    expect(fetchMock.mock.calls.map(([url]) => requestedDay(url as string))).toContain('2026-03-04')
    expect(wrapper.text()).not.toContain('Ada Lovelace')
    expect(sectionOf(wrapper, 'Room B').text()).toContain('Grace Hopper')
  })

  it('drops the previous day rows while the picked day is still loading', async () => {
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

    const wrapper = mount(App)
    await flushPromises()
    expect(wrapper.text()).toContain('Ada Lovelace')

    await wrapper.get<HTMLInputElement>('input[type="date"]').setValue('2026-03-04')
    await flushPromises()

    // No row from the day just left is shown under the new day, and the skeleton says the day is still
    // arriving instead of an empty schedule claiming it holds nothing.
    expect(wrapper.text()).not.toContain('Ada Lovelace')
    expect(wrapper.find('[data-testid="schedule-loading"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="room-empty"]').exists()).toBe(false)

    // The rooms are already known, so a day change is not a moment to claim they are loading again.
    expect(wrapper.get('#booking-room').text()).not.toContain('Loading rooms…')

    nextDay.resolve(respondWith(200, [bookingOf(2, 2, 'Grace Hopper', 9, '2026-03-04')]))
    await flushPromises()

    expect(sectionOf(wrapper, 'Room B').text()).toContain('Grace Hopper')
  })

  it('returns the view to today in UTC from the today control', async () => {
    const fetchMock = stubApi((day) =>
      day === '2026-03-03'
        ? [bookingOf(1, 1, 'Ada Lovelace', 10)]
        : [bookingOf(2, 2, 'Grace Hopper', 9)],
    )

    const wrapper = mount(App)
    await flushPromises()

    await wrapper.get<HTMLInputElement>('input[type="date"]').setValue('2026-02-20')
    await flushPromises()
    expect(wrapper.get<HTMLInputElement>('input[type="date"]').element.value).toBe('2026-02-20')
    expect(wrapper.text()).toContain('Grace Hopper')

    const todayButton = wrapper
      .findAll('button')
      .find((button) => button.text().includes('Today (UTC)'))

    if (!todayButton) {
      throw new Error('no today control rendered')
    }

    await todayButton.trigger('click')
    await flushPromises()

    expect(wrapper.get<HTMLInputElement>('input[type="date"]').element.value).toBe('2026-03-03')
    expect(fetchMock.mock.calls.map(([url]) => requestedDay(url as string))).toContain('2026-03-03')
    expect(wrapper.text()).toContain('Ada Lovelace')
    expect(wrapper.text()).not.toContain('Grace Hopper')
  })

  it('shows a booking created on the selected day in the refreshed schedule and clears the form', async () => {
    const created = bookingOf(9, 2, 'Katherine Johnson', 9, '2026-03-05')
    let createdYet = false
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      if (init?.method === 'POST') {
        createdYet = true

        return respondWith(201, created)
      }

      return url === '/api/rooms'
        ? respondWith(200, rooms)
        : respondWith(200, createdYet && requestedDay(url) === '2026-03-05' ? [created] : [])
    })
    vi.stubGlobal('fetch', fetchMock)

    const wrapper = mount(App)
    await flushPromises()

    await wrapper.get<HTMLInputElement>('input[type="date"]').setValue('2026-03-05')
    await flushPromises()
    expect(wrapper.get('[data-testid="booking-form"]').text()).toContain('2026-03-05')

    await wrapper.get('#booking-booker-name').setValue('Katherine Johnson')
    await wrapper.get('#booking-room').setValue('2')
    await wrapper.get('#booking-start').setValue('09:00')
    await wrapper.get('#booking-end').setValue('10:00')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    const post = fetchMock.mock.calls.find(([, init]) => init?.method === 'POST')
    expect(post?.[0]).toBe('/api/bookings')
    expect(JSON.parse(String(post?.[1]?.body))).toEqual({
      bookerName: 'Katherine Johnson',
      roomId: 2,
      startAt: '2026-03-05T09:00:00Z',
      endAt: '2026-03-05T10:00:00Z',
    })

    expect(wrapper.get<HTMLInputElement>('#booking-booker-name').element.value).toBe('')
    expect(sectionOf(wrapper, 'Room B').text()).toContain('09:00–10:00 UTC')
    expect(sectionOf(wrapper, 'Room B').text()).toContain('Katherine Johnson')
  })

  it('shows a distinct empty state for a room with no bookings', async () => {
    stubApi(() => [bookingOf(1, 1, 'Ada Lovelace', 10)])

    const wrapper = mount(App)
    await flushPromises()

    const roomB = sectionOf(wrapper, 'Room B')
    expect(roomB.get('[data-testid="room-empty"]').text()).toContain('No bookings for this day.')
    expect(roomB.findAll('[data-testid="booking"]')).toHaveLength(0)

    const roomA = sectionOf(wrapper, 'Room A')
    expect(roomA.find('[data-testid="room-empty"]').exists()).toBe(false)
    expect(roomA.findAll('[data-testid="booking"]')).toHaveLength(1)
  })

  it('shows a fallback instead of a blank page when no rooms exist', async () => {
    stubApi(() => [], [])

    const wrapper = mount(App)
    await flushPromises()

    expect(wrapper.text()).toContain('No rooms are available.')
    expect(wrapper.findAll('[data-testid="room"]')).toHaveLength(0)
  })

  it('shows the error instead of an empty schedule when the day fails to load', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) =>
        url === '/api/rooms'
          ? respondWith(200, rooms)
          : respondWith(500, { title: 'Server error', detail: 'The day listing failed.' }),
      ),
    )

    const wrapper = mount(App)
    await flushPromises()

    const alert = wrapper.get('[role="alert"]')
    expect(alert.text()).toContain('The schedule could not be loaded.')
    expect(alert.text()).toContain('The day listing failed.')
    expect(wrapper.findAll('[data-testid="room"]')).toHaveLength(0)
    expect(wrapper.text()).not.toContain('No bookings for this day.')
  })

  it('reloads the schedule when the failed load is retried', async () => {
    const retry = deferred<StubResponse>()
    let failing = true
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => {
        if (url === '/api/rooms') {
          return respondWith(200, rooms)
        }

        return failing
          ? respondWith(500, { title: 'Server error', detail: 'The day listing failed.' })
          : retry.promise
      }),
    )

    const wrapper = mount(App)
    await flushPromises()
    expect(wrapper.find('[role="alert"]').exists()).toBe(true)

    failing = false
    await wrapper.get('[role="alert"] button').trigger('click')
    await flushPromises()

    // The retry has nothing for the day yet, so it shows the skeleton rather than an empty schedule.
    expect(wrapper.find('[data-testid="schedule-loading"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="room-empty"]').exists()).toBe(false)

    retry.resolve(respondWith(200, [bookingOf(1, 1, 'Ada Lovelace', 10)]))
    await flushPromises()

    expect(wrapper.find('[role="alert"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="schedule-loading"]').exists()).toBe(false)
    expect(sectionOf(wrapper, 'Room A').text()).toContain('Ada Lovelace')
  })

  it('shows a loading state while the request is in flight', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(() => new Promise<StubResponse>(() => {})),
    )

    const wrapper = mount(App)
    await flushPromises()

    expect(wrapper.get('[role="status"]').text()).toContain('Loading the schedule')
    expect(wrapper.findAll('[data-testid="room"]')).toHaveLength(0)

    // The loading treatment is its own shape: not the empty schedule, and not the failure alert.
    const loading = wrapper.get('[data-testid="schedule-loading"]')
    expect(loading.attributes('role')).toBe('status')
    expect(wrapper.find('[data-testid="room-empty"]').exists()).toBe(false)
    expect(wrapper.find('[role="alert"]').exists()).toBe(false)
    expect(wrapper.text()).not.toContain('No rooms are available.')

    // The form says the rooms are still on their way instead of claiming the server has none.
    expect(wrapper.get('#booking-room').text()).toContain('Loading rooms…')
    expect(wrapper.get('#booking-room').text()).not.toContain('No rooms available')
  })

  it('announces a refresh on screen without dropping the day already loaded', async () => {
    const pending = deferred<StubResponse>()
    let listings = 0
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string, init?: RequestInit) => {
        if (url === '/api/rooms') {
          return respondWith(200, rooms)
        }

        if (init?.method === 'DELETE') {
          return respondWith(204, null)
        }

        listings += 1

        return listings === 1
          ? respondWith(200, [bookingOf(1, 1, 'Ada Lovelace', 10)])
          : pending.promise
      }),
    )

    const wrapper = mount(App)
    await flushPromises()
    expect(sectionOf(wrapper, 'Room A').text()).toContain('Ada Lovelace')

    await wrapper.get('[data-testid="cancel-booking"]').trigger('click')
    await flushPromises()

    // The re-read after the cancel is still in flight: the rows stay up, marked busy, with a status of their own.
    expect(wrapper.find('[data-testid="schedule-loading"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="schedule-refreshing"]').attributes('role')).toBe('status')
    expect(wrapper.get('[data-testid="room-grid"]').attributes('aria-busy')).toBe('true')
    expect(sectionOf(wrapper, 'Room A').text()).toContain('Ada Lovelace')

    pending.resolve(respondWith(200, []))
    await flushPromises()

    expect(wrapper.find('[data-testid="schedule-refreshing"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="room-grid"]').attributes('aria-busy')).toBe('false')
    expect(sectionOf(wrapper, 'Room A').text()).toContain('No bookings for this day.')
  })

  it('announces a created booking in the transient message stack, which can be dismissed', async () => {
    const created = bookingOf(9, 2, 'Katherine Johnson', 9)
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string, init?: RequestInit) => {
        if (url === '/api/rooms') {
          return respondWith(200, rooms)
        }

        return init?.method === 'POST' ? respondWith(201, created) : respondWith(200, [])
      }),
    )

    // Attached to the document so the focus assertion below observes the browser's real focus target.
    const wrapper = mount(App, { attachTo: document.body })
    await flushPromises()

    await wrapper.get('#booking-booker-name').setValue('Katherine Johnson')
    await wrapper.get('#booking-room').setValue('2')
    await wrapper.get('#booking-start').setValue('09:00')
    await wrapper.get('#booking-end').setValue('10:00')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    const announcement = wrapper.get('[data-testid="created-success"]')
    expect(announcement.attributes('role')).toBe('status')
    expect(announcement.text()).toContain(
      'Created the 09:00–10:00 UTC Room B booking for Katherine Johnson.',
    )

    // The form keeps its own inline text; the transient message is in addition to it.
    expect(wrapper.get('[data-testid="form-success"]').text()).toContain('Booking created.')

    await announcement.get('[data-testid="dismiss-notice"]').trigger('click')
    await flushPromises()
    expect(wrapper.find('[data-testid="created-success"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="form-success"]').exists()).toBe(true)

    // Dismissing removed the control that had focus, so focus lands on the screen it described instead of
    // being dropped into the document body.
    expect(document.activeElement).toBe(wrapper.get('main').element)
  })

  it('clears point-in-time messages when another UTC day is picked', async () => {
    let active = [bookingOf(1, 1, 'Ada Lovelace', 10)]
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string, init?: RequestInit) => {
        if (url === '/api/rooms') {
          return respondWith(200, rooms)
        }

        if (init?.method === 'DELETE') {
          active = []

          return respondWith(204, null)
        }

        return respondWith(200, active)
      }),
    )

    const wrapper = mount(App)
    await flushPromises()

    await wrapper.get('[data-testid="cancel-booking"]').trigger('click')
    await flushPromises()
    expect(wrapper.find('[data-testid="cancel-success"]').exists()).toBe(true)

    // Returning to the day already on screen changes nothing, so the message about it stays.
    const todayButton = wrapper
      .findAll('button')
      .find((button) => button.text().includes('Today (UTC)'))

    if (!todayButton) {
      throw new Error('no today control rendered')
    }

    await todayButton.trigger('click')
    await flushPromises()
    expect(wrapper.find('[data-testid="cancel-success"]').exists()).toBe(true)

    await wrapper.get('input[type="date"]').setValue('2026-03-04')
    await flushPromises()

    expect(wrapper.find('[data-testid="cancel-success"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="notices"]').exists()).toBe(false)
  })

  it('lays the rooms out in one column on narrow screens and more on wide ones', async () => {
    stubApi(() => [])

    const wrapper = mount(App)
    await flushPromises()

    // Tailwind emits only the literal utilities it finds, so these names are the ones the built stylesheet
    // carries: one column by default, two from the medium breakpoint and three from the extra-large one.
    const grid = wrapper.get('[data-testid="room-grid"]')
    expect(grid.classes()).toEqual(
      expect.arrayContaining(['grid', 'grid-cols-1', 'md:grid-cols-2', 'xl:grid-cols-3']),
    )
    expect(wrapper.get('main').classes()).toContain('max-w-7xl')
  })

  it('cancels only the clicked booking, without confirming, and drops it after the refresh', async () => {
    const confirm = vi.fn()
    vi.stubGlobal('confirm', confirm)

    let active = [bookingOf(1, 1, 'Ada Lovelace', 10), bookingOf(2, 1, 'Grace Hopper', 11)]
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      if (url === '/api/rooms') {
        return respondWith(200, rooms)
      }

      if (init?.method === 'DELETE') {
        active = active.filter((booking) => `/api/bookings/${booking.id}` !== url)

        return respondWith(204, null)
      }

      return respondWith(200, active)
    })
    vi.stubGlobal('fetch', fetchMock)

    const wrapper = mount(App)
    await flushPromises()

    const controls = sectionOf(wrapper, 'Room A').findAll('[data-testid="cancel-booking"]')
    await controls[1]?.trigger('click')
    await flushPromises()

    const deletes = fetchMock.mock.calls.filter(([, init]) => init?.method === 'DELETE')
    expect(deletes.map(([url]) => url)).toEqual(['/api/bookings/2'])

    // Nothing asked first: the click itself sends the request.
    expect(confirm).not.toHaveBeenCalled()

    const roomA = sectionOf(wrapper, 'Room A')
    expect(roomA.text()).toContain('Ada Lovelace')
    expect(roomA.text()).not.toContain('Grace Hopper')
    expect(roomA.findAll('[data-testid="booking"]')).toHaveLength(1)

    // The outcome arrives on the screen's transient channel, and the row is gone because the schedule was
    // re-read rather than edited locally.
    const success = wrapper.get('[data-testid="cancel-success"]')
    expect(success.attributes('role')).toBe('status')
    expect(success.text()).toContain(
      'Cancelled the 11:00–12:00 UTC Room A booking for Grace Hopper',
    )
    expect(fetchMock.mock.calls.at(-1)?.[0]).toContain('/api/bookings?date=2026-03-03')
  })

  it('disables the cancel control and sends one request when it is clicked twice in flight', async () => {
    const response = deferred<StubResponse>()
    const deletes: string[] = []
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string, init?: RequestInit) => {
        if (url === '/api/rooms') {
          return respondWith(200, rooms)
        }

        if (init?.method === 'DELETE') {
          deletes.push(url)

          return response.promise
        }

        return respondWith(200, [bookingOf(1, 1, 'Ada Lovelace', 10)])
      }),
    )

    const wrapper = mount(App)
    await flushPromises()

    const control = wrapper.get('[data-testid="cancel-booking"]')
    await control.trigger('click')
    await control.trigger('click')

    expect(deletes).toEqual(['/api/bookings/1'])
    expect(control.attributes('disabled')).toBeDefined()
    expect(control.attributes('aria-busy')).toBe('true')

    response.resolve(respondWith(204, null))
    await flushPromises()

    expect(deletes).toEqual(['/api/bookings/1'])
  })

  it('reports an already-cancelled booking and refreshes the stale schedule', async () => {
    // The row is on screen, but the server has already cancelled it: the DELETE answers 409 and the
    // refreshed listing no longer holds it at all.
    let active = [bookingOf(1, 1, 'Ada Lovelace', 10)]
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      if (url === '/api/rooms') {
        return respondWith(200, rooms)
      }

      if (init?.method === 'DELETE') {
        active = []

        return respondWith(409, {
          title: 'Booking already cancelled.',
          status: 409,
          detail: 'Booking 1 was already cancelled, so its slot was already free.',
          code: 'already_cancelled',
        })
      }

      return respondWith(200, active)
    })
    vi.stubGlobal('fetch', fetchMock)

    const wrapper = mount(App)
    await flushPromises()
    expect(wrapper.findAll('[data-testid="booking"]')).toHaveLength(1)

    await wrapper.get('[data-testid="cancel-booking"]').trigger('click')
    await flushPromises()

    const failure = wrapper.get('[data-testid="cancel-failure"]')
    expect(failure.attributes('role')).toBe('alert')
    expect(failure.text()).toContain('The schedule was out of date')
    expect(failure.text()).toContain('was already cancelled')
    expect(failure.text()).toContain('Ada Lovelace')

    // The conflict is not a silent success, and the stale row is gone because the day was re-read.
    expect(wrapper.find('[data-testid="cancel-success"]').exists()).toBe(false)
    expect(wrapper.findAll('[data-testid="booking"]')).toHaveLength(0)
    expect(sectionOf(wrapper, 'Room A').find('[data-testid="room-empty"]').exists()).toBe(true)
    expect(fetchMock.mock.calls.at(-1)?.[0]).toContain('/api/bookings?date=2026-03-03')
  })

  it('books the slot a cancel released through the form without reloading the page', async () => {
    let active = [bookingOf(1, 1, 'Ada Lovelace', 10)]
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      if (url === '/api/rooms') {
        return respondWith(200, rooms)
      }

      if (init?.method === 'DELETE') {
        active = active.filter((booking) => `/api/bookings/${booking.id}` !== url)

        return respondWith(204, null)
      }

      if (init?.method === 'POST') {
        const input = JSON.parse(String(init.body)) as {
          bookerName: string
          roomId: number
          startAt: string
          endAt: string
        }

        const created: Booking = {
          id: 42,
          roomId: input.roomId,
          roomName: rooms.find((room) => room.id === input.roomId)?.name ?? 'Room A',
          bookerName: input.bookerName,
          startAt: input.startAt,
          endAt: input.endAt,
        }
        active = [...active, created]

        return respondWith(201, created)
      }

      return respondWith(200, active)
    })
    vi.stubGlobal('fetch', fetchMock)

    const wrapper = mount(App)
    await flushPromises()

    await wrapper.get('[data-testid="cancel-booking"]').trigger('click')
    await flushPromises()
    expect(sectionOf(wrapper, 'Room A').text()).toContain('No bookings for this day.')

    // The freed 10:00–11:00 slot is booked again in the same page, with no remount or navigation.
    await wrapper.get('#booking-booker-name').setValue('Katherine Johnson')
    await wrapper.get('#booking-room').setValue('1')
    await wrapper.get('#booking-start').setValue('10:00')
    await wrapper.get('#booking-end').setValue('11:00')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    const post = fetchMock.mock.calls.find(([, init]) => init?.method === 'POST')
    expect(post?.[0]).toBe('/api/bookings')
    expect(JSON.parse(String(post?.[1]?.body))).toEqual({
      bookerName: 'Katherine Johnson',
      roomId: 1,
      startAt: '2026-03-03T10:00:00Z',
      endAt: '2026-03-03T11:00:00Z',
    })

    const roomA = sectionOf(wrapper, 'Room A')
    expect(roomA.findAll('[data-testid="booking"]')).toHaveLength(1)
    expect(roomA.text()).toContain('10:00–11:00 UTC')
    expect(roomA.text()).toContain('Katherine Johnson')
    expect(wrapper.get('[data-testid="form-success"]').text()).toContain('Booking created.')
  })
})
