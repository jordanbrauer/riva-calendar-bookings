import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App.vue'
import type { Booking, Room } from './api'

/**
 * The assessment's frontend interaction test: it drives the composed application through the DOM a user
 * sees, with `fetch` stubbed so no backend runs. Each case routes its stubs by method and path — never by
 * call order — asserts user-visible text and rendered rows, and inspects the requests the app actually sent.
 */

const day = '2026-03-03'

const rooms: Room[] = [
  { id: 1, name: 'Room A' },
  { id: 2, name: 'Room B' },
  { id: 3, name: 'Room C' },
]

/** One booking on the pinned UTC day, in the shape `GET /api/bookings` returns it. */
function bookingOf(id: number, roomId: number, bookerName: string, startHour: number): Booking {
  const roomName = rooms.find((room) => room.id === roomId)?.name ?? 'Room A'
  const start = `${String(startHour).padStart(2, '0')}:00:00`
  const end = `${String(startHour + 1).padStart(2, '0')}:00:00`

  return {
    id,
    roomId,
    roomName,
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

interface StubRequest {
  method: string
  url: string
  body: unknown
}

interface Reply {
  status: number
  body?: unknown
}

type Route = (request: StubRequest) => Reply

/** The path a request reaches, without the query, so routes are keyed by endpoint. */
function pathOf(url: string): string {
  return new URL(url, 'http://localhost').pathname
}

/**
 * Installs the fetch stub and records every request. Routes are keyed `METHOD /path`, so one route answers
 * the first load and the re-read after a cancel alike, and a POST or DELETE is answered by its own route
 * rather than by being the second call. A request no case stubbed throws instead of reaching the network.
 */
function stubApi(routes: Record<string, Route>) {
  const requests: StubRequest[] = []

  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init?: RequestInit) => {
      const request: StubRequest = {
        method: init?.method ?? 'GET',
        url,
        body: init?.body === undefined ? undefined : JSON.parse(String(init.body)),
      }
      requests.push(request)

      const route = routes[`${request.method} ${pathOf(url)}`]

      if (route === undefined) {
        throw new Error(`unstubbed request ${request.method} ${url}`)
      }

      const reply = route(request)

      return respondWith(reply.status, reply.body ?? null)
    }),
  )

  return {
    requests,
    sent: (method: string) => requests.filter((request) => request.method === method),
  }
}

/** Mounts the whole app and lets its first load settle. */
async function mountApp() {
  const wrapper = mount(App)
  await flushPromises()

  return wrapper
}

type MountedApp = Awaited<ReturnType<typeof mountApp>>

/** The section rendered for one room, found by its heading, as a user reads it. */
function sectionOf(wrapper: MountedApp, roomName: string) {
  const section = wrapper.findAll('[data-testid="room"]').find((candidate) => {
    return candidate.get('h2').text() === roomName
  })

  if (!section) {
    throw new Error(`no section rendered for ${roomName}`)
  }

  return section
}

/** The rendered row of one booker, found by its text rather than by its position. */
function rowOf(wrapper: MountedApp, bookerName: string) {
  const row = wrapper.findAll('[data-testid="booking"]').find((candidate) => {
    return candidate.text().includes(bookerName)
  })

  if (!row) {
    throw new Error(`no booking row rendered for ${bookerName}`)
  }

  return row
}

/** Fills the booking form as a user would and submits it. */
async function book(
  wrapper: MountedApp,
  values: { bookerName: string; room: number; start: string; end: string },
): Promise<void> {
  await wrapper.get('#booking-booker-name').setValue(values.bookerName)
  await wrapper.get('#booking-room').setValue(String(values.room))
  await wrapper.get('#booking-start').setValue(values.start)
  await wrapper.get('#booking-end').setValue(values.end)
  await wrapper.get('form').trigger('submit')
  await flushPromises()
}

