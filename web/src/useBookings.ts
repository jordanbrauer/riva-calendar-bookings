import { computed, ref } from 'vue'
import { ApiError, type Booking, listBookings, listRooms, type Room } from './api'
import { todayUtc } from './time'

/** Where the schedule's data came from: still arriving, loaded, or the last load failed. */
export type ScheduleState = 'loading' | 'ready' | 'error'

/** Status recorded when `fetch` itself failed, so no HTTP response carried a status of its own. */
const NO_RESPONSE_STATUS = 0

const networkFailureMessage =
  'The schedule could not be loaded. Check that the application is running and try again.'

/**
 * Owns the schedule screen's data: the selected UTC day, the rooms, that day's active bookings and the state
 * of the request that produced them. The day control, the retry and the refresh that follows a cancellation
 * all go through the same loader, which replaces the bookings it holds instead of merging them, so the screen
 * can never mix two days.
 *
 * The first load starts with the composable; `refresh()` re-reads the current day on demand.
 */
export function useBookings() {
  const day = ref(todayUtc())
  const rooms = ref<Room[]>([])
  const bookings = ref<Booking[]>([])
  const state = ref<ScheduleState>('loading')
  const error = ref<ApiError | null>(null)
  /**
   * Whether the listing for the day now on screen has arrived. The screen uses it to tell a load that has
   * nothing to show yet — a first load, a retry after a failure, or a day change — from a refresh of the day
   * it already holds, which keeps that day on screen while it is re-read.
   */
  const hasLoaded = ref(false)

  /**
   * Counts loads so a response that arrives after the user already moved on is dropped instead of overwriting
   * the day on screen.
   */
  let latestLoad = 0

  const bookingsByRoom = computed(() => {
    const grouped = new Map<number, Booking[]>()

    for (const booking of bookings.value) {
      const roomBookings = grouped.get(booking.roomId)

      if (roomBookings) {
        roomBookings.push(booking)
      } else {
        grouped.set(booking.roomId, [booking])
      }
    }

    return grouped
  })

  /** The bookings the listing returned for one room, in the server's start-time order. Never merged. */
  function bookingsOf(roomId: number): Booking[] {
    return bookingsByRoom.value.get(roomId) ?? []
  }

  async function load(): Promise<void> {
    const load = ++latestLoad
    const requestedDay = day.value

    state.value = 'loading'
    error.value = null

    try {
      const [fetchedRooms, fetchedBookings] = await Promise.all([
        listRooms(),
        listBookings(requestedDay),
      ])

      if (load !== latestLoad) {
        return
      }

      rooms.value = fetchedRooms
      bookings.value = fetchedBookings
      hasLoaded.value = true
      state.value = 'ready'
    } catch (reason) {
      if (load !== latestLoad) {
        return
      }

      // A rejected fetch is a TypeError rather than an ApiError, so it is normalised here: callers only ever
      // have to render one error shape.
      error.value =
        reason instanceof ApiError
          ? reason
          : new ApiError({ status: NO_RESPONSE_STATUS, message: networkFailureMessage })
      bookings.value = []
      // Nothing arrived, so a retry starts from a skeleton rather than from an empty schedule it cannot
      // yet claim to be true.
      hasLoaded.value = false
      state.value = 'error'
    }
  }

  /** Switches the view to another UTC day and loads it, replacing the previous day's bookings. */
  async function selectDay(value: string): Promise<void> {
    if (value.length === 0) {
      // A cleared date input still holds a valid day until the user picks another one.
      return
    }

    if (value === day.value) {
      // The day picked is the day on screen, so there is nothing to replace and nothing to re-read: a control
      // that returns to the day already shown must not blank the schedule or flash the skeleton.
      return
    }

    day.value = value
    // The previous day's rows describe a schedule the user just left, so they are dropped instead of being
    // shown under the new day while its listing is in flight.
    bookings.value = []
    hasLoaded.value = false

    await load()
  }

  void load()

  return {
    day,
    rooms,
    bookings,
    state,
    error,
    hasLoaded,
    bookingsOf,
    selectDay,
    refresh: load,
  }
}
