import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { tError } from '@/i18n'
import { isValidBirthDate, MIN_BIRTH_DATE, todayISO } from '@/utils/dates'
import { useNavigate, useParams } from 'react-router-dom'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import {
  usePatients, usePatient, useCreatePatient, useUpdatePatient, useDeletePatient,
  usePatientAppointments, usePatientPrescriptions, usePatientInvoices,
  usePatientVitals, usePatientLabs, usePatientNotes, useCreateNote, useDeleteNote,
  useSetNoteSharing, useNoteTemplates, useCopyForward, useInvitePatient, useRevokePortalAccess, useSendIntakeLink,
  useClinicDoctors,
} from '@/hooks/queries'
import { useAuthStore } from '@/store/authStore'
import { can, type Permission } from '@/utils/permissions'
import { PageHeader } from '@/components/layout/AppLayout'
import { Avatar, Badge, SearchInput, PageSpinner, EmptyState, Pagination, Spinner } from '@/components/ui'
import { fmt, bloodTypeDisplay, displayEnum } from '@/utils/format'
import toast from 'react-hot-toast'
import { ArrowLeft, Trash2, Plus } from 'lucide-react'
import { ImportPatientsDialog } from '@/components/patients/ImportPatientsDialog'
import { ShareToggle } from '@/components/sharing/ShareToggle'
import { ClinicalPanel } from '@/components/clinical/ClinicalPanel'
import { LabsPanel } from '@/components/labs/LabsPanel'
import { AttachmentsTab } from '@/components/attachments/AttachmentsTab'
import { PrintPrescriptionButton } from '@/components/prescriptions/PrintPrescriptionButton'
import { AuditLogTab } from '@/components/audit/AuditLogTab'
import { VitalsTrends } from '@/components/vitals/VitalsTrends'
import type { CreatePatientRequest, UpdatePatientRequest, PatientDto, InsuranceRelationship } from '@/types'

