<script setup lang="ts">
import { ArrowPathIcon, ClockIcon, XMarkIcon } from '@heroicons/vue/24/outline'
import type { Booking } from '../api'
import { formatUtcTime } from '../time'

/**
 * One row per booking, in the order the server returned them. Nothing here merges neighbouring intervals, so
 * two adjacent bookings stay two rows. Each row carries the control that cancels only its own booking.
 */
const props = withDefaults(defineProps<{ bookings: Booking[]; cancellingIds?: number[] }>(), {
  cancellingIds: () => [],
})
const emit = defineEmits<{ cancel: [booking: Booking] }>()

/** Whether this row's cancellation is in flight, which disables its control for the duration. */
function isCancelling(id: number): boolean {
  return props.cancellingIds.includes(id)
}

/** The accessible name of the icon-only control: which booking, in which room, at which time. */
function cancelLabel(booking: Booking): string {
  const interval = `${formatUtcTime(booking.startAt)}–${formatUtcTime(booking.endAt)} UTC`

  return `Cancel the ${interval} booking for ${booking.bookerName} in ${booking.roomName}`
}
</script>

<template>
  <ul class="flex flex-col divide-y divide-slate-200 dark:divide-slate-800">
    <li
      v-for="booking in bookings"
      :key="booking.id"
      data-testid="booking"
      class="flex flex-wrap items-center gap-x-3 gap-y-1 py-2 text-sm"
    >
      <ClockIcon class="size-4 text-slate-400 dark:text-slate-500" aria-hidden="true" />
      <span class="font-mono font-medium text-slate-900 dark:text-slate-100">
        {{ formatUtcTime(booking.startAt) }}–{{ formatUtcTime(booking.endAt) }} UTC
      </span>
      <span class="min-w-0 break-words text-slate-600 dark:text-slate-400">
        {{ booking.bookerName }}
      </span>
      <button
        type="button"
        data-testid="cancel-booking"
        :disabled="isCancelling(booking.id)"
        :aria-busy="isCancelling(booking.id)"
        class="ml-auto inline-flex items-center rounded-md p-1 text-slate-500 hover:bg-slate-100 hover:text-red-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-sky-600 disabled:cursor-not-allowed disabled:text-slate-300 dark:text-slate-400 dark:hover:bg-slate-800 dark:hover:text-red-400 dark:disabled:text-slate-600"
        @click="emit('cancel', booking)"
      >
        <ArrowPathIcon
          v-if="isCancelling(booking.id)"
          class="size-5 motion-safe:animate-spin motion-reduce:animate-none"
          aria-hidden="true"
        />
        <XMarkIcon v-else class="size-5" aria-hidden="true" />
        <span class="sr-only">{{ cancelLabel(booking) }}</span>
      </button>
    </li>
  </ul>
</template>
