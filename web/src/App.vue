<script setup lang="ts">
import { ExclamationTriangleIcon } from '@heroicons/vue/24/outline'
import BookingForm from './components/BookingForm.vue'
import DayPicker from './components/DayPicker.vue'
import RoomCard from './components/RoomCard.vue'
import { useBookings } from './useBookings'

const { day, rooms, state, error, bookingsOf, selectDay, refresh } = useBookings()
</script>

<template>
  <main class="mx-auto flex min-h-screen max-w-3xl flex-col gap-6 p-6">
    <header class="flex flex-col gap-4">
      <div class="flex flex-col gap-1">
        <h1 class="text-3xl font-semibold tracking-tight text-slate-900 dark:text-slate-100">
          Room schedule
        </h1>
        <p class="text-sm text-slate-600 dark:text-slate-400">Every time below is shown in UTC.</p>
      </div>
      <DayPicker :model-value="day" @update:model-value="selectDay" />
    </header>

    <BookingForm :day="day" :rooms="rooms" @created="refresh" />

    <p v-if="state === 'loading'" role="status" class="text-sm text-slate-600 dark:text-slate-400">
      Loading the schedule…
    </p>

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
        class="rounded-md border border-amber-400 bg-white px-3 py-1.5 text-sm font-medium text-amber-900 hover:bg-amber-100 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-amber-700 dark:border-amber-600 dark:bg-amber-900 dark:text-amber-100 dark:hover:bg-amber-800"
        @click="refresh"
      >
        Try again
      </button>
    </div>

    <div v-else class="flex flex-col gap-4">
      <p v-if="rooms.length === 0" class="text-sm text-slate-600 dark:text-slate-400">
        No rooms are available.
      </p>
      <RoomCard v-for="room in rooms" :key="room.id" :room="room" :bookings="bookingsOf(room.id)" />
    </div>
  </main>
</template>
