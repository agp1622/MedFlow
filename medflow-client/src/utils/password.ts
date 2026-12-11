import { z } from 'zod'

/** Mirrors the API's password rules (it is the source of truth and also rejects common, personal and breached passwords). */
export const PASSWORD_MIN_LENGTH = 10

export const strongPassword = z.string()
  .min(PASSWORD_MIN_LENGTH, 'validation.passwordMin')
  .regex(/[a-z]/, 'validation.passwordLower')
  .regex(/[A-Z]/, 'validation.passwordUpper')
  .regex(/[0-9]/, 'validation.passwordDigit')