// ── Patient List ──────────────────────────────────────────────────────────────
export function PatientsPage() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [showModal, setShowModal] = useState(false)
  const [showImport, setShowImport] = useState(false)
  const { data, isLoading } = usePatients({ page, pageSize: 20, search })
  const deletePatient = useDeletePatient()
  const role = useAuthStore(s => s.user?.role)
  const canWrite = can(role, 'PatientsWrite')
  const canDelete = can(role, 'PatientsDelete')
  const clinical = can(role, 'PatientClinicalFields')
  // Roles without clinical access never see the condition and blood group columns
  const cols = ['patient', 'age', ...(clinical ? ['condition', 'blood'] as const : []), 'lastVisit', 'nextAppt', 'status', ''] as const

  return (
    <div className="flex flex-col h-full overflow-hidden">
      <PageHeader title={t('patients.title')} subtitle={t('patients.total', { count: data?.totalCount ?? 0 })}
        action={canWrite ? { label: t('patients.new'), onClick: () => setShowModal(true) } : undefined}>
        <SearchInput value={search} onChange={v => { setSearch(v); setPage(1) }} placeholder={t('patients.search')} />
        {canWrite && <button type="button" className="btn-secondary" onClick={() => setShowImport(true)}>{t('import.button')}</button>}
      </PageHeader>
      {showImport && <ImportPatientsDialog onClose={() => setShowImport(false)} />}

      {isLoading ? <PageSpinner /> : (
        <div className="flex-1 overflow-auto px-4 sm:px-6 lg:px-8 py-4 sm:py-6">
          <div className="card overflow-x-auto">
            <table className="w-full min-w-[640px]">
              <thead>
                <tr className="bg-gray-50 border-b border-border">
                  {cols.map(h => (
                    <th key={h} className="px-4 py-3 text-left text-xs font-semibold text-gray-500 uppercase tracking-wide whitespace-nowrap">{h && t(`patients.cols.${h}`)}</th>
                  ))}
                </tr>
              </thead>
              <tbody className="divide-y divide-border">
                {data?.items.length === 0 && (
                  <tr><td colSpan={cols.length}><EmptyState title={t('patients.empty')} description={t('patients.emptyHint')} /></td></tr>
                )}
                {data?.items.map(p => (
                  <tr key={p.id} className="table-row-hover" onClick={() => navigate(`/patients/${p.id}`)}>
                    <td className="px-4 py-3">
                      <div className="flex items-center gap-3">
                        <Avatar name={p.fullName} />
                        <div>
                          <p className="font-semibold text-gray-900">{p.fullName}</p>
                          <p className="text-xs text-gray-400">{p.email}</p>
                        </div>
                      </div>
                    </td>
                    <td className="px-4 py-3 text-gray-700">{p.age}</td>
                    {clinical && <td className="px-4 py-3 text-gray-700">{p.primaryCondition ?? '—'}</td>}
                    {clinical && <td className="px-4 py-3">
                      <span className="font-bold text-primary-600 text-sm">{bloodTypeDisplay[p.bloodType] ?? p.bloodType}</span>
                    </td>}
                    <td className="px-4 py-3 text-gray-500 text-sm">{fmt.date(p.lastVisit)}</td>
                    <td className="px-4 py-3 text-gray-500 text-sm">{fmt.dateShort(p.nextAppointment)}</td>
                    <td className="px-4 py-3"><Badge status={p.status} /></td>
                    <td className="px-4 py-3" onClick={e => e.stopPropagation()}>
                      {canDelete && <button className="btn-danger p-1.5" onClick={() => {
                        if (confirm(t('patients.confirmRemove'))) deletePatient.mutate(p.id)
                      }}><Trash2 size={14} /></button>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            <Pagination page={page} totalPages={data?.totalPages ?? 1} onPage={setPage} />
          </div>
        </div>
      )}
      {showModal && <NewPatientModal onClose={() => setShowModal(false)} />}
    </div>
  )
}

// ── Patient Detail ────────────────────────────────────────────────────────────
const TABS = ['overview', 'appointments', 'prescriptions', 'invoices', 'notes', 'vitals', 'labs', 'attachments', 'audit'] as const
type Tab = typeof TABS[number]
// A tab is offered only to roles that may read what it shows (the API refuses the rest)
const TAB_PERMISSION: Record<Tab, Permission | null> = {
  overview: null, appointments: 'AppointmentsRead', prescriptions: 'PrescriptionsRead', invoices: 'InvoicesRead',
  notes: 'NotesRead', vitals: 'VitalsRead', labs: 'LabsRead', attachments: 'AttachmentsRead', audit: 'AuditLogRead',
}

export function PatientDetailPage() {
  const { t } = useTranslation()
  const { id } = useParams<{ id: string }>()
  const patientId = Number(id)
  const navigate = useNavigate()
  const [tab, setTab] = useState<Tab>('overview')
  const { data: patient, isLoading } = usePatient(patientId)
  const invite = useInvitePatient()
  const revoke = useRevokePortalAccess()
  const sendIntake = useSendIntakeLink()
  const role = useAuthStore(s => s.user?.role)
  const clinical = can(role, 'PatientClinicalFields')
  const tabs = TABS.filter(k => TAB_PERMISSION[k] === null || can(role, TAB_PERMISSION[k]!))
  // Shares the Labs tab's query, so the tab badge needs no extra request
  const abnormalLabs = usePatientLabs(patientId, can(role, 'LabsRead')).data?.abnormalCount ?? 0

  if (isLoading) return <PageSpinner />
  if (!patient) return <div className="p-8 text-gray-500">{t('patients.notFound')}</div>

  return (
    <div className="flex flex-col h-full overflow-hidden">
      <PageHeader title={patient.fullName}
        subtitle={clinical
          ? `${patient.primaryCondition ?? t('patients.noCondition')} · ${t('common.age', { count: patient.age })}`
          : t('common.age', { count: patient.age })}>
        <button className="btn-ghost gap-1" onClick={() => navigate('/patients')}>
          <ArrowLeft size={15} /> {t('common.back')}
        </button>
      </PageHeader>

      <div className="flex-1 overflow-auto px-4 sm:px-6 lg:px-8 py-4 sm:py-6 space-y-5">
        {/* Patient header card */}
        <div className="card p-4 sm:p-5 flex flex-col sm:flex-row gap-4 sm:gap-6">
          <Avatar name={patient.fullName} size="lg" />
          <div className="flex-1 min-w-0 grid grid-cols-2 md:grid-cols-4 gap-4 break-words">
            {([
              ['fullName', patient.fullName],
              ['dateOfBirth', fmt.date(patient.dateOfBirth)],
              ['gender', displayEnum(patient.gender)],
              ['bloodType', bloodTypeDisplay[patient.bloodType] ?? patient.bloodType],
              ['email', patient.email],
              ['phone', patient.phone],
              ['insurance', patient.insuranceProvider ?? '—'],
              ['allergies', patient.allergies ?? '—'],
            ] as const).filter(([k]) => clinical || (k !== 'bloodType' && k !== 'allergies')).map(([k, v]) => (
              <div key={k}>
                <p className="label">{t(`patients.fields.${k}`)}</p>
                <p className="text-sm font-medium text-gray-800">{v}</p>
              </div>
            ))}
          </div>
          <div className="flex flex-col sm:items-end gap-2">
            <Badge status={patient.status} />
            {can(role, 'IntakeLinkSend') && (
              <button className="btn-secondary text-xs" disabled={sendIntake.isPending || !patient.email?.trim()}
                title={patient.email?.trim() ? undefined : t('patients.emailRequired')}
                onClick={() => sendIntake.mutate(patientId)}>
                {sendIntake.isPending ? <Spinner className="w-3.5 h-3.5" /> : t('patients.sendIntake')}
              </button>
            )}
            {can(role, 'PortalInvite') && (
              <PortalAccess
                status={patient.portalStatus ?? 'NotInvited'}
                hasEmail={!!patient.email?.trim()}
                busy={invite.isPending || revoke.isPending}
                onInvite={() => invite.mutate(patientId)}
                onRevoke={() => { if (confirm(t('patients.confirmRevoke'))) revoke.mutate(patientId) }}
              />
            )}
          </div>
        </div>

        {/* Allergies, problems, medications: clinical roles only (read-only for those who cannot edit) */}
        {can(role, 'ClinicalListsRead') && (
          <ClinicalPanel patientId={patientId} legacyAllergies={patient.allergies} readOnly={!can(role, 'ClinicalListsWrite')} />
        )}

        {/* Tabs */}
        <div className="flex gap-1 bg-white border border-border rounded-xl p-1 w-fit max-w-full overflow-x-auto">
          {tabs.map(k => (
            <button key={k} onClick={() => setTab(k)}
              className={`px-4 py-2 rounded-lg text-sm font-medium transition-all whitespace-nowrap ${
                tab === k ? 'bg-primary-600 text-white shadow-sm' : 'text-gray-500 hover:text-gray-700 hover:bg-gray-50'
              }`}>
              {t(`patients.tabs.${k}`)}
              {k === 'labs' && abnormalLabs > 0 && (
                <span className="ml-1.5 badge bg-red-50 text-red-700" aria-label={t('labs.abnormal', { count: abnormalLabs })}>{abnormalLabs}</span>
              )}
            </button>
          ))}
        </div>

        {/* Tab content */}
        {tab === 'overview'      && <OverviewTab patient={patient} patientId={patientId} />}
        {tab === 'appointments'  && <ApptTab patientId={patientId} />}
        {tab === 'prescriptions' && <RxTab patientId={patientId} />}
        {tab === 'invoices'      && <InvTab patientId={patientId} />}
        {tab === 'notes'         && <NotesTab patientId={patientId} />}
        {tab === 'vitals'        && <VitalsTrends patientId={patientId} />}
        {tab === 'labs'          && <LabsPanel patientId={patientId} readOnly={!can(role, 'LabsWrite')} />}
        {tab === 'attachments'   && <AttachmentsTab patientId={patientId} readOnly={!can(role, 'AttachmentsWrite')} />}
        {tab === 'audit'         && <AuditLogTab patientId={patientId} />}
      </div>
    </div>
  )
}

function OverviewTab({ patient, patientId }: { patient: ReturnType<typeof usePatient>['data']; patientId: number }) {
  const { t } = useTranslation()
  const role = useAuthStore(s => s.user?.role)
  const { data: vitals } = usePatientVitals(patientId, can(role, 'VitalsRead'))
  const latest = vitals?.[0]
  return (
    <div className="grid grid-cols-1 lg:grid-cols-2 gap-5">
      {can(role, 'VitalsRead') && <div className="card p-5">
        <h3 className="font-bold text-gray-800 mb-4">{t('patients.vitals.title')}</h3>
        {!latest ? <p className="text-gray-400 text-sm">{t('patients.vitals.none')}</p> : (
          <div className="space-y-2">
            {[
              ['bloodPressure', latest.bloodPressure, 'text-amber-600'],
              ['heartRate', latest.heartRate ? `${fmt.number(latest.heartRate)} bpm` : null, 'text-emerald-600'],
              ['weight', latest.weight ? `${fmt.number(latest.weight)} kg` : null, 'text-gray-700'],
              ['bmi', latest.bmi != null ? fmt.number(latest.bmi) : null, 'text-gray-700'],
              ['temperature', latest.temperature ? `${fmt.number(latest.temperature)}°C` : null, 'text-gray-700'],
              ['oxygen', latest.oxygenSaturation ? `${fmt.number(latest.oxygenSaturation)}%` : null, 'text-blue-600'],
            ].filter(([, v]) => v).map(([k, v, c]) => (
              <div key={k as string} className="flex justify-between py-1.5 border-b border-border last:border-0">
                <span className="text-sm text-gray-500">{t(`patients.vitals.${k as 'bloodPressure'}`)}</span>
                <span className={`text-sm font-bold ${c as string}`}>{v as string}</span>
              </div>
            ))}
            <p className="text-xs text-gray-400 mt-2">{t('patients.vitals.recorded', { when: fmt.relative(latest.recordedAt) })}</p>
          </div>
        )}
      </div>}
      {can(role, 'PatientClinicalFields') && <div className="card p-5">
        <h3 className="font-bold text-gray-800 mb-4">{t('patients.medicalNotes')}</h3>
        <p className="text-sm text-gray-600 leading-relaxed">{patient?.notes ?? t('patients.noNotesOnFile')}</p>
      </div>}
      {patient && <InsuranceCard patient={patient} />}
    </div>
  )
}

// ── Insurance ─────────────────────────────────────────────────────────────────
function InsuranceCard({ patient }: { patient: PatientDto }) {
  const { t } = useTranslation()
  const [editing, setEditing] = useState(false)
  const canEdit = can(useAuthStore(s => s.user?.role), 'PatientsWrite')
  const rel = patient.insuranceSubscriberRelationship
  const rows: [string, string | undefined][] = [
    ['provider', patient.insuranceProvider],
    ['policyNumber', patient.insurancePolicyNumber],
    ['groupNumber', patient.insuranceGroupNumber],
    ['payerId', patient.insurancePayerId],
    ['subscriberName', patient.insuranceSubscriberName],
    ['subscriberDob', patient.insuranceSubscriberDateOfBirth ? fmt.date(patient.insuranceSubscriberDateOfBirth) : undefined],
    ['relationship', rel ? t(`patients.insurance.relationships.${rel}`) : undefined],
  ]
  const hasAny = rows.some(([, v]) => v)
  return (
    <div className="card p-5 lg:col-span-2">
      <div className="flex items-center justify-between mb-4">
        <h3 className="font-bold text-gray-800">{t('patients.insurance.title')}</h3>
        {canEdit && <button className="btn-secondary text-xs" onClick={() => setEditing(true)}>{t('patients.insurance.edit')}</button>}
      </div>
      {!hasAny ? <p className="text-gray-400 text-sm">{t('patients.insurance.none')}</p> : (
        <div className="grid grid-cols-2 md:grid-cols-4 gap-4 break-words">
          {rows.map(([k, v]) => (
            <div key={k}>
              <p className="label">{t(`patients.insurance.${k as 'provider'}`)}</p>
              <p className="text-sm font-medium text-gray-800">{v ?? '—'}</p>
            </div>
          ))}
        </div>
      )}
      {editing && <EditInsuranceModal patient={patient} onClose={() => setEditing(false)} />}
    </div>
  )
}

const RELATIONSHIPS: InsuranceRelationship[] = ['Self', 'Spouse', 'Child', 'Other']
const insMax = (max: number, field: string) =>
  z.string().max(max, `validation.maxLength?${JSON.stringify({ field: `patients.insurance.${field}`, max })}`).optional()
const insuranceSchema = z.object({
  insuranceProvider: insMax(200, 'provider'),
  insurancePolicyNumber: insMax(100, 'policyNumber'),
  insuranceGroupNumber: insMax(100, 'groupNumber'),
  insurancePayerId: insMax(50, 'payerId'),
  insuranceSubscriberName: insMax(200, 'subscriberName'),
  insuranceSubscriberDateOfBirth: z.string().optional()
    .refine(v => !v || new Date(v) <= new Date(), 'patients.insurance.futureDob'),
  insuranceSubscriberRelationship: z.union([z.enum(['Self', 'Spouse', 'Child', 'Other']), z.literal('')]).optional(),
})
type InsuranceForm = z.infer<typeof insuranceSchema>

function EditInsuranceModal({ patient, onClose }: { patient: PatientDto; onClose: () => void }) {
  const { t } = useTranslation()
  const update = useUpdatePatient(patient.id)
  const { register, handleSubmit, formState: { errors } } = useForm<InsuranceForm>({
    resolver: zodResolver(insuranceSchema),
    defaultValues: {
      insuranceProvider: patient.insuranceProvider ?? '', insurancePolicyNumber: patient.insurancePolicyNumber ?? '',
      insuranceGroupNumber: patient.insuranceGroupNumber ?? '', insurancePayerId: patient.insurancePayerId ?? '',
      insuranceSubscriberName: patient.insuranceSubscriberName ?? '',
      insuranceSubscriberDateOfBirth: patient.insuranceSubscriberDateOfBirth ?? '',
      insuranceSubscriberRelationship: patient.insuranceSubscriberRelationship ?? '',
    },
  })

  // The update endpoint replaces the whole record, so every other field is sent back unchanged
  const onSubmit = (v: InsuranceForm) => {
    const req: UpdatePatientRequest = {
      firstName: patient.firstName, lastName: patient.lastName, dateOfBirth: patient.dateOfBirth,
      gender: patient.gender as UpdatePatientRequest['gender'], bloodType: patient.bloodType as UpdatePatientRequest['bloodType'],
      status: patient.status, email: patient.email, phone: patient.phone,
      address: patient.address, city: patient.city, state: patient.state, zipCode: patient.zipCode,
      primaryCondition: patient.primaryCondition, allergies: patient.allergies, notes: patient.notes,
      insuranceProvider: v.insuranceProvider || undefined, insurancePolicyNumber: v.insurancePolicyNumber || undefined,
      insuranceGroupNumber: v.insuranceGroupNumber || undefined, insurancePayerId: v.insurancePayerId || undefined,
      insuranceSubscriberName: v.insuranceSubscriberName || undefined,
      insuranceSubscriberDateOfBirth: v.insuranceSubscriberDateOfBirth || undefined,
      insuranceSubscriberRelationship: v.insuranceSubscriberRelationship || undefined,
    }
    update.mutate(req, { onSuccess: onClose })
  }

  return (
    <Modal title={t('patients.insurance.edit')} onClose={onClose}>
      <form onSubmit={handleSubmit(onSubmit)} className="space-y-4">
        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <Field label={t('patients.insurance.provider')} error={errors.insuranceProvider?.message}><input className="input" {...register('insuranceProvider')} /></Field>
          <Field label={t('patients.insurance.policyNumber')} error={errors.insurancePolicyNumber?.message}><input className="input" {...register('insurancePolicyNumber')} /></Field>
          <Field label={t('patients.insurance.groupNumber')} error={errors.insuranceGroupNumber?.message}><input className="input" {...register('insuranceGroupNumber')} /></Field>
          <Field label={t('patients.insurance.payerId')} error={errors.insurancePayerId?.message}><input className="input" {...register('insurancePayerId')} /></Field>
          <Field label={t('patients.insurance.subscriberName')} error={errors.insuranceSubscriberName?.message}><input className="input" {...register('insuranceSubscriberName')} /></Field>
          <Field label={t('patients.insurance.subscriberDob')} error={errors.insuranceSubscriberDateOfBirth?.message}><input className="input" type="date" min={MIN_BIRTH_DATE} max={todayISO()} {...register('insuranceSubscriberDateOfBirth')} /></Field>
          <Field label={t('patients.insurance.relationship')} error={errors.insuranceSubscriberRelationship?.message}>
            <select className="input" {...register('insuranceSubscriberRelationship')}>
              <option value="">{t('common.select')}</option>
              {RELATIONSHIPS.map(r => <option key={r} value={r}>{t(`patients.insurance.relationships.${r}`)}</option>)}
            </select>
          </Field>
        </div>
        <div className="flex justify-end gap-3 pt-2">
          <button type="button" className="btn-ghost" onClick={onClose}>{t('common.cancel')}</button>
          <button type="submit" className="btn-primary" disabled={update.isPending} aria-busy={update.isPending}>
            {update.isPending ? <Spinner className="w-4 h-4" /> : t('patients.insurance.save')}
          </button>
        </div>
      </form>
    </Modal>
  )
}

function ApptTab({ patientId }: { patientId: number }) {
  const { t } = useTranslation()
  const { data, isLoading } = usePatientAppointments(patientId)
  if (isLoading) return <PageSpinner />
  return (
    <div className="card overflow-x-auto">
      <SimpleTable
        headers={[t('patients.appt.date'), t('patients.appt.time'), t('patients.appt.type'), t('patients.appt.duration'), t('patients.appt.status'), t('patients.appt.notes')]}
        empty={!data?.length}
        rows={data?.map(a => [
          fmt.date(a.scheduledAt), fmt.time(a.scheduledAt),
          displayEnum(a.type), t('common.minutes', { count: a.durationMinutes }),
          <Badge key="s" status={a.status} />,
          a.notes ?? '—'
        ]) ?? []}
      />
    </div>
  )
}

function RxTab({ patientId }: { patientId: number }) {
  const { t } = useTranslation()
  const { data, isLoading } = usePatientPrescriptions(patientId)
  if (isLoading) return <PageSpinner />
  return (
    <div className="card overflow-x-auto">
      <SimpleTable
        headers={[t('patients.rx.drug'), t('patients.rx.dosage'), t('patients.rx.frequency'), t('patients.rx.issued'), t('patients.rx.expires'), t('patients.rx.refills'), t('patients.rx.status'), '']}
        empty={!data?.length}
        rows={data?.map(rx => [
          <span key="d" className="font-semibold">{rx.drugName}</span>,
          rx.dosage, rx.frequency,
          fmt.date(rx.issuedDate), fmt.date(rx.expiryDate),
          rx.refillsRemaining,
          <Badge key="s" status={rx.status} />,
          <PrintPrescriptionButton key="p" id={rx.id} />
        ]) ?? []}
      />
    </div>
  )
}

function InvTab({ patientId }: { patientId: number }) {
  const { t } = useTranslation()
  const { data, isLoading } = usePatientInvoices(patientId)
  if (isLoading) return <PageSpinner />
  return (
    <div className="card overflow-x-auto">
      <SimpleTable
        headers={[t('patients.inv.number'), t('patients.inv.date'), t('patients.inv.service'), t('patients.inv.amount'), t('patients.inv.status')]}
        empty={!data?.length}
        rows={data?.map(inv => [
          <span key="n" className="font-semibold text-primary-600">{inv.invoiceNumber}</span>,
          fmt.date(inv.invoiceDate), inv.serviceDescription,
          <span key="a" className="font-bold">{fmt.currency(inv.amount)}</span>,
          <Badge key="s" status={inv.status} />
        ]) ?? []}
      />
    </div>
  )
}

function PortalAccess({ status, hasEmail, busy, onInvite, onRevoke }: {
  status: 'NotInvited' | 'Invited' | 'Active'; hasEmail: boolean; busy: boolean
  onInvite: () => void; onRevoke: () => void
}) {
  const { t } = useTranslation()
  const label = t(`patients.portal.${status}`)
  return (
    <div className="flex flex-col sm:items-end gap-1.5 sm:text-right">
      <span className={`text-xs font-medium ${status === 'Active' ? 'text-emerald-600' : 'text-gray-500'}`}>{label}</span>
      {status !== 'Active' && (
        <button className="btn-secondary text-xs" onClick={onInvite} disabled={busy || !hasEmail}
          title={hasEmail ? undefined : t('patients.portal.addEmailFirst')}>
          {busy ? <Spinner className="w-3.5 h-3.5" /> : status === 'Invited' ? t('patients.portal.resend') : t('patients.portal.invite')}
        </button>
      )}
      {status !== 'NotInvited' && (
        <button className="text-xs text-red-500 hover:underline disabled:opacity-50" onClick={onRevoke} disabled={busy}>
          {status === 'Active' ? t('patients.portal.revoke') : t('patients.portal.cancel')}
        </button>
      )}
      {!hasEmail && status === 'NotInvited' && <span className="text-[11px] text-gray-400">{t('patients.emailRequired')}</span>}
    </div>
  )
}

function NotesTab({ patientId }: { patientId: number }) {
  const { t } = useTranslation()
  const { data, isLoading } = usePatientNotes(patientId)
  const createNote = useCreateNote()
  const deleteNote = useDeleteNote()
  const setSharing = useSetNoteSharing()
  const [content, setContent] = useState('')
  const [visitType, setVisitType] = useState('')
  const { data: templates } = useNoteTemplates()
  const copyForward = useCopyForward()
  const canManage = can(useAuthStore(s => s.user?.role), 'NotesManage')

  // Never silently discard what the doctor has already typed.
  const applyText = (text: string) => {
    if (content.trim() && !window.confirm(t('patients.notes.confirmReplace'))) return
    setContent(text)
  }
  const handlePick = (id: string) => {
    const tpl = templates?.find(x => String(x.id) === id)
    if (tpl) applyText(tpl.body)
  }
  const handleCopyForward = () =>
    copyForward.mutate(patientId, {
      onSuccess: n => { applyText(n.content); if (n.visitType && !visitType) setVisitType(n.visitType) },
      onError: () => toast.error(t('patients.notes.noPrevious')),
    })

  const handleAdd = () => {
    if (!content.trim()) return
    createNote.mutate({ patientId, content, visitType: visitType || undefined },
      { onSuccess: () => { setContent(''); setVisitType('') } })
  }

  if (isLoading) return <PageSpinner />
  return (
    <div className="space-y-4">
      <div className="card p-4 space-y-3">
        <p className="font-semibold text-gray-800 text-sm">{t('patients.notes.add')}</p>
        <input className="input" placeholder={t('patients.notes.visitType')} value={visitType} onChange={e => setVisitType(e.target.value)} />
        <div className="flex flex-wrap gap-2">
          <select className="input w-auto" value="" aria-label={t('patients.notes.insertTemplate')} onChange={e => handlePick(e.target.value)}>
            <option value="">{t('patients.notes.useTemplate')}</option>
            {templates?.map(tpl => <option key={`${tpl.isBuiltIn}-${tpl.id}`} value={tpl.id}>{tpl.name}</option>)}
          </select>
          <button type="button" className="btn-ghost" onClick={handleCopyForward} disabled={copyForward.isPending} aria-busy={copyForward.isPending}>
            {t('patients.notes.copyForward')}
          </button>
        </div>
        <textarea className="input resize-none" rows={8} placeholder={t('patients.notes.placeholder')} value={content} onChange={e => setContent(e.target.value)} />
        <button className="btn-primary" onClick={handleAdd} disabled={createNote.isPending || !content.trim()}>
          {createNote.isPending ? <Spinner className="w-4 h-4" /> : <><Plus size={14} /> {t('patients.notes.save')}</>}
        </button>
      </div>
      {data?.length === 0 && <EmptyState title={t('patients.notes.empty')} />}
      <div className="space-y-3">
        {data?.map(note => (
          <div key={note.id} className="card p-4">
            <div className="flex items-start justify-between gap-4">
              <div>
                <p className="text-xs text-gray-400">{fmt.dateTime(note.noteDate)} · {note.visitType ?? t('patients.notes.general')}</p>
                <p className="text-sm text-gray-700 mt-1 leading-relaxed">{note.content}</p>
                {canManage && <div className="mt-2">
                  <ShareToggle shared={!!note.sharedWithPatient} disabled={setSharing.isPending} aria-busy={setSharing.isPending}
                    onChange={shared => setSharing.mutate({ id: note.id, patientId, shared })} />
                </div>}
              </div>
              {canManage && <button className="btn-ghost p-1.5 flex-shrink-0" onClick={() => deleteNote.mutate({ id: note.id, patientId })}>
                <Trash2 size={13} className="text-gray-400" />
              </button>}
            </div>
          </div>
        ))}
      </div>
    </div>
  )
}

// ── SimpleTable helper ────────────────────────────────────────────────────────
function SimpleTable({ headers, rows, empty }: { headers: string[]; rows: React.ReactNode[][]; empty: boolean }) {
  const { t } = useTranslation()
  return (
    <table className="w-full min-w-[640px]">
      <thead>
        <tr className="bg-gray-50 border-b border-border">
          {headers.map(h => <th key={h} className="px-4 py-3 text-left text-xs font-semibold text-gray-500 uppercase tracking-wide">{h}</th>)}
        </tr>
      </thead>
      <tbody className="divide-y divide-border">
        {empty ? (
          <tr><td colSpan={headers.length}><EmptyState title={t('common.nothingYet')} /></td></tr>
        ) : rows.map((row, i) => (
          <tr key={i}>
            {row.map((cell, j) => <td key={j} className="px-4 py-3 text-sm text-gray-700">{cell}</td>)}
          </tr>
        ))}
      </tbody>
    </table>
  )
}

// ── New Patient Modal ─────────────────────────────────────────────────────────
const patientSchema = z.object({
  firstName: z.string().min(1, 'validation.required'),
  lastName: z.string().min(1, 'validation.required'),
  dateOfBirth: z.string().min(1, 'validation.required').refine(isValidBirthDate, 'patients.form.dobInvalid'),
  gender: z.enum(['Male', 'Female', 'NonBinary', 'PreferNotToSay']),
  bloodType: z.enum(['APos','ANeg','BPos','BNeg','ABPos','ABNeg','OPos','ONeg','Unknown']),
  email: z.string().email('validation.invalidEmail'),
  phone: z.string().min(7, 'validation.required'),
  primaryCondition: z.string().optional(),
  allergies: z.string().optional(),
  insuranceProvider: z.string().optional(),
  doctorId: z.string().optional(),
})
type PatientForm = z.infer<typeof patientSchema>

function NewPatientModal({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation()
  const role = useAuthStore(s => s.user?.role)
  const clinical = can(role, 'PatientClinicalFields')
  const { data: doctors } = useClinicDoctors()
  // Roles without clinical access cannot set blood group, condition or allergies: the API stores them empty
  const { register, handleSubmit, formState: { errors } } = useForm<PatientForm>({
    resolver: zodResolver(patientSchema),
    defaultValues: clinical ? undefined : { bloodType: 'Unknown' },
  })
  const create = useCreatePatient()

  const onSubmit = (data: PatientForm) => {
    const body = { ...data, doctorId: data.doctorId || undefined }
    create.mutate(body as unknown as CreatePatientRequest, { onSuccess: onClose })
  }

  return (
    <Modal title={t('patients.new')} onClose={onClose}>
      <form onSubmit={handleSubmit(onSubmit)} className="space-y-4">
        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <Field label={t('patients.form.firstName')} error={errors.firstName?.message}><input className="input" {...register('firstName')} /></Field>
          <Field label={t('patients.form.lastName')} error={errors.lastName?.message}><input className="input" {...register('lastName')} /></Field>
        </div>
        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <Field label={t('patients.form.dateOfBirth')} error={errors.dateOfBirth?.message}><input className="input" type="date" min={MIN_BIRTH_DATE} max={todayISO()} {...register('dateOfBirth')} /></Field>
          <Field label={t('patients.form.gender')} error={errors.gender?.message}>
            <select className="input" {...register('gender')}>
              <option value="">{t('common.select')}</option>
              {['Male','Female','NonBinary','PreferNotToSay'].map(g => <option key={g} value={g}>{displayEnum(g)}</option>)}
            </select>
          </Field>
        </div>
        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <Field label={t('patients.form.email')} error={errors.email?.message}><input className="input" type="email" {...register('email')} /></Field>
          <Field label={t('patients.form.phone')} error={errors.phone?.message}><input className="input" {...register('phone')} /></Field>
        </div>
        {clinical && (
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <Field label={t('patients.form.bloodType')} error={errors.bloodType?.message}>
              <select className="input" {...register('bloodType')}>
                <option value="">{t('common.select')}</option>
                {Object.entries(bloodTypeDisplay).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
              </select>
            </Field>
            <Field label={t('patients.form.primaryCondition')}><input className="input" {...register('primaryCondition')} /></Field>
          </div>
        )}
        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
          {clinical && <Field label={t('patients.form.allergies')}><input className="input" {...register('allergies')} /></Field>}
          <Field label={t('patients.form.insurance')}><input className="input" {...register('insuranceProvider')} /></Field>
        </div>
        {doctors && doctors.length > 1 && (
          <Field label={t('patients.form.doctor')}>
            <select className="input" {...register('doctorId')}>
              <option value="">{t('patients.form.doctorAuto')}</option>
              {doctors.map(d => <option key={d.userId} value={d.userId}>{d.fullName}</option>)}
            </select>
          </Field>
        )}
        <div className="flex justify-end gap-3 pt-2">
          <button type="button" className="btn-ghost" onClick={onClose}>{t('common.cancel')}</button>
          <button type="submit" className="btn-primary" disabled={create.isPending} aria-busy={create.isPending}>
            {create.isPending ? <Spinner className="w-4 h-4" /> : t('patients.form.create')}
          </button>
        </div>
      </form>
    </Modal>
  )
}

export function Modal({ title, onClose, children }: { title: string; onClose: () => void; children: React.ReactNode }) {
  const { t } = useTranslation()
  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center" onClick={onClose}>
      <div className="absolute inset-0 bg-black/40 backdrop-blur-sm" />
      <div className="relative bg-white rounded-2xl shadow-modal w-full max-w-lg mx-4 max-h-[90vh] max-h-[90dvh] overflow-y-auto"
        onClick={e => e.stopPropagation()}>
        <div className="flex items-center justify-between px-4 sm:px-6 py-4 border-b border-border">
          <h2 className="font-bold text-gray-900">{title}</h2>
          <button className="btn-ghost p-1" aria-label={t('common.close')} onClick={onClose}>✕</button>
        </div>
        <div className="px-4 sm:px-6 py-5">{children}</div>
      </div>
    </div>
  )
}

function Field({ label, error, children }: { label: string; error?: string; children: React.ReactNode }) {
  const { t } = useTranslation()
  return (
    <div>
      <label className="label">{label}</label>
      {children}
      {error && <p className="text-red-500 text-xs mt-1">{tError(t, error)}</p>}
    </div>
  )
}
