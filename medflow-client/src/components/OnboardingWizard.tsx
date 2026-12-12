import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQueryClient } from '@tanstack/react-query'
import toast from 'react-hot-toast'
import { clinicApi } from '@/api/services'
import { setLanguage } from '@/i18n'
import { Spinner } from '@/components/ui'

const DAYS = [1, 2, 3, 4, 5, 6, 0] as const // Monday first
const STEPS = ['clinic', 'hours', 'logoStep', 'sample'] as const
const MAX_LOGO = 256 * 1024

/** Shown to a new clinic's Owner until they finish or skip it. Nothing is required: every step can be left empty. */
export function OnboardingWizard({ clinicName }: { clinicName: string }) {
  const { t, i18n } = useTranslation()
  const qc = useQueryClient()
  const [step, setStep] = useState(0)
  const [busy, setBusy] = useState(false)
  const [errors, setErrors] = useState<string[]>([])

  const [name, setName] = useState(clinicName)
  const [address, setAddress] = useState('')
  const [taxId, setTaxId] = useState('')
  const [specialty, setSpecialty] = useState('')
  const [opening, setOpening] = useState('09:00')
  const [closing, setClosing] = useState('17:00')
  const [days, setDays] = useState<number[]>([1, 2, 3, 4, 5])
  const [language, setLang] = useState<'es' | 'en'>(i18n.language?.startsWith('en') ? 'en' : 'es')
  const [logo, setLogo] = useState<File | null>(null)
  const [withSample, setWithSample] = useState(false)

  const last = step === STEPS.length - 1

  const finish = async (skip: boolean) => {
    setBusy(true); setErrors([])
    try {
      if (!skip) {
        try {
          await clinicApi.updateProfile({
            name: name.trim() || clinicName, address, taxId, specialty, language,
            openingTime: opening, closingTime: closing, workingDays: days,
          })
        } catch (err) {
          // eslint-disable-next-line @typescript-eslint/no-explicit-any -- axios error shape is untyped here
          setErrors((err as any)?.response?.data?.errors ?? [t('errors.generic')])
          setStep(0); return
        }
        if (logo) {
          try { await clinicApi.uploadLogo(logo) }
          // eslint-disable-next-line @typescript-eslint/no-explicit-any -- axios error shape is untyped here
          catch (err) { setErrors((err as any)?.response?.data?.errors ?? [t('onboarding.logoInvalid')]); setStep(2); return }
        }
        if (withSample) await clinicApi.addSampleData()
        void setLanguage(language)
      }
      await clinicApi.completeOnboarding()
      await qc.invalidateQueries()
      if (!skip) toast.success(t('onboarding.done'))
    } catch {
      toast.error(t('errors.generic'))
    } finally {
      setBusy(false)
    }
  }

  const pickLogo = (file: File | undefined) => {
    setErrors([])
    if (!file) { setLogo(null); return }
    if (!['image/png', 'image/jpeg', 'image/webp'].includes(file.type) || file.size > MAX_LOGO) {
      setErrors([t('onboarding.logoInvalid')]); setLogo(null); return
    }
    setLogo(file)
  }

  const toggleDay = (d: number) => setDays(prev => prev.includes(d) ? prev.filter(x => x !== d) : [...prev, d])

  return (
    <div className="fixed inset-0 z-50 bg-black/50 flex items-center justify-center p-4" role="dialog" aria-modal="true" aria-labelledby="onb-title">
      <div className="bg-surface rounded-2xl shadow-xl w-full max-w-lg max-h-[90vh] overflow-y-auto p-6">
        <p className="text-xs font-semibold text-primary-600 uppercase tracking-wide">
          {t('onboarding.step', { current: step + 1, total: STEPS.length })}
        </p>
        <h2 id="onb-title" className="text-xl font-bold text-gray-900 mt-1">{t(`onboarding.${STEPS[step]}.title`)}</h2>
        <p className="text-sm text-gray-500 mb-5">{t(`onboarding.${STEPS[step]}.hint`)}</p>

        {errors.length > 0 && (
          <div role="alert" className="mb-4 rounded-lg bg-red-50 text-red-700 text-sm p-3">{errors.map(e => <p key={e}>{e}</p>)}</div>
        )}

        {step === 0 && (
          <div className="space-y-4">
            <div><label className="label" htmlFor="onb-name">{t('clinic.nameLabel')}</label>
              <input id="onb-name" className="input" maxLength={200} value={name} onChange={e => setName(e.target.value)} /></div>
            <div><label className="label" htmlFor="onb-address">{t('onboarding.address')}</label>
              <input id="onb-address" className="input" maxLength={300} value={address} onChange={e => setAddress(e.target.value)} /></div>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div><label className="label" htmlFor="onb-tax">{t('onboarding.taxId')}</label>
                <input id="onb-tax" className="input" maxLength={30} value={taxId} onChange={e => setTaxId(e.target.value)} /></div>
              <div><label className="label" htmlFor="onb-spec">{t('onboarding.specialty')}</label>
                <input id="onb-spec" className="input" maxLength={100} value={specialty} onChange={e => setSpecialty(e.target.value)} /></div>
            </div>
          </div>
        )}

        {step === 1 && (
          <div className="space-y-4">
            <div className="grid grid-cols-2 gap-3">
              <div><label className="label" htmlFor="onb-open">{t('onboarding.opening')}</label>
                <input id="onb-open" type="time" className="input" value={opening} onChange={e => setOpening(e.target.value)} /></div>
              <div><label className="label" htmlFor="onb-close">{t('onboarding.closing')}</label>
                <input id="onb-close" type="time" className="input" value={closing} onChange={e => setClosing(e.target.value)} /></div>
            </div>
            <fieldset>
              <legend className="label">{t('onboarding.days')}</legend>
              <div className="flex flex-wrap gap-2">
                {DAYS.map(d => (
                  <button key={d} type="button" aria-pressed={days.includes(d)} onClick={() => toggleDay(d)}
                    className={`px-3 py-1.5 rounded-lg text-sm font-semibold border ${days.includes(d) ? 'bg-primary-600 text-white border-primary-600' : 'bg-white text-gray-600 border-border'}`}>
                    {t(`onboarding.day.d${d}` as 'onboarding.day.d0')}
                  </button>
                ))}
              </div>
            </fieldset>
            <div><label className="label" htmlFor="onb-lang">{t('onboarding.language')}</label>
              <select id="onb-lang" className="input" value={language} onChange={e => setLang(e.target.value as 'es' | 'en')}>
                <option value="es">Español</option><option value="en">English</option>
              </select></div>
          </div>
        )}

        {step === 2 && (
          <div className="space-y-3">
            <label className="label" htmlFor="onb-logo">{t('onboarding.logo')}</label>
            <input id="onb-logo" type="file" accept="image/png,image/jpeg,image/webp" className="input"
              onChange={e => pickLogo(e.target.files?.[0])} />
            {logo && <p className="text-xs text-gray-500">{logo.name}</p>}
          </div>
        )}

        {step === 3 && (
          <label className="flex items-start gap-3 text-sm text-gray-700">
            <input type="checkbox" className="mt-0.5" checked={withSample} onChange={e => setWithSample(e.target.checked)} />
            <span>
              <span className="font-medium text-gray-900">{t('onboarding.sample.label')}</span>
              <span className="block text-xs text-gray-500">{t('onboarding.sample.note')}</span>
            </span>
          </label>
        )}

        <div className="flex items-center justify-between mt-6">
          <button type="button" className="text-sm text-gray-500 hover:text-gray-700" disabled={busy} onClick={() => void finish(true)}>
            {t('onboarding.skip')}
          </button>
          <div className="flex gap-2">
            {step > 0 && <button type="button" className="btn-secondary" disabled={busy} onClick={() => setStep(step - 1)}>{t('onboarding.back')}</button>}
            {last
              ? <button type="button" className="btn-primary" disabled={busy} aria-busy={busy} onClick={() => void finish(false)}>
                  {busy ? <Spinner className="w-4 h-4" /> : t('onboarding.finish')}</button>
              : <button type="button" className="btn-primary" onClick={() => { setErrors([]); setStep(step + 1) }}>{t('onboarding.next')}</button>}
          </div>
        </div>
      </div>
    </div>
  )
}
