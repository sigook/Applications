import { describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { mountAt } from '@/testing/mountWithPlugins'
import { useToast } from '@/composables/useToast'
import App from './App.vue'

describe('App', () => {
  it('renders the global toast message', async () => {
    useToast().showSuccess('Saved!')
    await mountAt(App, '/about/')
    await flushPromises()

    expect(document.body.textContent).toContain('Saved!')
    useToast().toastState.value.show = false
  })

  it('sets the canonical link without a trailing slash', async () => {
    await mountAt(App, '/about/')
    await flushPromises()

    await expect.poll(() => document.head.querySelector('link[rel="canonical"]')?.getAttribute('href'))
      .toBe('https://www.covenantgroupl.com/about')
  })

  it('keeps the root canonical as a slash', async () => {
    await mountAt(App, '/')
    await flushPromises()

    await expect.poll(() => document.head.querySelector('link[rel="canonical"]')?.getAttribute('href'))
      .toBe('https://www.covenantgroupl.com/')
  })

  it('hides the chat widget unless it is enabled', async () => {
    const { wrapper } = await mountAt(App, '/')

    expect(wrapper.find('.chat-widget').exists()).toBe(false)
  })

  it('shows the chat widget when it is enabled', async () => {
    vi.stubEnv('VITE_CHAT_ENABLED', 'true')
    const { wrapper } = await mountAt(App, '/')

    expect(wrapper.find('.chat-widget').exists()).toBe(true)
    vi.unstubAllEnvs()
  })
})
