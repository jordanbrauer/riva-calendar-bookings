import { ref } from 'vue'
import { ApiError, type Booking, cancelBooking } from './api'
import { describeBooking } from './bookingText'
import type { NoticeStore } from './useNotices'

const networkFailureMessage = 'Check that the application is running and try again.'

/**
 * Explains a rejected cancellation. A booking that was already cancelled, or that no longer exists, means
 * this screen was stale rather than that the request was wrong, so it says that instead of repeating the
 * server's sentence; every other failure is reported with the server's own readable message.
 */
function failureText(booking: Booking, reason: unknown): string {
  if (!(reason instanceof ApiError)) {
    return `Could not cancel ${describeBooking(booking)}. ${networkFailureMessage}`
  }

  if (reason.code === 'already_cancelled') {
    return `The schedule was out of date: ${describeBooking(booking)} was already cancelled. It has been refreshed.`
  }

  if (reason.code === 'booking_not_found') {
    return `The schedule was out of date: ${describeBooking(booking)} no longer exists, so it could not be cancelled. It has been refreshed.`
  }

  return `Could not cancel ${describeBooking(booking)}. ${reason.message}`
}

/**
 * Owns cancellation for the schedule screen: which rows have a request in flight and what the attempts have
 * to say. Cancellation is sent the moment the control is clicked — nothing is confirmed first, because a
 * cancel only releases a slot and booking it again is the recovery — and the schedule is re-read afterwards
 * whether the request succeeded or failed: the server, not this client, decides which rows are still active.
 *
 * Requests are tracked per booking, so a second click on the same row is a no-op while its request is in
 * flight while another row stays usable. Outcomes are pushed into the shared notice store rather than into a
 * single slot, so two overlapping cancellations both report how they ended. Starting one clears the
 * cancellations' earlier outcome — it describes a booking that is no longer the one being worked on — while
 * leaving any message about a created booking alone.
 */
export function useCancellation(refresh: () => Promise<void>, notices: NoticeStore) {
  const cancellingIds = ref<number[]>([])

  async function cancel(booking: Booking): Promise<void> {
    if (cancellingIds.value.includes(booking.id)) {
      return
    }

    cancellingIds.value = [...cancellingIds.value, booking.id]
    notices.clearSource('cancelled')

    try {
      await cancelBooking(booking.id)
      notices.push('success', 'cancelled', `Cancelled ${describeBooking(booking)}.`)
    } catch (reason) {
      notices.push('failure', 'cancelled', failureText(booking, reason))
    } finally {
      cancellingIds.value = cancellingIds.value.filter((id) => id !== booking.id)
      // Both outcomes re-read the day: a success released the slot, and a failure means the rows on screen
      // were stale. `refresh` owns its own error state, so this never rejects.
      await refresh()
    }
  }

  return { cancellingIds, cancel }
}
