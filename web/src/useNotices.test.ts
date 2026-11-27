import { afterEach, describe, expect, it, vi } from 'vitest'
import { noticeLifetimeMs, useNotices } from './useNotices'

describe('useNotices', () => {
  afterEach(() => {
    vi.useRealTimers()
  })

  it('keeps every message in order, each with its own identity', () => {
    const { messages, push } = useNotices()

    push('success', 'created', 'Created the first booking.')
    push('failure', 'cancelled', 'Could not cancel the second booking.')

    expect(messages.value.map((notice) => notice.text)).toEqual([
      'Created the first booking.',
      'Could not cancel the second booking.',
    ])
    expect(messages.value.map((notice) => notice.tone)).toEqual(['success', 'failure'])
    expect(messages.value.map((notice) => notice.source)).toEqual(['created', 'cancelled'])
    expect(new Set(messages.value.map((notice) => notice.id)).size).toBe(2)
  })

  it('clears a message once its lifetime has passed, and not before', () => {
    vi.useFakeTimers()
    const { messages, push } = useNotices(1000)

    push('success', 'created', 'Created the first booking.')

    vi.advanceTimersByTime(999)
    expect(messages.value).toHaveLength(1)

    vi.advanceTimersByTime(1)
    expect(messages.value).toEqual([])
  })

  it('uses the documented lifetime by default', () => {
    vi.useFakeTimers()

    // The lifetime is part of the contract: a message clears itself without the user doing anything, and it
    // stays long enough to be read.
    expect(noticeLifetimeMs).toBe(8000)

    const { messages, push } = useNotices()

    push('success', 'created', 'Created the first booking.')

    vi.advanceTimersByTime(noticeLifetimeMs - 1)
    expect(messages.value).toHaveLength(1)

    vi.advanceTimersByTime(1)
    expect(messages.value).toEqual([])
  })

  it('dismisses one message without touching the others and cancels its timer', () => {
    vi.useFakeTimers()
    const { messages, push, dismiss } = useNotices(1000)

    push('success', 'created', 'Created the first booking.')
    push('failure', 'cancelled', 'Could not cancel the second booking.')

    const first = messages.value[0]

    if (first === undefined) {
      throw new Error('no first message to dismiss')
    }

    dismiss(first.id)
    expect(messages.value.map((notice) => notice.text)).toEqual([
      'Could not cancel the second booking.',
    ])

    // The dismissed message's expiry is cleared with it, so the timer cannot fire on a message that is gone.
    vi.advanceTimersByTime(1000)
    expect(messages.value).toEqual([])
  })

  it('clears the messages of one source while keeping the other', () => {
    const { messages, push, clearSource } = useNotices()

    push('success', 'created', 'Created the first booking.')
    push('success', 'cancelled', 'Cancelled one booking.')
    push('failure', 'cancelled', 'Could not cancel another booking.')

    clearSource('cancelled')

    expect(messages.value.map((notice) => notice.text)).toEqual(['Created the first booking.'])
  })

  it('clears every message, and later pushes still arrive', () => {
    const { messages, push, clear } = useNotices()

    push('success', 'created', 'Created the first booking.')
    push('failure', 'cancelled', 'Could not cancel the second booking.')

    clear()
    expect(messages.value).toEqual([])

    push('success', 'created', 'Created another booking.')
    expect(messages.value.map((notice) => notice.text)).toEqual(['Created another booking.'])
  })
})
