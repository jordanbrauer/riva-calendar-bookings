import { getCurrentScope, onScopeDispose, type Ref, ref } from 'vue'

/** How a message reads to assistive technology: `failure` is announced at once, `success` politely. */
export type NoticeTone = 'success' | 'failure'

/** What produced a message, so one source can clear its own messages without silencing the other. */
export type NoticeSource = 'created' | 'cancelled'

/** One transient message on the schedule screen. */
export interface Notice {
  /** Stable identity, so a single message can be dismissed while the others stay. */
  id: number
  tone: NoticeTone
  source: NoticeSource
  text: string
}

/** How long a message stays on screen before it clears itself, in milliseconds. */
export const noticeLifetimeMs = 8000

/** The transient-message store the screen and the composables that report outcomes share. */
export interface NoticeStore {
  /** Every message currently on screen, oldest first. */
  messages: Ref<Notice[]>
  push: (tone: NoticeTone, source: NoticeSource, text: string) => void
  dismiss: (id: number) => void
  /** Clears the messages one source produced, keeping the others: a new attempt replaces its own outcome. */
  clearSource: (source: NoticeSource) => void
  /** Clears every message, for an action that makes all of them describe a state that no longer exists. */
  clear: () => void
}

/**
 * Owns the screen's transient messages: outcomes are pushed, announced by their own live region, and then
 * leave on their own after `lifetime` or immediately when dismissed. Because the messages are a list rather
 * than a single slot, two overlapping actions both get to say how they ended instead of one overwriting the
 * other. Every scheduled expiry is tracked, so dismissing a message cancels its timer and unmounting the
 * screen cancels them all.
 */
export function useNotices(lifetime: number = noticeLifetimeMs): NoticeStore {
  const messages = ref<Notice[]>([])
  const timers = new Map<number, ReturnType<typeof setTimeout>>()
  let nextId = 1

  function forget(id: number): void {
    const timer = timers.get(id)

    if (timer !== undefined) {
      clearTimeout(timer)
      timers.delete(id)
    }
  }

  function dismiss(id: number): void {
    forget(id)
    messages.value = messages.value.filter((notice) => notice.id !== id)
  }

  function dismissWhere(keep: (notice: Notice) => boolean): void {
    for (const notice of messages.value) {
      if (!keep(notice)) {
        forget(notice.id)
      }
    }

    messages.value = messages.value.filter(keep)
  }

  function clearSource(source: NoticeSource): void {
    dismissWhere((notice) => notice.source !== source)
  }

  function clear(): void {
    dismissWhere(() => false)
  }

  function push(tone: NoticeTone, source: NoticeSource, text: string): void {
    const notice: Notice = { id: nextId, tone, source, text }
    nextId += 1

    messages.value = [...messages.value, notice]
    timers.set(
      notice.id,
      setTimeout(() => dismiss(notice.id), lifetime),
    )
  }

  // A composable used outside a component (a unit test, a script) has no scope to clean up after.
  if (getCurrentScope() !== undefined) {
    onScopeDispose(() => {
      for (const timer of timers.values()) {
        clearTimeout(timer)
      }

      timers.clear()
    })
  }

  return { messages, push, dismiss, clearSource, clear }
}