describe('booking interaction', () => {
  beforeEach(() => {
    // Only Date is faked, so promise-based awaits still use real timers. The instant's UTC date is
    // 2026-03-03 while its date in a negative-offset zone is still 2026-03-02, so the day the app sends is
    // the UTC one wherever the suite runs.
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-03-03T04:30:00Z'))
  })

  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
  })

  it('renders the conflict for a rejected booking and adds no booking row', async () => {
    const existing = bookingOf(7, 1, 'Ada Lovelace', 10)

    const api = stubApi({
      'GET /api/rooms': () => ({ status: 200, body: rooms }),
      'GET /api/bookings': () => ({ status: 200, body: [existing] }),
      // The API's real 409 body: the machine-readable code plus the booking that holds the time.
      'POST /api/bookings': () => ({
        status: 409,
        body: {
          type: 'https://tools.ietf.org/html/rfc9110#section-15.5.10',
          title: 'Room already booked.',
          status: 409,
          detail: 'The room is booked from 2026-03-03T10:00:00Z to 2026-03-03T11:00:00Z.',
          code: 'booking_conflict',
          booking: {
            id: 7,
            roomId: 1,
            roomName: 'Room A',
            startAt: '2026-03-03T10:00:00Z',
            endAt: '2026-03-03T11:00:00Z',
          },
        },
      }),
    })

    const wrapper = await mountApp()
    await book(wrapper, { bookerName: 'Grace Hopper', room: 1, start: '10:30', end: '11:30' })

    // The request the form produced: the chosen room and the overlapping interval on the selected day.
    expect(api.sent('POST').map(({ url, body }) => ({ url, body }))).toEqual([
      {
        url: '/api/bookings',
        body: {
          bookerName: 'Grace Hopper',
          roomId: 1,
          startAt: '2026-03-03T10:30:00Z',
          endAt: '2026-03-03T11:30:00Z',
        },
      },
    ])

    const conflict = wrapper.get('[data-testid="form-conflict"]')
    expect(conflict.attributes('role')).toBe('alert')
    expect(conflict.text()).toContain('That time is already taken.')
    expect(conflict.text()).toContain('Room A')
    expect(conflict.text()).toContain('10:00')
    expect(conflict.text()).toContain('11:00')
    expect(conflict.text()).toContain('UTC')

    // A taken slot is neither a generic failure nor a success.
    expect(wrapper.find('[data-testid="form-failure"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="form-success"]').exists()).toBe(false)

    // The schedule still shows exactly the booking that already existed: no row for the rejected request.
    expect(wrapper.findAll('[data-testid="booking"]')).toHaveLength(1)
    const roomA = sectionOf(wrapper, 'Room A')
    expect(roomA.findAll('[data-testid="booking"]')).toHaveLength(1)
    expect(roomA.text()).toContain('Ada Lovelace')
    expect(roomA.text()).toContain('10:00–11:00 UTC')
    expect(roomA.text()).not.toContain('Grace Hopper')
  })

  it('renders a 400 field error beside the offending field and adds no booking row', async () => {
    const bookerNameError = 'The booker name cannot contain control characters.'
    // U+0007 is a control character the API rejects and the form cannot predict, so the request is sent
    // and the server is the one that names the offending field.
    const rejectedName = 'Ada\u0007Lovelace'

    stubApi({
      'GET /api/rooms': () => ({ status: 200, body: rooms }),
      'GET /api/bookings': () => ({ status: 200, body: [] }),
      'POST /api/bookings': () => ({
        status: 400,
        body: {
          type: 'https://tools.ietf.org/html/rfc9110#section-15.5.1',
          title: 'One or more validation errors occurred.',
          status: 400,
          code: 'validation_failed',
          errors: { bookerName: [bookerNameError] },
        },
      }),
    })

    const wrapper = await mountApp()
    await book(wrapper, { bookerName: rejectedName, room: 2, start: '09:00', end: '10:00' })

    // The message lands beside the field that owns it, is announced, and appears nowhere else.
    expect(wrapper.get('[data-testid="field-bookerName"]').text()).toContain(bookerNameError)
    expect(wrapper.get('[data-testid="field-roomId"]').text()).not.toContain(bookerNameError)
    expect(wrapper.get('[data-testid="field-startAt"]').text()).not.toContain(bookerNameError)
    expect(wrapper.get('[data-testid="field-endAt"]').text()).not.toContain(bookerNameError)
    expect(wrapper.get('[data-testid="field-errors-announcement"]').text()).toContain(
      bookerNameError,
    )

    // Nothing typed is discarded, and the rejected request added no row.
    expect(wrapper.get<HTMLInputElement>('#booking-booker-name').element.value).toBe(rejectedName)
    expect(wrapper.get<HTMLInputElement>('#booking-start').element.value).toBe('09:00')
    expect(wrapper.get<HTMLInputElement>('#booking-end').element.value).toBe('10:00')
    expect(wrapper.findAll('[data-testid="booking"]')).toHaveLength(0)
    expect(sectionOf(wrapper, 'Room B').get('[data-testid="room-empty"]').text()).toContain(
      'No bookings for this day.',
    )

    // A rejected field is neither a conflict nor a generic failure nor a success.
    expect(wrapper.find('[data-testid="form-conflict"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="form-failure"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="form-success"]').exists()).toBe(false)
  })

  it('cancels one booking with a DELETE for its identity and removes its row', async () => {
    let active = [bookingOf(1, 1, 'Ada Lovelace', 10), bookingOf(2, 1, 'Grace Hopper', 11)]

    const api = stubApi({
      'GET /api/rooms': () => ({ status: 200, body: rooms }),
      'GET /api/bookings': () => ({ status: 200, body: active }),
      'DELETE /api/bookings/2': () => {
        active = active.filter((booking) => booking.id !== 2)

        return { status: 204 }
      },
    })

    const wrapper = await mountApp()
    expect(sectionOf(wrapper, 'Room A').findAll('[data-testid="booking"]')).toHaveLength(2)

    await rowOf(wrapper, 'Grace Hopper').get('[data-testid="cancel-booking"]').trigger('click')
    await flushPromises()

    // Exactly one DELETE, for the clicked row's identity and no other.
    expect(api.sent('DELETE').map(({ method, url }) => `${method} ${url}`)).toEqual([
      'DELETE /api/bookings/2',
    ])

    // The row is gone after the schedule is re-read, while the untouched booking is still rendered.
    const roomA = sectionOf(wrapper, 'Room A')
    expect(roomA.findAll('[data-testid="booking"]')).toHaveLength(1)
    expect(roomA.text()).toContain('Ada Lovelace')
    expect(roomA.text()).toContain('10:00–11:00 UTC')
    expect(roomA.text()).not.toContain('Grace Hopper')
    expect(wrapper.findAll('[data-testid="booking"]')).toHaveLength(1)

    const success = wrapper.get('[data-testid="cancel-success"]')
    expect(success.attributes('role')).toBe('status')
    expect(success.text()).toContain(
      'Cancelled the 11:00–12:00 UTC Room A booking for Grace Hopper.',
    )
  })
})
