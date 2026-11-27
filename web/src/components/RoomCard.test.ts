import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import type { Booking } from '../api'
import RoomCard from './RoomCard.vue'

const room = { id: 1, name: 'Room A' }

const booking: Booking = {
  id: 7,
  roomId: 1,
  roomName: 'Room A',
  bookerName: 'Ada Lovelace',
  startAt: '2026-03-02T10:00:00Z',
  endAt: '2026-03-02T11:00:00Z',
}

describe('RoomCard', () => {
  it('renders one section titled with the room name and lists that room bookings', () => {
    const wrapper = mount(RoomCard, { props: { room, bookings: [booking] } })

    expect(wrapper.get('section').element.tagName).toBe('SECTION')
    expect(wrapper.get('h2').text()).toBe('Room A')
    expect(wrapper.get('[data-testid="booking"]').text()).toContain('Ada Lovelace')
    expect(wrapper.find('[data-testid="room-empty"]').exists()).toBe(false)
  })

  it('shows a distinct empty state for a room with no bookings', () => {
    const wrapper = mount(RoomCard, { props: { room, bookings: [] } })

    expect(wrapper.get('[data-testid="room-empty"]').text()).toContain('No bookings for this day.')
    expect(wrapper.findAll('[data-testid="booking"]')).toHaveLength(0)
  })
})
