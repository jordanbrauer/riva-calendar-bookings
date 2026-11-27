import type { Booking } from './api'
import { formatUtcTime } from './time'

/**
 * Names one booking the way every message on the screen does — its UTC interval, its room and its booker —
 * so a success, a cancellation and a stale-schedule explanation all read alike and no message ever reads as
 * "something went wrong".
 */
export function describeBooking(booking: Booking): string {
  const interval = `${formatUtcTime(booking.startAt)}–${formatUtcTime(booking.endAt)} UTC`

  return `the ${interval} ${booking.roomName} booking for ${booking.bookerName}`
}
