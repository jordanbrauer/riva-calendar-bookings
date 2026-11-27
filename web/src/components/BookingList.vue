<script setup lang="ts">
import { ClockIcon } from '@heroicons/vue/24/outline'
import type { Booking } from '../api'
import { formatUtcTime } from '../time'

/**
 * One row per booking, in the order the server returned them. Nothing here merges neighbouring intervals, so
 * two adjacent bookings stay two rows.
 */
defineProps<{ bookings: Booking[] }>()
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
      <span class="text-slate-600 dark:text-slate-400">{{ booking.bookerName }}</span>
    </li>
  </ul>
</template>
