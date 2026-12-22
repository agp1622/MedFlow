import { useEffect } from 'react'
import { Link } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import type { ParseKeys } from 'i18next'
import { CalendarDays, CreditCard, MessageSquare, Pill, ShieldCheck, Users } from 'lucide-react'
import { LanguageSwitcher } from '@/components/ui/LanguageSwitcher'
import { PLANS } from '@/config/plans'

const FEATURES = [
  { key: 'patients', icon: Users },
  { key: 'appointments', icon: CalendarDays },
  { key: 'prescriptions', icon: Pill },
  { key: 'billing', icon: CreditCard },
  { key: 'messaging', icon: MessageSquare },
  { key: 'security', icon: ShieldCheck },
] as const

/** Public home page for visitors who are not signed in: what MedFlow does, pricing, and the way to sign up. */
export function LandingPage() {
  const { t } = useTranslation()

  useEffect(() => { document.title = t('landing.documentTitle') }, [t])

  return (
    <div className="min-h-screen bg-surface text-gray-900">
      <header className="max-w-6xl mx-auto px-4 sm:px-6 h-16 flex items-center justify-between gap-3">
        <Link to="/welcome" className="inline-flex items-center gap-2" aria-label="MedFlow">
          <span className="w-9 h-9 rounded-xl bg-gradient-to-br from-primary-400 to-primary-600 flex items-center justify-center text-white font-bold">✚</span>
          <span className="text-xl font-bold">MedFlow</span>
        </Link>
        <nav aria-label={t('landing.nav.label')} className="flex items-center gap-2 sm:gap-4 text-sm font-semibold">
          <a href="#features" className="hidden sm:inline text-gray-600 hover:text-gray-900">{t('landing.nav.features')}</a>
          <a href="#pricing" className="hidden sm:inline text-gray-600 hover:text-gray-900">{t('landing.nav.pricing')}</a>
          <LanguageSwitcher />
          <Link to="/login" className="text-primary-600 hover:underline">{t('landing.nav.signIn')}</Link>
        </nav>
      </header>

      <main>
        <section className="max-w-4xl mx-auto px-4 sm:px-6 pt-12 pb-16 sm:pt-20 text-center">
          <h1 className="text-3xl sm:text-5xl font-bold tracking-tight">{t('landing.hero.title')}</h1>
          <p className="mt-5 text-base sm:text-lg text-gray-600 max-w-2xl mx-auto">{t('landing.hero.subtitle')}</p>
          <div className="mt-8 flex flex-wrap items-center justify-center gap-3">
            <Link to="/register" className="btn-primary h-11 px-6 inline-flex items-center">{t('landing.hero.cta')}</Link>
            <Link to="/login" className="btn-secondary h-11 px-6 inline-flex items-center">{t('landing.hero.signIn')}</Link>
          </div>
          <p className="mt-3 text-xs text-gray-500">{t('landing.hero.note')}</p>
        </section>

        <section id="features" aria-labelledby="features-title" className="max-w-6xl mx-auto px-4 sm:px-6 py-12">
          <h2 id="features-title" className="text-2xl font-bold text-center">{t('landing.features.title')}</h2>
          <div className="mt-8 grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-4">
            {FEATURES.map(({ key, icon: Icon }) => (
              <div key={key} className="card p-5">
                <Icon size={22} className="text-primary-600" aria-hidden="true" />
                <h3 className="mt-3 font-semibold">{t(`landing.features.${key}.title` as ParseKeys)}</h3>
                <p className="mt-1 text-sm text-gray-600">{t(`landing.features.${key}.text` as ParseKeys)}</p>
              </div>
            ))}
          </div>
        </section>

        <section id="pricing" aria-labelledby="pricing-title" className="max-w-6xl mx-auto px-4 sm:px-6 py-12">
          <h2 id="pricing-title" className="text-2xl font-bold text-center">{t('landing.pricing.title')}</h2>
          {PLANS.length === 0 ? (
            <div className="card p-6 sm:p-8 mt-8 max-w-2xl mx-auto text-center">
              <p className="text-gray-700">{t('landing.pricing.placeholder')}</p>
              <Link to="/register" className="btn-primary h-10 px-5 mt-5 inline-flex items-center">{t('landing.hero.cta')}</Link>
            </div>
          ) : (
            <div className="mt-8 grid grid-cols-1 md:grid-cols-3 gap-4">
              {PLANS.map(plan => (
                <div key={plan.id} className={`card p-6 ${plan.highlighted ? 'ring-2 ring-primary-500' : ''}`}>
                  <h3 className="font-semibold">{t(`landing.pricing.plans.${plan.id}.name` as ParseKeys)}</h3>
                  <p className="mt-2 text-3xl font-bold">{plan.price}</p>
                  <p className="mt-1 text-sm text-gray-600">{t(`landing.pricing.plans.${plan.id}.description` as ParseKeys)}</p>
                  <ul className="mt-4 space-y-1.5 text-sm text-gray-700">
                    {plan.features.map(f => <li key={f}>✓ {f}</li>)}
                  </ul>
                  <Link to="/register" className="btn-primary h-10 w-full mt-5 inline-flex items-center justify-center">{t('landing.hero.cta')}</Link>
                </div>
              ))}
            </div>
          )}
        </section>
      </main>

      <footer className="max-w-6xl mx-auto px-4 sm:px-6 py-8 text-center text-xs text-gray-500">
        © {new Date().getFullYear()} MedFlow
      </footer>
    </div>
  )
}
