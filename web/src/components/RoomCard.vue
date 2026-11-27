<script setup lang="ts">
import { CalendarDaysIcon } from '@heroicons/vue/24/outline'
import type { Booking, Room } from '../api'
import BookingList from './BookingList.vue'

/**
 * One room's section of the day: its bookings, or an empty state that cannot be mistaken for a failure.
 * The cancellation control and its in-flight state are the booking list's, so they are only forwarded.
 */
defineProps<{ room: Room; bookings: Booking[]; cancellingIds?: number[] }>()
const emit = defineEmits<{ cancel: [booking: Booking] }>()
</script>

<template>
  <section
    data-testid="room"
    class="flex flex-col gap-3 rounded-lg border border-slate-200 bg-white p-4 shadow-sm dark:border-slate-800 dark:bg-slate-900"
  >
    <h2 class="text-lg font-semibold text-slate-900 dark:text-slate-100">{{ room.name }}</h2>
    <BookingList
      v-if="bookings.length > 0"
      :bookings="bookings"
      :cancelling-ids="cancellingIds"
      @cancel="emit('cancel', $event)"
    />
    <p
      v-else
      data-testid="room-empty"
      class="flex items-center gap-2 text-sm text-slate-500 dark:text-slate-400"
    >
      <CalendarDaysIcon class="size-5" aria-hidden="true" />
      No bookings for this day.
    </p>
  </section>
</template>
