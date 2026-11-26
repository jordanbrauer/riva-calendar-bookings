import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, describe, expect, it, vi } from 'vitest'
import App from './App.vue'

describe('App', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('renders the API status returned by /api/health', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue({
        ok: true,
        json: async () => ({ status: 'ok' }),
      }),
    )

    const wrapper = mount(App)
    await flushPromises()

    expect(wrapper.get('[data-testid="api-status"]').text()).toBe('ok')
  })

  it('renders an icon sized with Tailwind utilities', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue({
        ok: true,
        json: async () => ({ status: 'ok' }),
      }),
    )

    const wrapper = mount(App)
    await flushPromises()

    const icon = wrapper.get('svg')
    expect(icon.attributes('aria-hidden')).toBe('true')
    expect(icon.classes()).toContain('size-5')
  })
})
