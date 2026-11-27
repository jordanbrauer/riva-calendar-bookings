import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import type { Booking } from '../api'
import BookingList from './BookingList.vue'

const booking: Booking = {
  id: 7,
  roomId: 1,
  roomName: 'Room A',
  bookerName: 'Ada Lovelace',
  startAt: '2026-03-02T10:00:00Z',
  endAt: '2026-03-02T11:00:00Z',
}

describe('BookingList', () => {
  it('renders each booking as its own 24-hour UTC range with the booker name', () => {
    const wrapper = mount(BookingList, { props: { bookings: [booking] } })
    const row = wrapper.get('[data-testid="booking"]')

    expect(wrapper.findAll('[data-testid="booking"]')).toHaveLength(1)
    expect(row.text()).toContain('10:00–11:00 UTC')
    expect(row.text()).toContain('Ada Lovelace')
  })

  it('lists adjacent bookings separately instead of merging them', () => {
    const adjacent: Booking = {
      ...booking,
      id: 8,
      bookerName: 'Grace Hopper',
      startAt: '2026-03-02T11:00:00Z',
      endAt: '2026-03-02T12:00:00Z',
    }

    const wrapper = mount(BookingList, { props: { bookings: [booking, adjacent] } })
    const rows = wrapper.findAll('[data-testid="booking"]')

    expect(rows).toHaveLength(2)
    expect(rows[0]?.text()).toContain('10:00–11:00 UTC')
    expect(rows[0]?.text()).toContain('Ada Lovelace')
    expect(rows[1]?.text()).toContain('11:00–12:00 UTC')
    expect(rows[1]?.text()).toContain('Grace Hopper')
  })

  it('renders a single-digit hour with a leading zero', () => {
    const early: Booking = {
      ...booking,
      startAt: '2026-03-02T09:05:00Z',
      endAt: '2026-03-02T09:35:00Z',
    }

    const wrapper = mount(BookingList, { props: { bookings: [early] } })

    expect(wrapper.get('[data-testid="booking"]').text()).toContain('09:05–09:35 UTC')
  })

  it('gives every booking its own cancel control labelled with that booking', () => {
    const second: Booking = {
      ...booking,
      id: 8,
      roomId: 2,
      roomName: 'Room B',
      bookerName: 'Grace Hopper',
      startAt: '2026-03-02T11:00:00Z',
      endAt: '2026-03-02T12:00:00Z',
    }

    const wrapper = mount(BookingList, { props: { bookings: [booking, second] } })
    const controls = wrapper.findAll('[data-testid="cancel-booking"]')

    expect(controls).toHaveLength(2)
    // The icon is decorative, so the accessible name is the visually hidden text on each control.
    expect(controls[0]?.text()).toBe(
      'Cancel the 10:00–11:00 UTC booking for Ada Lovelace in Room A',
    )
    expect(controls[1]?.text()).toBe(
      'Cancel the 11:00–12:00 UTC booking for Grace Hopper in Room B',
    )
  })

  it('emits the clicked row booking and nothing else', async () => {
    const second: Booking = {
      ...booking,
      id: 8,
      bookerName: 'Grace Hopper',
      startAt: '2026-03-02T11:00:00Z',
      endAt: '2026-03-02T12:00:00Z',
    }

    const wrapper = mount(BookingList, { props: { bookings: [booking, second] } })
    await wrapper.findAll('[data-testid="cancel-booking"]')[1]?.trigger('click')

    expect(wrapper.emitted('cancel')).toEqual([[second]])
  })

  it('disables only the control whose cancellation is in flight', () => {
    const second: Booking = { ...booking, id: 8, bookerName: 'Grace Hopper' }

    const wrapper = mount(BookingList, {
      props: { bookings: [booking, second], cancellingIds: [8] },
    })
    const controls = wrapper.findAll('[data-testid="cancel-booking"]')

    expect(controls[0]?.attributes('disabled')).toBeUndefined()
    expect(controls[1]?.attributes('disabled')).toBeDefined()
    expect(controls[1]?.attributes('aria-busy')).toBe('true')
    expect(controls[0]?.attributes('aria-busy')).toBe('false')
  })
})
