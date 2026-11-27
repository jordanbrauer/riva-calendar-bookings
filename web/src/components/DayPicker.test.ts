import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import DayPicker from './DayPicker.vue'

describe('DayPicker', () => {
  beforeEach(() => {
    // Only Date is faked, so the promise-based awaits in the tests still use real timers.
    vi.useFakeTimers({ toFake: ['Date'] })
    // 2026-03-03 in UTC, 2026-03-02 in a negative-offset zone: the control must offer the UTC day.
    vi.setSystemTime(new Date('2026-03-03T04:30:00Z'))
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  it('renders a native date input holding the selected UTC day', () => {
    const wrapper = mount(DayPicker, { props: { modelValue: '2026-03-02' } })
    const input = wrapper.get<HTMLInputElement>('input[type="date"]')

    expect(input.element.value).toBe('2026-03-02')
  })

  it('emits the day the user picked', async () => {
    const wrapper = mount(DayPicker, { props: { modelValue: '2026-03-02' } })

    await wrapper.get<HTMLInputElement>('input[type="date"]').setValue('2026-03-04')

    expect(wrapper.emitted('update:modelValue')).toEqual([['2026-03-04']])
  })

  it('returns the view to today in UTC through the today control', async () => {
    const wrapper = mount(DayPicker, { props: { modelValue: '2026-02-20' } })
    const button = wrapper.get('button')

    expect(button.text()).toContain('Today (UTC)')
    await button.trigger('click')

    expect(wrapper.emitted('update:modelValue')).toEqual([['2026-03-03']])
  })

  it('restores a cleared input to the day still on screen', async () => {
    const wrapper = mount(DayPicker, { props: { modelValue: '2026-03-02' } })
    const input = wrapper.get<HTMLInputElement>('input[type="date"]')

    await input.setValue('')

    expect(wrapper.emitted('update:modelValue')).toBeUndefined()
    expect(input.element.value).toBe('2026-03-02')
  })
})
