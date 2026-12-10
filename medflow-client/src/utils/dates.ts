/** Today as yyyy-mm-dd in the user's local time (what <input type="date"> uses). */
export const todayISO = () => {
  const d = new Date()
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`
}

export const MIN_BIRTH_DATE = '1900-01-01'

/** yyyy-mm-dd strings compare correctly as text. Empty is left to the "required" rule. */
export const isValidBirthDate = (v: string) => !v || (v >= MIN_BIRTH_DATE && v <= todayISO())

/** Now as yyyy-MM-ddTHH:mm in local time (what <input type="datetime-local"> uses), minus an optional grace in minutes. */
export const nowLocalDateTime = (graceMinutes = 0) => {
  const d = new Date(Date.now() - graceMinutes * 60_000)
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`
}

/** Appointment times are scheduled for now or later (10 minutes of grace for slow form entry). */
export const isNotInThePast = (v: string) => !v || v >= nowLocalDateTime(10)

/** yyyy-mm-dd plus n days, for tying one date input's limit to another's value. Empty in, empty out. */
export const addDaysISO = (iso: string, days: number) => {
  if (!iso) return ''
  const [y, m, d] = iso.split('-').map(Number)
  const dt = new Date(Date.UTC(y, m - 1, d + days))
  return dt.toISOString().slice(0, 10)
}
