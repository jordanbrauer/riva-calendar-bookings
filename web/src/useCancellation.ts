import { ref } from 'vue'
import { ApiError, type Booking, cancelBooking } from './api'
import { formatUtcTime } from './time'

/** What the schedule says about the last cancellation: the booking it released, or a failure to explain. */
export interface CancellationFeedback {
  tone: 'success' | 'failure'
  text: string
}

const networkFailureMessage = 'Check that the application is running and try again.'

/** Names the one booking a message is about, so no message ever reads as "something went wrong". */
function describe(booking: Booking): string {
  const interval = `${formatUtcTime(booking.startAt)}–${formatUtcTime(booking.endAt)} UTC`

  return `the ${interval} ${booking.roomName} booking for ${booking.bookerName}`
}

/**
 * Explains a rejected cancellation. A booking that was already cancelled, or that no longer exists, means
 * this screen was stale rather than that the request was wrong, so it says that instead of repeating the
 * server's sentence; every other failure is reported with the server's own readable message.
 */
function failureText(booking: Booking, reason: unknown): string {
  if (!(reason instanceof ApiError)) {
    return `Could not cancel ${describe(booking)}. ${networkFailureMessage}`
  }

  if (reason.code === 'already_cancelled') {
    return `The schedule was out of date: ${describe(booking)} was already cancelled. It has been refreshed.`
  }

  if (reason.code === 'booking_not_found') {
    return `The schedule was out of date: ${describe(booking)} no longer exists, so it could not be cancelled. It has been refreshed.`
  }

  return `Could not cancel ${describe(booking)}. ${reason.message}`
}

/**
 * Owns cancellation for the schedule screen: which rows have a request in flight and what the last attempt
 * has to say. Cancellation is sent the moment the control is clicked — nothing is confirmed first, because a
 * cancel only releases a slot and booking it again is the recovery — and the schedule is re-read afterwards
 * whether the request succeeded or failed: the server, not this client, decides which rows are still active.
 *
 * Requests are tracked per booking, so a second click on the same row is a no-op while its request is in
 * flight while another row stays usable.
 */
export function useCancellation(refresh: () => Promise<void>) {
  const cancellingIds = ref<number[]>([])
  const feedback = ref<CancellationFeedback | null>(null)

  async function cancel(booking: Booking): Promise<void> {
    if (cancellingIds.value.includes(booking.id)) {
      return
    }

    // The previous outcome belongs to a booking that is no longer the one being worked on.
    cancellingIds.value = [...cancellingIds.value, booking.id]
    feedback.value = null

    try {
      await cancelBooking(booking.id)
      feedback.value = { tone: 'success', text: `Cancelled ${describe(booking)}.` }
    } catch (reason) {
      feedback.value = { tone: 'failure', text: failureText(booking, reason) }
    } finally {
      cancellingIds.value = cancellingIds.value.filter((id) => id !== booking.id)
      // Both outcomes re-read the day: a success released the slot, and a failure means the rows on screen
      // were stale. `refresh` owns its own error state, so this never rejects.
      await refresh()
    }
  }

  return { cancellingIds, feedback, cancel }
}
