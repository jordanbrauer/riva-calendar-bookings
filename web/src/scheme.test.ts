import { describe, expect, it } from 'vitest'
import stylesheet from './style.css?inline'

/**
 * Pins the document-level colour scheme. The stylesheet is imported the way the app imports it, so the text
 * below is what Vite and the Tailwind plugin compile for `npm run build`: the scheme declaration and the page
 * background are proven to be emitted as real rules, not merely written down in a comment. jsdom evaluates no
 * media queries, so the browser's half of `light dark` — painting the native controls and following the
 * operating system preference — is platform behaviour this suite cannot execute.
 */
const css = stylesheet.replace(/\s+/g, ' ')

/**
 * The page chrome this stylesheet contributes: the base layer it writes, which Tailwind emits after the
 * layers it imports. Scoping the assertions to it keeps them from matching the utilities' own `dark:` rules.
 */
const page = css.slice(css.lastIndexOf('@layer base {'))

describe('colour scheme', () => {
  it('declares both schemes on the document root, outside any preference query', () => {
    const beforeTheDarkBlock = page.slice(0, page.indexOf('@media (prefers-color-scheme: dark)'))

    expect(beforeTheDarkBlock).toMatch(/:root \{[^}]*color-scheme: light dark/)
  })

  it('paints the page background for the light scheme', () => {
    expect(page).toMatch(/body \{[^}]*background-color: var\(--color-slate-50\)/)
  })

  it('paints the page background for the dark scheme', () => {
    const darkBlock = page.slice(page.indexOf('@media (prefers-color-scheme: dark)'))

    expect(darkBlock).toMatch(/body \{[^}]*background-color: var\(--color-slate-950\)/)
  })

  it('paints the page with palette colours the theme actually defines', () => {
    expect(css).toContain('--color-slate-50:')
    expect(css).toContain('--color-slate-950:')
  })
})
