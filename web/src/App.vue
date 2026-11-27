<script setup lang="ts">
import { ArrowPathIcon, ExclamationTriangleIcon } from '@heroicons/vue/24/outline'
import { nextTick, ref } from 'vue'
import type { Booking } from './api'
import { describeBooking } from './bookingText'
import BookingForm from './components/BookingForm.vue'
import DayPicker from './components/DayPicker.vue'
import NoticeStack from './components/NoticeStack.vue'
import RoomCard from './components/RoomCard.vue'
import { useBookings } from './useBookings'
import { useCancellation } from './useCancellation'
import { useNotices } from './useNotices'

const { day, rooms, state, error, hasLoaded, bookingsOf, selectDay, refresh } = useBookings()
const notices = useNotices()
const { messages, dismiss, clear: clearNotices } = notices
const { cancellingIds, cancel } = useCancellation(refresh, notices)

/** Reports the booking the form just made on the screen's transient channel, then re-reads that day. */
function bookingCreated(booking: Booking): void {
  notices.push('success', 'created', `Created ${describeBooking(booking)}.`)
  void refresh()
}

/** Messages describe the day on screen, so only another day makes them stale. */
function changeDay(value: string): void {
  if (value !== day.value) {
    clearNotices()
  }

  void selectDay(value)
}

/** The screen the dismissed message described, and the focus target when the control that dismissed it goes. */
const main = ref<HTMLElement | null>(null)

/**
 * Clears one message. Dismissing removes the control that was clicked, which would otherwise drop focus into
 * the document body, so focus moves to the screen the message described instead of being lost.
 */
async function dismissNotice(id: number): Promise<void> {
  dismiss(id)
  await nextTick()

  if (document.activeElement === document.body) {
    main.value?.focus({ preventScroll: true })
  }
}
</script>

<template>
  <main
    ref="main"
    tabindex="-1"
    class="mx-auto flex min-h-screen w-full max-w-7xl flex-col gap-6 p-4 sm:p-6"
  >
    <header class="flex flex-col gap-4">
      <div class="flex flex-col gap-1">
        <h1
          class="text-2xl font-semibold tracking-tight text-slate-900 sm:text-3xl dark:text-slate-100"
        >
          Room schedule
        </h1>
        <p class="text-sm text-slate-600 dark:text-slate-400">Every time below is shown in UTC.</p>
      </div>
      <DayPicker :model-value="day" @update:model-value="changeDay" />
    </header>

    <BookingForm
      :day="day"
      :rooms="rooms"
      :loading="state === 'loading' && rooms.length === 0"
      @created="bookingCreated"
    />

    <NoticeStack v-if="messages.length > 0" :notices="messages" @dismiss="dismissNotice" />

    <!--
      A first load has nothing to show yet, so it gets a shape of its own: a skeleton that is neither the
      empty schedule (which is only true once the server has answered) nor the error alert.
    -->
    <div
      v-if="state === 'loading' && !hasLoaded"
      data-testid="schedule-loading"
      role="status"
      class="flex flex-col gap-3"
    >
      <p class="flex items-center gap-2 text-sm text-slate-600 dark:text-slate-400">
        <ArrowPathIcon
          class="size-5 motion-safe:animate-spin motion-reduce:animate-none"
          aria-hidden="true"
        />
        Loading the schedule…
      </p>
      <ul aria-hidden="true" class="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
        <li
          v-for="placeholder in 3"
          :key="placeholder"
          class="flex flex-col gap-3 rounded-lg border border-slate-200 bg-white p-4 shadow-sm motion-safe:animate-pulse motion-reduce:animate-none dark:border-slate-800 dark:bg-slate-900"
        >
          <span class="h-5 w-28 rounded bg-slate-200 dark:bg-slate-800"></span>
          <span class="h-4 w-full rounded bg-slate-100 dark:bg-slate-800"></span>
          <span class="h-4 w-2/3 rounded bg-slate-100 dark:bg-slate-800"></span>
        </li>
      </ul>
    </div>

    <div
      v-else-if="state === 'error'"
      role="alert"
      class="flex flex-col items-start gap-3 rounded-lg border border-amber-300 bg-amber-50 p-4 dark:border-amber-700 dark:bg-amber-950"
    >
      <p class="flex items-center gap-2 text-sm font-medium text-amber-900 dark:text-amber-200">
        <ExclamationTriangleIcon class="size-5" aria-hidden="true" />
        The schedule could not be loaded.
      </p>
      <p class="text-sm text-amber-800 dark:text-amber-300">{{ error?.message }}</p>
      <button
        type="button"
        class="rounded-md border border-amber-400 bg-white px-3 py-1.5 text-sm font-medium text-amber-900 transition-colors hover:bg-amber-100 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-amber-700 motion-reduce:transition-none dark:border-amber-600 dark:bg-amber-900 dark:text-amber-100 dark:hover:bg-amber-800"
        @click="refresh"
      >
        Try again
      </button>
    </div>

    <div v-else class="flex flex-col gap-4">
      <!-- A refresh keeps the day already on screen, marked busy, instead of flashing the skeleton. -->
      <p
        v-if="state === 'loading'"
        data-testid="schedule-refreshing"
        role="status"
        class="flex items-center gap-2 text-sm text-slate-600 dark:text-slate-400"
      >
        <ArrowPathIcon
          class="size-5 motion-safe:animate-spin motion-reduce:animate-none"
          aria-hidden="true"
        />
        Refreshing the schedule…
      </p>
      <p v-if="rooms.length === 0" class="text-sm text-slate-600 dark:text-slate-400">
        No rooms are available.
      </p>
      <div
        data-testid="room-grid"
        :aria-busy="state === 'loading'"
        class="grid grid-cols-1 items-start gap-4 md:grid-cols-2 xl:grid-cols-3"
      >
        <RoomCard
          v-for="room in rooms"
          :key="room.id"
          :room="room"
          :bookings="bookingsOf(room.id)"
          :cancelling-ids="cancellingIds"
          @cancel="cancel"
        />
      </div>
    </div>
  </main>
</template>
