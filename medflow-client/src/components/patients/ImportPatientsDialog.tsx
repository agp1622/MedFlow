import { useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import type { ParseKeys } from 'i18next'
import { useQueryClient } from '@tanstack/react-query'
import toast from 'react-hot-toast'
import { patientImportApi } from '@/api/services'
import { Spinner } from '@/components/ui'
import { guessMapping, IMPORT_FIELDS, parseCsv, REQUIRED_IMPORT_FIELDS, TEMPLATE_CSV, type ImportField } from '@/utils/csv'
import type { ImportPatientRow, ImportPreviewDto, ImportResultDto } from '@/types'

const MAX_ROWS = 1000
const MAX_FILE = 2 * 1024 * 1024

type Step = 'file' | 'map' | 'preview' | 'done'

/** Upload a CSV, map its columns, check it, then import. Nothing is saved before the final confirmation. */
export function ImportPatientsDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation()
  const qc = useQueryClient()
  const [step, setStep] = useState<Step>('file')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [headers, setHeaders] = useState<string[]>([])
  const [data, setData] = useState<string[][]>([])
  const [mapping, setMapping] = useState<Partial<Record<ImportField, number>>>({})
  const [preview, setPreview] = useState<ImportPreviewDto | null>(null)
  const [approved, setApproved] = useState<Set<number>>(new Set())
  const [result, setResult] = useState<ImportResultDto | null>(null)

  const rows: ImportPatientRow[] = useMemo(() => data.map(r => {
    const row: ImportPatientRow = {}
    for (const f of IMPORT_FIELDS) { const i = mapping[f]; if (i != null) row[f] = r[i] ?? '' }
    return row
  }), [data, mapping])

  const missingRequired = REQUIRED_IMPORT_FIELDS.filter(f => mapping[f] == null)

  const downloadTemplate = () => {
    const url = URL.createObjectURL(new Blob([TEMPLATE_CSV], { type: 'text/csv;charset=utf-8' }))
    const a = document.createElement('a')
    a.href = url; a.download = 'plantilla-pacientes.csv'
    document.body.appendChild(a); a.click(); a.remove(); URL.revokeObjectURL(url)
  }

  const onFile = async (file: File | undefined) => {
    setError(null)
    if (!file) return
    if (file.size > MAX_FILE) { setError(t('import.tooBig')); return }
    const parsed = parseCsv(await file.text())
    if (parsed.length < 2) { setError(t('import.empty')); return }
    if (parsed.length - 1 > MAX_ROWS) { setError(t('import.tooManyRows', { max: MAX_ROWS })); return }
    setHeaders(parsed[0].map(h => h.trim()))
    setData(parsed.slice(1))
    setMapping(guessMapping(parsed[0]))
    setStep('map')
  }

  const check = async () => {
    setBusy(true); setError(null)
    try {
      const p = await patientImportApi.preview(rows)
      setPreview(p); setApproved(new Set()); setStep('preview')
    } catch { setError(t('errors.generic')) } finally { setBusy(false) }
  }

  const run = async () => {
    setBusy(true); setError(null)
    try {
      const r = await patientImportApi.run(rows, [...approved])
      setResult(r); setStep('done')
      for (const k of ['patients', 'dashboard']) qc.invalidateQueries({ queryKey: [k] })
      toast.success(t('import.imported', { count: r.imported }))
    } catch { setError(t('errors.generic')) } finally { setBusy(false) }
  }

  const toggle = (row: number) => setApproved(prev => { const n = new Set(prev); if (n.has(row)) n.delete(row); else n.add(row); return n })

  const willImport = preview ? preview.ok + approved.size : 0
  const problems = preview?.rows.filter(r => r.status !== 'Ok') ?? []
  const errText = (code: string) => t(`import.errors.${code}` as ParseKeys, { defaultValue: code })

  return (
    <div className="fixed inset-0 z-50 bg-black/50 flex items-center justify-center p-4" role="dialog" aria-modal="true" aria-labelledby="imp-title">
      <div className="bg-surface rounded-2xl shadow-xl w-full max-w-3xl max-h-[90vh] overflow-y-auto p-6">
        <div className="flex items-start justify-between gap-3">
          <h2 id="imp-title" className="text-xl font-bold text-gray-900">{t('import.title')}</h2>
          <button type="button" className="btn-ghost p-1" aria-label={t('common.close')} onClick={onClose}>✕</button>
        </div>

        {error && <div role="alert" className="mt-3 rounded-lg bg-red-50 text-red-700 text-sm p-3">{error}</div>}

        {step === 'file' && (
          <div className="mt-4 space-y-4">
            <p className="text-sm text-gray-600">{t('import.intro', { max: MAX_ROWS })}</p>
            <button type="button" className="btn-secondary" onClick={downloadTemplate}>{t('import.template')}</button>
            <div>
              <label className="label" htmlFor="imp-file">{t('import.chooseFile')}</label>
              <input id="imp-file" type="file" accept=".csv,text/csv" className="input" onChange={e => void onFile(e.target.files?.[0])} />
            </div>
          </div>
        )}

        {step === 'map' && (
          <div className="mt-4 space-y-4">
            <p className="text-sm text-gray-600">{t('import.mapIntro', { count: data.length })}</p>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              {IMPORT_FIELDS.map(f => (
                <div key={f}>
                  <label className="label" htmlFor={`map-${f}`}>
                    {t(`import.fields.${f}` as ParseKeys)}{REQUIRED_IMPORT_FIELDS.includes(f) && ' *'}
                  </label>
                  <select id={`map-${f}`} className="input" value={mapping[f] ?? ''}
                    onChange={e => setMapping(m => ({ ...m, [f]: e.target.value === '' ? undefined : Number(e.target.value) }))}>
                    <option value="">{t('import.notInFile')}</option>
                    {headers.map((h, i) => <option key={i} value={i}>{h || `#${i + 1}`}</option>)}
                  </select>
                </div>
              ))}
            </div>
            {missingRequired.length > 0 && (
              <p className="text-sm text-amber-700">{t('import.missingRequired', { fields: missingRequired.map(f => t(`import.fields.${f}` as ParseKeys)).join(', ') })}</p>
            )}
            <div className="flex justify-between">
              <button type="button" className="btn-secondary" onClick={() => setStep('file')}>{t('onboarding.back')}</button>
              <button type="button" className="btn-primary" disabled={busy || missingRequired.length > 0} aria-busy={busy} onClick={() => void check()}>
                {busy ? <Spinner className="w-4 h-4" /> : t('import.check')}
              </button>
            </div>
          </div>
        )}

        {step === 'preview' && preview && (
          <div className="mt-4 space-y-4">
            <p className="text-sm text-gray-700">{t('import.summary', { ok: preview.ok, duplicates: preview.duplicates, errors: preview.errors })}</p>
            {problems.length > 0 && (
              <div className="card overflow-x-auto">
                <table className="w-full text-sm">
                  <thead><tr className="bg-gray-50 border-b border-border text-left text-xs text-gray-500">
                    <th className="px-3 py-2">{t('import.row')}</th><th className="px-3 py-2">{t('import.problem')}</th>
                  </tr></thead>
                  <tbody className="divide-y divide-border">
                    {problems.map(p => (
                      <tr key={p.row}>
                        <td className="px-3 py-2 align-top">{p.row + 1}</td>
                        <td className="px-3 py-2">
                          {p.status === 'Error'
                            ? <span className="text-red-600">{p.errors.map(errText).join(' · ')}</span>
                            : (
                              <div>
                                <p>{p.duplicateOf?.reason === 'file'
                                  ? t('import.dupInFile', { row: Number(p.duplicateOf.fullName.replace('#', '')) + 1 })
                                  : t('import.dupExisting', { name: p.duplicateOf?.fullName })}</p>
                                {p.duplicateOf?.reason !== 'file' ? (
                                  <label className="inline-flex items-center gap-2 text-xs text-gray-600 mt-1">
                                    <input type="checkbox" checked={approved.has(p.row)} onChange={() => toggle(p.row)} />
                                    {t('import.createAnyway')}
                                  </label>
                                ) : <span className="text-xs text-gray-500">{t('import.willSkip')}</span>}
                              </div>
                            )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
            <p className="text-xs text-gray-500">{t('import.noOverwrite')}</p>
            <div className="flex justify-between">
              <button type="button" className="btn-secondary" onClick={() => setStep('map')}>{t('onboarding.back')}</button>
              <button type="button" className="btn-primary" disabled={busy || willImport === 0} aria-busy={busy} onClick={() => void run()}>
                {busy ? <Spinner className="w-4 h-4" /> : t('import.run', { count: willImport })}
              </button>
            </div>
          </div>
        )}

        {step === 'done' && result && (
          <div className="mt-4 space-y-4">
            <p className="text-sm text-gray-700">{t('import.done', { imported: result.imported, duplicates: result.skippedDuplicates, errors: result.skippedErrors })}</p>
            <div className="flex justify-end"><button type="button" className="btn-primary" onClick={onClose}>{t('common.close')}</button></div>
          </div>
        )}
      </div>
    </div>
  )
}
