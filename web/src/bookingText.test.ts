import { describe, expect, it } from 'vitest'
import { describeBooking } from './bookingText'

describe('describeBooking', () => {
  it('names the interval in UTC with the room and the booker', () => {
    const text = describeBooking({
      id: 7,
      roomId: 2,
      roomName: 'Room B',
      bookerName: 'Grace Hopper',
      startAt: '2026-03-03T09:00:00Z',
      endAt: '2026-03-03T10:30:00Z',
    })

    expect(text).toBe('the 09:00–10:30 UTC Room B booking for Grace Hopper')
  })

  it('reads the instant in UTC even when the server sent it with an offset', () => {
    const text = describeBooking({
      id: 8,
      roomId: 1,
      roomName: 'Room A',
      bookerName: 'Ada Lovelace',
      startAt: '2026-03-03T11:00:00+02:00',
      endAt: '2026-03-03T12:00:00+02:00',
    })

    expect(text).toBe('the 09:00–10:00 UTC Room A booking for Ada Lovelace')
  })
})
