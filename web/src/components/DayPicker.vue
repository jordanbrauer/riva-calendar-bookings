<script setup lang="ts">
import { CalendarDaysIcon } from '@heroicons/vue/24/outline'
import { todayUtc } from '../time'

const props = defineProps<{ modelValue: string }>()
const emit = defineEmits<{ 'update:modelValue': [day: string] }>()

/** Emits the picked day; a cleared native input is restored to the day on screen instead of going blank. */
function pick(event: Event): void {
  const input = event.target as HTMLInputElement

  if (input.value.length === 0) {
    input.value = props.modelValue
    return
  }

  emit('update:modelValue', input.value)
}

function backToToday(): void {
  emit('update:modelValue', todayUtc())
}
</script>

<template>
  <div class="flex flex-wrap items-end gap-3">
    <div class="flex flex-col gap-1">
      <label for="schedule-day" class="text-sm font-medium text-slate-700 dark:text-slate-300">
        Day (UTC)
      </label>
      <input
        id="schedule-day"
        type="date"
        class="rounded-md border border-slate-300 bg-white px-3 py-2 text-base text-slate-900 shadow-sm dark:border-slate-700 dark:bg-slate-900 dark:text-slate-100"
        :value="props.modelValue"
        @input="pick"
      >
    </div>
    <button
      type="button"
      class="inline-flex items-center gap-2 rounded-md border border-slate-300 bg-white px-3 py-2 text-sm font-medium text-slate-700 shadow-sm hover:bg-slate-100 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-sky-600 dark:border-slate-700 dark:bg-slate-900 dark:text-slate-200 dark:hover:bg-slate-800"
      @click="backToToday"
    >
      <CalendarDaysIcon class="size-5 text-slate-500 dark:text-slate-400" aria-hidden="true" />
      Today (UTC)
    </button>
  </div>
</template>
