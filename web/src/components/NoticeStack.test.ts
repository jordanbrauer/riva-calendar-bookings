import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import type { Notice } from '../useNotices'
import NoticeStack from './NoticeStack.vue'

const notices: Notice[] = [
  {
    id: 1,
    tone: 'success',
    source: 'created',
    text: 'Created the 10:00–11:00 UTC Room A booking for Ada Lovelace.',
  },
  {
    id: 2,
    tone: 'failure',
    source: 'cancelled',
    text: 'Could not cancel the 13:00–14:00 UTC Room B booking for Grace Hopper. It has been refreshed.',
  },
]

describe('NoticeStack', () => {
  it('announces each message with the live-region role of its tone', () => {
    const wrapper = mount(NoticeStack, { props: { notices } })

    const success = wrapper.get('[data-testid="created-success"]')
    const failure = wrapper.get('[data-testid="cancel-failure"]')

    expect(success.attributes('role')).toBe('status')
    expect(success.text()).toContain('Created the 10:00–11:00 UTC Room A booking for Ada Lovelace.')
    expect(failure.attributes('role')).toBe('alert')
    expect(failure.text()).toContain('Could not cancel the 13:00–14:00 UTC Room B booking')
  })

  it('keeps both messages when two outcomes overlap', () => {
    const overlapping: Notice[] = [
      { id: 3, tone: 'success', source: 'cancelled', text: 'Cancelled the first booking.' },
      { id: 4, tone: 'success', source: 'cancelled', text: 'Cancelled the second booking.' },
    ]

    const wrapper = mount(NoticeStack, { props: { notices: overlapping } })

    expect(wrapper.findAll('[data-testid="cancel-success"]')).toHaveLength(2)
    expect(wrapper.text()).toContain('Cancelled the first booking.')
    expect(wrapper.text()).toContain('Cancelled the second booking.')
  })

  it('describes each dismiss control with the message it clears and emits that message identity', async () => {
    const wrapper = mount(NoticeStack, { props: { notices } })
    const controls = wrapper.findAll('[data-testid="dismiss-notice"]')

    expect(controls).toHaveLength(2)
    expect(controls[0]?.attributes('aria-describedby')).toBe('notice-1-text')
    expect(controls[1]?.attributes('aria-describedby')).toBe('notice-2-text')
    expect(wrapper.get('#notice-2-text').text()).toContain('Could not cancel')

    // Named by the kind of message they clear, so a booking message and a cancellation message never read
    // as the same control.
    expect(controls[0]?.text()).toBe('Dismiss booking message')
    expect(controls[1]?.text()).toBe('Dismiss cancellation message')

    await controls[1]?.trigger('click')

    expect(wrapper.emitted('dismiss')).toEqual([[2]])
  })
})
