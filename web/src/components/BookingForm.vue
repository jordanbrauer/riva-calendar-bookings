<script setup lang="ts">
import {
  ArrowPathIcon,
  CheckCircleIcon,
  ExclamationCircleIcon,
  ExclamationTriangleIcon,
  PlusIcon,
} from '@heroicons/vue/24/outline'
import { computed, ref, watch } from 'vue'
import {
  ApiError,
  type Booking,
  type BookingConflict,
  createBooking,
  type FieldErrors,
  type Room,
} from '../api'
import { composeUtcInstant, formatUtcTime } from '../time'

const props = withDefaults(defineProps<{ day: string; rooms: Room[]; loading?: boolean }>(), {
  loading: false,
})
const emit = defineEmits<{ created: [booking: Booking] }>()

/** The longest booker name the API accepts, so a name it would reject never becomes a request. */
const bookerNameLimit = 140

/** The fields a validation problem can name, in the order the form renders them. */
const fieldOrder = ['bookerName', 'roomId', 'startAt', 'endAt'] as const

type FieldName = (typeof fieldOrder)[number]

const fieldLabels: Record<FieldName, string> = {
  bookerName: 'Booker name',
  roomId: 'Room',
  startAt: 'Start time',
  endAt: 'End time',
}

const networkFailureMessage =
  'The booking could not be created. Check that the application is running and try again.'

const bookerName = ref('')
const roomId = ref<number | null>(null)
const startTime = ref('')
const endTime = ref('')
const submitting = ref(false)
const fieldErrors = ref<FieldErrors>({})
const conflict = ref<BookingConflict | null>(null)
const failure = ref<string | null>(null)
const success = ref('')

/**
 * Keeps the select pointing at a room that exists. A reload replaces the room array, and the first render has
 * no selection at all, so both cases fall back to the first room rather than to a select with nothing chosen.
 */
watch(
  () => props.rooms,
  (rooms) => {
    if (!rooms.some((room) => room.id === roomId.value)) {
      roomId.value = rooms[0]?.id ?? null
    }
  },
  { immediate: true },
)

function isFieldName(field: string): field is FieldName {
  return (fieldOrder as readonly string[]).includes(field)
}

/** The messages reported for one field, or an empty array when it is fine. */
function errorsFor(field: FieldName): string[] {
  return fieldErrors.value[field] ?? []
}

/** One sentence per violated field, for the live region the screen reader announces on a rejected submit. */
const announcedErrors = computed(() =>
  fieldOrder
    .filter((field) => errorsFor(field).length > 0)
    .map((field) => `${fieldLabels[field]}: ${errorsFor(field).join(' ')}`)
    .join(' '),
)

const conflictText = computed(() => {
  const blocking = conflict.value

  return blocking === null
    ? ''
    : `${blocking.roomName} is already booked from ${formatUtcTime(blocking.startAt)} to ${formatUtcTime(blocking.endAt)} UTC.`
})

/**
 * Checks what the form alone can know before anything leaves the page: the name the API would reject, a room
 * that was never chosen, and an end that is not after the start. The UTC day rule stays the server's, so a
 * booking that runs past midnight is answered with the server's own message instead of being re-derived here.
 */
function validate(): FieldErrors {
  const errors: FieldErrors = {}
  const name = bookerName.value.trim()

  if (name.length === 0) {
    errors.bookerName = ['The booker name is required and cannot be blank.']
  } else if (name.length > bookerNameLimit) {
    errors.bookerName = [`The booker name must be at most ${bookerNameLimit} characters long.`]
  }

  if (roomId.value === null) {
    errors.roomId = ['Choose a room to book.']
  }

  const startAt = composeUtcInstant(props.day, startTime.value)
  const endAt = composeUtcInstant(props.day, endTime.value)

  if (startAt === null) {
    errors.startAt = ['Enter a start time as HH:mm.']
  }

  if (endAt === null) {
    errors.endAt = ['Enter an end time as HH:mm.']
  }

  // Both instants carry the same day, so the composed strings order exactly like the clock times do.
  if (startAt !== null && endAt !== null && endAt <= startAt) {
    errors.endAt = ['The end time must be after the start time.']
  }

  return errors
}

