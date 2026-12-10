/** Today as yyyy-mm-dd in the user's local time (what <input type="date"> uses). */
export const todayISO = () => {
  const d = new Date()
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`
}

export const MIN_BIRTH_DATE = '1900-01-01'

/** yyyy-mm-dd strings compare correctly as text. Empty is left to the "required" rule. */
export const isValidBirthDate = (v: string) => !v || (v >= MIN_BIRTH_DATE && v <= todayISO())
