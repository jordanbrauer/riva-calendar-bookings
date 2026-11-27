import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Booking, Room } from '../api'
import BookingForm from './BookingForm.vue'

const day = '2026-03-03'

const rooms: Room[] = [
  { id: 1, name: 'Room A' },
  { id: 2, name: 'Room B' },
  { id: 3, name: 'Room C' },
]

const createdBooking: Booking = {
  id: 9,
  roomId: 1,
  roomName: 'Room A',
  bookerName: 'Ada Lovelace',
  startAt: `${day}T10:00:00Z`,
  endAt: `${day}T11:00:00Z`,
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

interface FetchCall {
  url: string
  init?: RequestInit
}

/**
 * Stubs `fetch` and records every call, so a test can assert that a rejected input never left the page and
 * that a repeated click did not become a second request.
 */
function stubFetch(handler: (url: string, init?: RequestInit) => Promise<StubResponse>) {
  const calls: FetchCall[] = []
  const mock = vi.fn(async (url: string, init?: RequestInit) => {
    calls.push({ url, init })

    return handler(url, init)
  })
  vi.stubGlobal('fetch', mock)

  return { calls, posts: () => calls.filter((call) => call.init?.method === 'POST') }
}

function mountForm() {
  return mount(BookingForm, { props: { day, rooms } })
}

type Form = ReturnType<typeof mountForm>

/** Fills the form as a user would, leaving any value the case does not mention at its valid default. */
async function fill(
  wrapper: Form,
  values: { bookerName?: string; room?: number; start?: string; end?: string } = {},
): Promise<void> {
  const { bookerName = 'Ada Lovelace', room, start = '10:00', end = '11:00' } = values

  await wrapper.get('#booking-booker-name').setValue(bookerName)

  if (room !== undefined) {
    await wrapper.get('#booking-room').setValue(String(room))
  }

  await wrapper.get('#booking-start').setValue(start)
  await wrapper.get('#booking-end').setValue(end)
}

async function submit(wrapper: Form): Promise<void> {
  await wrapper.get('form').trigger('submit')
  await flushPromises()
}

/** The JSON body of the one create request the form made. */
function sentBody(wrapper: ReturnType<typeof stubFetch>): unknown {
  const [post] = wrapper.posts()

  if (!post) {
    throw new Error('no create request was sent')
  }

  return JSON.parse(String(post.init?.body))
}

describe('BookingForm', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('composes the name, the chosen room and both times with the selected UTC day', async () => {
    const fetch = stubFetch(async () => respondWith(201, createdBooking))

    const wrapper = mountForm()
    await fill(wrapper, { room: 2, start: '13:30', end: '14:15' })
    await submit(wrapper)

    expect(fetch.posts()).toHaveLength(1)
    expect(fetch.calls[0]?.url).toBe('/api/bookings')
    expect(fetch.calls[0]?.init?.method).toBe('POST')
    expect(sentBody(fetch)).toEqual({
      bookerName: 'Ada Lovelace',
      roomId: 2,
      startAt: '2026-03-03T13:30:00Z',
      endAt: '2026-03-03T14:15:00Z',
    })
  })

  it('offers every room in a native select, defaulting to the first', () => {
    const wrapper = mountForm()
    const select = wrapper.get<HTMLSelectElement>('#booking-room')

    expect(select.element.tagName).toBe('SELECT')
    expect(select.findAll('option').map((option) => option.text())).toEqual([
      'Room A',
      'Room B',
      'Room C',
    ])
    expect(select.element.value).toBe('1')
  })

  it('states the UTC day it will book, so the composed instants are visible', () => {
    const wrapper = mountForm()

    expect(wrapper.get('form').text()).toContain('2026-03-03')
    expect(wrapper.get('form').text()).toContain('UTC')
  })

  it('refuses an end that is not after the start without sending a request', async () => {
    const fetch = stubFetch(async () => respondWith(201, createdBooking))

    const wrapper = mountForm()
    await fill(wrapper, { start: '11:00', end: '10:00' })
    await submit(wrapper)

    expect(fetch.calls).toHaveLength(0)
    expect(wrapper.get('[data-testid="field-endAt"]').text()).toContain(
      'The end time must be after the start time.',
    )
    expect(wrapper.get('[data-testid="field-startAt"]').text()).not.toContain(
      'The end time must be after the start time.',
    )
  })

  it('refuses an end that equals the start without sending a request', async () => {
    const fetch = stubFetch(async () => respondWith(201, createdBooking))

    const wrapper = mountForm()
    await fill(wrapper, { start: '11:00', end: '11:00' })
    await submit(wrapper)

    expect(fetch.calls).toHaveLength(0)
    expect(wrapper.get('[data-testid="field-endAt"]').text()).toContain(
      'The end time must be after the start time.',
    )
  })

  it('refuses a booker name longer than 140 characters without sending a request', async () => {
    const fetch = stubFetch(async () => respondWith(201, createdBooking))

    const wrapper = mountForm()
    await fill(wrapper, { bookerName: 'a'.repeat(141) })
    await submit(wrapper)

    expect(fetch.calls).toHaveLength(0)
    expect(wrapper.get('[data-testid="field-bookerName"]').text()).toContain(
      'The booker name must be at most 140 characters long.',
    )
  })

  it('accepts a booker name of exactly 140 characters', async () => {
    const fetch = stubFetch(async () => respondWith(201, createdBooking))

    const wrapper = mountForm()
    await fill(wrapper, { bookerName: 'a'.repeat(140) })
    await submit(wrapper)

    expect(fetch.posts()).toHaveLength(1)
  })

  it('refuses a blank booker name and a missing time without sending a request', async () => {
    const fetch = stubFetch(async () => respondWith(201, createdBooking))

    const wrapper = mountForm()
    await fill(wrapper, { bookerName: '   ', start: '', end: '' })
    await submit(wrapper)

    expect(fetch.calls).toHaveLength(0)
    expect(wrapper.get('[data-testid="field-bookerName"]').text()).toContain(
      'The booker name is required and cannot be blank.',
    )
    expect(wrapper.get('[data-testid="field-startAt"]').text()).toContain(
      'Enter a start time as HH:mm.',
    )
    expect(wrapper.get('[data-testid="field-endAt"]').text()).toContain(
      'Enter an end time as HH:mm.',
    )
  })

  it('disables submit while the request is in flight and ignores repeated submits', async () => {
    const pending = deferred<StubResponse>()
    const fetch = stubFetch(() => pending.promise)

    const wrapper = mountForm()
    await fill(wrapper)
    const button = wrapper.get('[data-testid="booking-submit"]')

    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(button.attributes('disabled')).toBeDefined()
    expect(button.text()).toContain('Booking…')

    // A disabled control does not fire a click in a browser, but a repeat dispatch, an Enter key and a
    // second submit event must all stay no-ops rather than issue another booking.
    await button.trigger('click')
    await button.trigger('click')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(fetch.posts()).toHaveLength(1)

    pending.resolve(respondWith(201, createdBooking))
    await flushPromises()

    expect(button.attributes('disabled')).toBeUndefined()
  })

  it('shows each field error next to its field, keeps the values and announces them', async () => {
    const bookerNameError = 'The booker name cannot contain control characters.'
    const endAtError =
      'The booking must end by 2026-03-04T00:00:00Z, the end of the UTC day it starts in.'
    stubFetch(async () =>
      respondWith(400, {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: { bookerName: [bookerNameError], endAt: [endAtError] },
      }),
    )

    const wrapper = mountForm()
    await fill(wrapper, { start: '22:00', end: '23:00' })
    await submit(wrapper)

    expect(wrapper.get('[data-testid="field-bookerName"]').text()).toContain(bookerNameError)
    expect(wrapper.get('[data-testid="field-endAt"]').text()).toContain(endAtError)
    expect(wrapper.get('[data-testid="field-startAt"]').text()).not.toContain(endAtError)
    expect(wrapper.get('[data-testid="field-roomId"]').text()).not.toContain(bookerNameError)

    // Nothing the user typed is thrown away by a rejected request.
    expect(wrapper.get<HTMLInputElement>('#booking-booker-name').element.value).toBe('Ada Lovelace')
    expect(wrapper.get<HTMLInputElement>('#booking-start').element.value).toBe('22:00')
    expect(wrapper.get<HTMLInputElement>('#booking-end').element.value).toBe('23:00')
    expect(wrapper.emitted('created')).toBeUndefined()

    const announcement = wrapper.get('[data-testid="field-errors-announcement"]')
    expect(announcement.attributes('aria-live')).toBe('assertive')
    expect(announcement.text()).toContain(bookerNameError)
    expect(announcement.text()).toContain(endAtError)
  })

  it('renders field errors a framework body keys by JSON path', async () => {
    const endAtError = 'The end time must be after the start time.'
    stubFetch(async () =>
      respondWith(400, {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: { '$.endAt': [endAtError] },
      }),
    )

    const wrapper = mountForm()
    await fill(wrapper)
    await submit(wrapper)

    expect(wrapper.get('[data-testid="field-endAt"]').text()).toContain(endAtError)
  })

  it('surfaces a 400 that names no field instead of looking like a successful submit', async () => {
    stubFetch(async () =>
      respondWith(400, {
        title: 'Bad request.',
        status: 400,
        detail: 'The request body is unusable.',
      }),
    )

    const wrapper = mountForm()
    await fill(wrapper)
    await submit(wrapper)

    expect(wrapper.get('[data-testid="form-failure"]').text()).toContain(
      'The request body is unusable.',
    )
    expect(wrapper.emitted('created')).toBeUndefined()
  })

  it('shows a conflict naming the room and the blocking interval, distinct from a failure', async () => {
    stubFetch(async () =>
      respondWith(409, {
        title: 'Room already booked.',
        status: 409,
        detail: 'The room is booked from 2026-03-03T10:30:00Z to 2026-03-03T11:30:00Z.',
        code: 'booking_conflict',
        booking: {
          id: 7,
          roomId: 1,
          roomName: 'Room A',
          startAt: '2026-03-03T10:30:00Z',
          endAt: '2026-03-03T11:30:00Z',
        },
      }),
    )

    const wrapper = mountForm()
    await fill(wrapper)
    await submit(wrapper)

    const conflict = wrapper.get('[data-testid="form-conflict"]')
    expect(conflict.attributes('role')).toBe('alert')
    expect(conflict.text()).toContain('That time is already taken.')
    expect(conflict.text()).toContain('Room A')
    expect(conflict.text()).toContain('10:30')
    expect(conflict.text()).toContain('11:30')
    expect(conflict.text()).toContain('UTC')

    // A taken slot is not a generic failure, and it is not a field error either.
    expect(wrapper.find('[data-testid="form-failure"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="field-errors-announcement"]').text()).toBe('')
    expect(wrapper.get<HTMLInputElement>('#booking-booker-name').element.value).toBe('Ada Lovelace')
    expect(wrapper.emitted('created')).toBeUndefined()
  })

  it('shows a failure message for a rejected request that is not a conflict', async () => {
    stubFetch(async () =>
      respondWith(503, {
        title: 'Database busy.',
        status: 503,
        detail:
          'The database stayed locked for longer than this request could wait; retry the request.',
      }),
    )

    const wrapper = mountForm()
    await fill(wrapper)
    await submit(wrapper)

    expect(wrapper.get('[data-testid="form-failure"]').text()).toContain('retry the request')
    expect(wrapper.find('[data-testid="form-conflict"]').exists()).toBe(false)
  })

  it('shows a readable failure when the request never reaches the server', async () => {
    const wrapper = mountForm()

    vi.stubGlobal(
      'fetch',
      vi.fn(async () => {
        throw new TypeError('Failed to fetch')
      }),
    )

    await fill(wrapper)
    await submit(wrapper)

    expect(wrapper.get('[data-testid="form-failure"]').text()).toContain(
      'The booking could not be created.',
    )

    // A failed request must leave the form usable rather than stuck in flight.
    expect(wrapper.get('[data-testid="booking-submit"]').attributes('disabled')).toBeUndefined()
  })

  it('clears the form and reports the created booking on success', async () => {
    stubFetch(async () => respondWith(201, createdBooking))

    const wrapper = mountForm()
    await fill(wrapper, { room: 3 })
    await submit(wrapper)

    expect(wrapper.emitted('created')).toHaveLength(1)
    expect(wrapper.get<HTMLInputElement>('#booking-booker-name').element.value).toBe('')
    expect(wrapper.get<HTMLInputElement>('#booking-start').element.value).toBe('')
    expect(wrapper.get<HTMLInputElement>('#booking-end').element.value).toBe('')
    expect(wrapper.get<HTMLSelectElement>('#booking-room').element.value).toBe('1')
    expect(wrapper.get('[data-testid="form-success"]').text()).toContain('Booking created.')
  })

  it('hands the created booking to the screen so it can be announced in full', async () => {
    stubFetch(async () => respondWith(201, createdBooking))

    const wrapper = mountForm()
    await fill(wrapper, { room: 1 })
    await submit(wrapper)

    // The form owns the request, the screen owns the message: the event carries the booking, not a sentence.
    expect(wrapper.emitted('created')).toEqual([[createdBooking]])
  })

  it('shows that the rooms are still loading instead of claiming none exist', async () => {
    const wrapper = mount(BookingForm, { props: { day, rooms: [], loading: true } })

    const select = wrapper.get<HTMLSelectElement>('#booking-room')
    expect(select.findAll('option').map((option) => option.text())).toEqual(['Loading rooms…'])

    // The first answer replaces the placeholder with the rooms it brought.
    await wrapper.setProps({ rooms, loading: false })

    expect(wrapper.get<HTMLSelectElement>('#booking-room').element.value).toBe('1')
    expect(wrapper.get<HTMLSelectElement>('#booking-room').text()).not.toContain('Loading rooms…')
  })

  it('reports no rooms only once the load has answered and found none', () => {
    const wrapper = mount(BookingForm, { props: { day, rooms: [], loading: false } })

    expect(wrapper.get<HTMLSelectElement>('#booking-room').text()).toContain('No rooms available')
  })

  it('clears the previous explanation as soon as the user edits a field', async () => {
    stubFetch(async () =>
      respondWith(409, {
        title: 'Room already booked.',
        status: 409,
        code: 'booking_conflict',
        booking: {
          id: 7,
          roomId: 1,
          roomName: 'Room A',
          startAt: '2026-03-03T10:30:00Z',
          endAt: '2026-03-03T11:30:00Z',
        },
      }),
    )

    const wrapper = mountForm()
    await fill(wrapper)
    await submit(wrapper)
    expect(wrapper.find('[data-testid="form-conflict"]').exists()).toBe(true)

    // The conflict described the values of the rejected attempt; the next edit answers it, so it goes without
    // waiting for another submit.
    await wrapper.get('#booking-end').setValue('11:30')

    expect(wrapper.find('[data-testid="form-conflict"]').exists()).toBe(false)
  })

  it('clears field errors and the success text on the next edit', async () => {
    stubFetch(async () => respondWith(201, createdBooking))

    const wrapper = mountForm()
    await fill(wrapper, { start: '11:00', end: '10:00' })
    await submit(wrapper)
    expect(wrapper.get('[data-testid="field-endAt"]').text()).toContain(
      'The end time must be after the start time.',
    )

    await wrapper.get('#booking-end').setValue('12:00')
    expect(wrapper.get('[data-testid="field-endAt"]').text()).not.toContain(
      'The end time must be after the start time.',
    )
    expect(wrapper.get('[data-testid="field-errors-announcement"]').text()).toBe('')

    await submit(wrapper)
    expect(wrapper.get('[data-testid="form-success"]').text()).toContain('Booking created.')

    await wrapper.get('#booking-booker-name').setValue('Grace Hopper')
    expect(wrapper.find('[data-testid="form-success"]').exists()).toBe(false)
  })

  it('renders a spinner in the submit control only while the request is in flight', async () => {
    const pending = deferred<StubResponse>()
    stubFetch(() => pending.promise)

    const wrapper = mountForm()
    await fill(wrapper)

    const idle = wrapper.get('[data-testid="booking-submit"] svg')
    expect(idle.classes()).not.toContain('motion-safe:animate-spin')

    await wrapper.get('form').trigger('submit')
    await flushPromises()

    const inFlight = wrapper.get('[data-testid="booking-submit"] svg')
    expect(inFlight.classes()).toContain('motion-safe:animate-spin')
    expect(inFlight.classes()).toContain('motion-reduce:animate-none')

    pending.resolve(respondWith(201, createdBooking))
    await flushPromises()
  })
})