/**
 * Splits a validation problem into the errors this form can render next to a field and the ones it cannot,
 * accepting both the wire name and the `$.field` JSON path a framework body may use. A 400 that names no
 * field the form renders still has to surface somewhere, so the remainder becomes a readable failure instead
 * of a submit that looks like it did nothing.
 */
function adoptFieldErrors(errors: FieldErrors, fallbackMessage: string): void {
  const known: FieldErrors = {}
  const unmatched: string[] = []

  for (const [reportedField, messages] of Object.entries(errors)) {
    const field = reportedField.startsWith('$.') ? reportedField.slice(2) : reportedField

    if (isFieldName(field)) {
      known[field] = [...(known[field] ?? []), ...messages]
    } else {
      unmatched.push(...messages)
    }
  }

  fieldErrors.value = known
  failure.value =
    Object.keys(known).length === 0 && unmatched.length === 0
      ? fallbackMessage
      : unmatched.length > 0
        ? unmatched.join(' ')
        : null
}

/**
 * Routes one rejected create to the block that can explain it: field-level violations stay next to their
 * field, a taken slot becomes the conflict message that names the blocking booking, and everything else —
 * an unknown room, a locked database, a request that never arrived — is a readable failure. Nothing is
 * cleared, so the user can correct what they typed instead of retyping it.
 */
function showFailure(reason: unknown): void {
  if (!(reason instanceof ApiError)) {
    failure.value = networkFailureMessage
    return
  }

  if (reason.status === 400) {
    adoptFieldErrors(reason.fieldErrors, reason.message)
    return
  }

  if (reason.status === 409 && reason.conflict !== undefined) {
    conflict.value = reason.conflict
    return
  }

  failure.value = reason.message
}

/** Returns the form to the state it started in: no name or times, and the first room selected. */
function clear(): void {
  bookerName.value = ''
  startTime.value = ''
  endTime.value = ''
  roomId.value = props.rooms[0]?.id ?? null
  fieldErrors.value = {}
}

/**
 * Drops the feedback of the previous attempt the moment the user edits the form. The messages describe the
 * values that produced them, so once a value changes they describe a request that is no longer on screen.
 * The screen's transient message about a created booking has a lifetime of its own and is left to it; this
 * form's inline copy goes with the edit, like every other message here.
 */
function dismissFeedback(): void {
  fieldErrors.value = {}
  conflict.value = null
  failure.value = null
  success.value = ''
}

/**
 * The placeholder of a select with no room chosen: the first load has not answered yet, or the server has no
 * rooms at all. They are different facts, so they are different sentences.
 */
const roomPlaceholder = computed(() => {
  if (props.loading) {
    return 'Loading rooms…'
  }

  return props.rooms.length === 0 ? 'No rooms available' : 'Choose a room'
})

/**
 * Validates, then creates one booking. `submitting` is set before the request starts and checked before
 * anything else, so a second click, a repeated Enter or a double dispatch in the same tick is a no-op rather
 * than a second booking attempt.
 */
