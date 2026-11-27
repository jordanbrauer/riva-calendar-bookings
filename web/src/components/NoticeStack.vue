<script setup lang="ts">
import { CheckCircleIcon, ExclamationCircleIcon, XMarkIcon } from '@heroicons/vue/24/outline'
import type { Notice } from '../useNotices'

/**
 * The screen's transient messages. Each message is its own live region — `status` for a success, `alert` for
 * a failure — so it is announced when it appears without the whole stack being re-announced by later
 * messages, and each one carries the control that clears it early.
 */
defineProps<{ notices: Notice[] }>()
const emit = defineEmits<{ dismiss: [id: number] }>()

/** Names what a message is about in the test identifier, without pairing the two as class names. */
function testIdOf(notice: Notice): string {
  return `${notice.source === 'created' ? 'created' : 'cancel'}-${notice.tone}`
}

/**
 * The id of one message's text, which its dismiss control points at. Two cancellation messages can share a
 * name, so the description is what tells those two controls apart.
 */
function textIdOf(notice: Notice): string {
  return `notice-${notice.id}-text`
}

/**
 * What a dismiss control is named: its own kind of message, so two of them are told apart by name alone and
 * not only by the description they point at.
 */
function dismissLabelOf(notice: Notice): string {
  return notice.source === 'created' ? 'Dismiss booking message' : 'Dismiss cancellation message'
}
</script>

<template>
  <div data-testid="notices" class="flex flex-col gap-2">
    <div
      v-for="notice in notices"
      :key="notice.id"
      :data-testid="testIdOf(notice)"
      :role="notice.tone === 'failure' ? 'alert' : 'status'"
      class="flex items-start gap-2 rounded-md border p-3 text-sm"
      :class="
        notice.tone === 'failure'
          ? 'border-red-300 bg-red-50 text-red-900 dark:border-red-700 dark:bg-red-950 dark:text-red-200'
          : 'border-emerald-300 bg-emerald-50 text-emerald-900 dark:border-emerald-700 dark:bg-emerald-950 dark:text-emerald-200'
      "
    >
      <ExclamationCircleIcon
        v-if="notice.tone === 'failure'"
        class="size-5 shrink-0"
        aria-hidden="true"
      />
      <CheckCircleIcon v-else class="size-5 shrink-0" aria-hidden="true" />
      <p :id="textIdOf(notice)" class="min-w-0 break-words">{{ notice.text }}</p>
      <button
        type="button"
        data-testid="dismiss-notice"
        :aria-describedby="textIdOf(notice)"
        class="ml-auto shrink-0 rounded-md p-1 text-current transition-colors hover:bg-black/5 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-current motion-reduce:transition-none dark:hover:bg-white/10"
        @click="emit('dismiss', notice.id)"
      >
        <XMarkIcon class="size-4" aria-hidden="true" />
        <span class="sr-only">{{ dismissLabelOf(notice) }}</span>
      </button>
    </div>
  </div>
</template>
