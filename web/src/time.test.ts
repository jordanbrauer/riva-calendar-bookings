import { afterEach, describe, expect, it, vi } from 'vitest'
import { formatUtcTime, todayUtc } from './time'

/**
 * A `Date` whose local calendar and clock components disagree with its UTC instant. A helper that reads the
 * machine's local time renders 1999-12-31 21:30 instead of the expected UTC values, so these tests fail
 * wherever the suite runs rather than only in time zones that happen to differ from UTC.
 */
class LocalTrapDate extends Date {
  constructor(value: string | number | Date = '2026-03-03T02:30:00Z') {
    super(value)
  }

  override getFullYear(): number {
    return 1999
  }

  override getMonth(): number {
    return 11
  }

  override getDate(): number {
    return 31
  }

  override getHours(): number {
    return 21
  }

  override getMinutes(): number {
    return 30
  }
}

describe('todayUtc', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('derives the calendar date from the UTC instant, not the local one', () => {
    vi.stubGlobal('Date', LocalTrapDate)

    expect(todayUtc()).toBe('2026-03-03')
  })

  it('zero-pads single-digit months and days', () => {
    expect(todayUtc(new Date('2026-01-05T12:00:00Z'))).toBe('2026-01-05')
  })

  it('keeps the instant on its own UTC day across midnight', () => {
    expect(todayUtc(new Date('2026-03-02T23:59:59Z'))).toBe('2026-03-02')
    expect(todayUtc(new Date('2026-03-03T00:00:00Z'))).toBe('2026-03-03')
  })
})

describe('formatUtcTime', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('renders a zero-padded 24-hour clock time', () => {
    expect(formatUtcTime('2026-03-02T09:05:00Z')).toBe('09:05')
    expect(formatUtcTime('2026-03-02T13:45:00Z')).toBe('13:45')
    expect(formatUtcTime('2026-03-02T00:00:00Z')).toBe('00:00')
  })

  it('reads the UTC time of the instant, not the machine local time', () => {
    vi.stubGlobal('Date', LocalTrapDate)

    expect(formatUtcTime('2026-03-03T02:30:00Z')).toBe('02:30')
  })

  it('normalises an offset to the matching UTC time', () => {
    expect(formatUtcTime('2026-03-02T10:00:00+02:00')).toBe('08:00')
  })

  it('keeps fractional seconds out of the rendered time', () => {
    expect(formatUtcTime('2026-03-02T10:00:00.1234567Z')).toBe('10:00')
  })

  it('returns an unparseable instant unchanged instead of throwing', () => {
    expect(formatUtcTime('not-an-instant')).toBe('not-an-instant')
  })
})
