/**
 * Pricing plans shown on the public landing page.
 *
 * Plans and prices are not decided yet (issue #62), so the list is empty on purpose and the page shows a
 * "pricing is being finalised" note instead of invented numbers. Once billing is defined, add entries here:
 *   { id: 'starter', price: '€29', features: ['…'] }
 * Names and descriptions come from the i18n resources under `landing.pricing.plans.<id>`.
 */
export interface PlanTier {
  id: string
  /** Display price with currency and period, written by the business, e.g. "€29 / month". */
  price: string
  features: string[]
  highlighted?: boolean
}

export const PLANS: PlanTier[] = []
