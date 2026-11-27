/**
 * The UTC calendar date of the given instant, as the `yyyy-MM-dd` wire format `GET /api/bookings?date=`
 * expects. It is derived from the instant's UTC date, so the day a user sees is never shifted by the
 * machine's local offset.
 */
export function todayUtc(now: Date = new Date()): string {
  return now.toISOString().slice(0, 10)
}

/** The `yyyy-MM-dd` shape the day control produces and the listing expects. */
const dayPattern = /^[0-9]{4}-[0-9]{2}-[0-9]{2}$/

/**
 * The zero-padded 24-hour `HH:mm` a time input produces, plus the `HH:mm:00` an input with a finer step may
 * report. Anything finer than a minute is refused rather than truncated, because a booking's granularity is
 * a minute and silently dropping seconds would move the instant the user asked for.
 */
const clockTimePattern = /^([01][0-9]|2[0-3]):([0-5][0-9])(?::00)?$/

/**
 * Composes the UTC instant a booking's start or end denotes from the selected calendar day and the clock time
 * the user entered: `2026-03-03` and `09:05` become `2026-03-03T09:05:00Z`. Both parts are taken as given, so
 * nothing is read under the machine's local offset. A part that is not a `yyyy-MM-dd` day or an `HH:mm` clock
 * time yields null, which lets the caller report the field instead of sending an instant the API would reject.
 */
export function composeUtcInstant(day: string, time: string): string | null {
  if (!dayPattern.test(day) || !clockTimePattern.test(time)) {
    return null
  }

  return `${day}T${time.slice(0, 5)}:00Z`
}

/**
 * Renders the UTC clock time of an ISO-8601 instant as a zero-padded 24-hour `HH:mm`. The value is read from
 * the instant's UTC time, so an offset the server might send is normalised rather than rendered as written.
 * A value that is not a parseable instant is returned unchanged instead of throwing mid-render.
 */
export function formatUtcTime(instant: string): string {
  const at = new Date(instant)

  if (Number.isNaN(at.getTime())) {
    return instant
  }

  return at.toISOString().slice(11, 16)
}
