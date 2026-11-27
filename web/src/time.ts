/**
 * The UTC calendar date of the given instant, as the `yyyy-MM-dd` wire format `GET /api/bookings?date=`
 * expects. It is derived from the instant's UTC date, so the day a user sees is never shifted by the
 * machine's local offset.
 */
export function todayUtc(now: Date = new Date()): string {
  return now.toISOString().slice(0, 10)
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