async function submit(): Promise<void> {
  if (submitting.value) {
    return
  }

  success.value = ''
  conflict.value = null
  failure.value = null

  const errors = validate()
  fieldErrors.value = errors

  if (Object.keys(errors).length > 0) {
    return
  }

  const room = roomId.value
  const startAt = composeUtcInstant(props.day, startTime.value)
  const endAt = composeUtcInstant(props.day, endTime.value)

  // Validation above refuses every case that would make these null; this keeps the types honest without a cast.
  if (room === null || startAt === null || endAt === null) {
    return
  }

  submitting.value = true

  try {
    const created = await createBooking({
      bookerName: bookerName.value.trim(),
      roomId: room,
      startAt,
      endAt,
    })
    clear()
    success.value = 'Booking created.'
    emit('created', created)
  } catch (reason) {
    showFailure(reason)
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <form
    data-testid="booking-form"
    class="flex flex-col gap-4 rounded-lg border border-slate-200 bg-white p-4 shadow-sm dark:border-slate-800 dark:bg-slate-900"
    novalidate
    @submit.prevent="submit"
  >
    <div class="flex flex-col gap-1">
      <h2 class="text-lg font-semibold text-slate-900 dark:text-slate-100">Book a room</h2>
      <p class="text-sm text-slate-600 dark:text-slate-400">
        Times are HH:mm on {{ props.day }} (UTC).
      </p>
    </div>

    <!-- Mounted before the fields so a screen reader announces the errors of a rejected submit. -->
    <p data-testid="field-errors-announcement" aria-live="assertive" class="sr-only">
      {{ announcedErrors }}
    </p>

    <div data-testid="field-bookerName" class="flex flex-col gap-1">
      <label
        for="booking-booker-name"
        class="text-sm font-medium text-slate-700 dark:text-slate-300"
      >
        Booker name
      </label>
      <input
        id="booking-booker-name"
        v-model="bookerName"
        type="text"
        autocomplete="name"
        required
        class="rounded-md border bg-white px-3 py-2 text-base text-slate-900 shadow-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-sky-600 dark:bg-slate-900 dark:text-slate-100"
        :class="
          errorsFor('bookerName').length > 0
            ? 'border-red-400 dark:border-red-600'
            : 'border-slate-300 dark:border-slate-700'
        "
        :aria-invalid="errorsFor('bookerName').length > 0"
        :aria-describedby="
          errorsFor('bookerName').length > 0 ? 'booking-booker-name-error' : undefined
        "
        @input="dismissFeedback"
      >
      <p
        v-if="errorsFor('bookerName').length > 0"
        id="booking-booker-name-error"
        class="text-sm text-red-700 dark:text-red-400"
      >
        {{ errorsFor('bookerName').join(' ') }}
      </p>
    </div>

    <div data-testid="field-roomId" class="flex flex-col gap-1">
      <label for="booking-room" class="text-sm font-medium text-slate-700 dark:text-slate-300">
        Room
      </label>
      <select
        id="booking-room"
        v-model="roomId"
        required
        class="rounded-md border bg-white px-3 py-2 text-base text-slate-900 shadow-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-sky-600 dark:bg-slate-900 dark:text-slate-100"
        :class="
          errorsFor('roomId').length > 0
            ? 'border-red-400 dark:border-red-600'
            : 'border-slate-300 dark:border-slate-700'
        "
        :aria-invalid="errorsFor('roomId').length > 0"
        :aria-describedby="errorsFor('roomId').length > 0 ? 'booking-room-error' : undefined"
        @change="dismissFeedback"
      >
        <option v-if="roomId === null" :value="null" disabled>{{ roomPlaceholder }}</option>
        <option v-for="room in props.rooms" :key="room.id" :value="room.id">
          {{ room.name }}
        </option>
      </select>
      <p
        v-if="errorsFor('roomId').length > 0"
        id="booking-room-error"
        class="text-sm text-red-700 dark:text-red-400"
      >
        {{ errorsFor('roomId').join(' ') }}
      </p>
    </div>

    <div class="grid gap-3 sm:grid-cols-2">
      <div data-testid="field-startAt" class="flex flex-col gap-1">
        <label for="booking-start" class="text-sm font-medium text-slate-700 dark:text-slate-300">
          Start time (UTC)
        </label>
        <input
          id="booking-start"
          v-model="startTime"
          type="time"
          required
          class="rounded-md border bg-white px-3 py-2 text-base text-slate-900 shadow-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-sky-600 dark:bg-slate-900 dark:text-slate-100"
          :class="
            errorsFor('startAt').length > 0
              ? 'border-red-400 dark:border-red-600'
              : 'border-slate-300 dark:border-slate-700'
          "
          :aria-invalid="errorsFor('startAt').length > 0"
          :aria-describedby="errorsFor('startAt').length > 0 ? 'booking-start-error' : undefined"
          @input="dismissFeedback"
        >
        <p
          v-if="errorsFor('startAt').length > 0"
          id="booking-start-error"
          class="text-sm text-red-700 dark:text-red-400"
        >
          {{ errorsFor('startAt').join(' ') }}
        </p>
      </div>

      <div data-testid="field-endAt" class="flex flex-col gap-1">
        <label for="booking-end" class="text-sm font-medium text-slate-700 dark:text-slate-300">
          End time (UTC)
        </label>
        <input
          id="booking-end"
          v-model="endTime"
          type="time"
          required
          class="rounded-md border bg-white px-3 py-2 text-base text-slate-900 shadow-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-sky-600 dark:bg-slate-900 dark:text-slate-100"
          :class="
            errorsFor('endAt').length > 0
              ? 'border-red-400 dark:border-red-600'
              : 'border-slate-300 dark:border-slate-700'
          "
          :aria-invalid="errorsFor('endAt').length > 0"
          :aria-describedby="errorsFor('endAt').length > 0 ? 'booking-end-error' : undefined"
          @input="dismissFeedback"
        >
        <p
          v-if="errorsFor('endAt').length > 0"
          id="booking-end-error"
          class="text-sm text-red-700 dark:text-red-400"
        >
          {{ errorsFor('endAt').join(' ') }}
        </p>
      </div>
    </div>

    <div class="flex flex-wrap items-center gap-3">
      <button
        type="submit"
        data-testid="booking-submit"
        :disabled="submitting || roomId === null"
        class="inline-flex items-center gap-2 rounded-md bg-sky-600 px-3 py-2 text-sm font-semibold text-white shadow-sm hover:bg-sky-500 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-sky-600 disabled:cursor-not-allowed disabled:bg-slate-400 dark:disabled:bg-slate-600"
      >
        <PlusIcon v-if="!submitting" class="size-5" aria-hidden="true" />
        <ArrowPathIcon
          v-else
          class="size-5 motion-safe:animate-spin motion-reduce:animate-none"
          aria-hidden="true"
        />
        {{ submitting ? 'Booking…' : 'Book room' }}
      </button>
    </div>

    <!-- The screen's transient message announces the success; this is the inline text that stays readable. -->
    <p
      v-if="success !== ''"
      data-testid="form-success"
      class="flex items-center gap-2 rounded-md border border-emerald-300 bg-emerald-50 p-3 text-sm text-emerald-900 dark:border-emerald-700 dark:bg-emerald-950 dark:text-emerald-200"
    >
      <CheckCircleIcon class="size-5" aria-hidden="true" />
      {{ success }}
    </p>

    <div
      v-if="conflict !== null"
      data-testid="form-conflict"
      role="alert"
      class="flex flex-col gap-1 rounded-md border border-amber-300 bg-amber-50 p-3 dark:border-amber-700 dark:bg-amber-950"
    >
      <p class="flex items-center gap-2 text-sm font-medium text-amber-900 dark:text-amber-200">
        <ExclamationTriangleIcon class="size-5" aria-hidden="true" />
        That time is already taken.
      </p>
      <p class="text-sm text-amber-800 dark:text-amber-300">{{ conflictText }}</p>
      <p class="text-sm text-amber-800 dark:text-amber-300">
        Choose another time, or another room.
      </p>
    </div>

    <p
      v-if="failure !== null"
      data-testid="form-failure"
      role="alert"
      class="flex items-center gap-2 rounded-md border border-red-300 bg-red-50 p-3 text-sm text-red-900 dark:border-red-700 dark:bg-red-950 dark:text-red-200"
    >
      <ExclamationCircleIcon class="size-5" aria-hidden="true" />
      {{ failure }}
    </p>
  </form>
</template>
