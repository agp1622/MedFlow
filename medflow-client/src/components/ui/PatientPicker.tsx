import { useEffect, useId, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { usePatients } from '@/hooks/queries'
import { Spinner } from '@/components/ui'

const PAGE_SIZE = 20

interface Props {
  /** Selected patient id, or 0 / empty for none */
  value: number | string | undefined
  onChange: (id: number) => void
  placeholder: string
  id?: string
  /** Patients that must not be offered (for example, those already on a list) */
  excludeIds?: Set<number>
}

/**
 * Searchable patient selector. It queries the API for the first 20 matches of what is typed, so it keeps working
 * for clinics with far more patients than any fixed-size dropdown could hold.
 */
export function PatientPicker({ value, onChange, placeholder, id, excludeIds }: Props) {
  const { t } = useTranslation()
  const autoId = useId()
  const listId = `${autoId}-list`
  const [text, setText] = useState('')
  const [search, setSearch] = useState('')
  const [open, setOpen] = useState(false)
  const [selected, setSelected] = useState<{ id: number; name: string } | null>(null)
  const boxRef = useRef<HTMLDivElement>(null)

  // Wait for a pause in typing before asking the server
  useEffect(() => {
    const handle = setTimeout(() => setSearch(text.trim()), 250)
    return () => clearTimeout(handle)
  }, [text])

  // Close when clicking elsewhere
  useEffect(() => {
    const onDown = (e: MouseEvent) => { if (!boxRef.current?.contains(e.target as Node)) setOpen(false) }
    document.addEventListener('mousedown', onDown)
    return () => document.removeEventListener('mousedown', onDown)
  }, [])

  // The form was reset from outside
  useEffect(() => {
    if (!Number(value)) { setSelected(null); setText('') }
  }, [value])

  const { data, isFetching } = usePatients({ page: 1, pageSize: PAGE_SIZE + (excludeIds?.size ?? 0), search: search || undefined })
  const items = (data?.items ?? []).filter(p => !excludeIds?.has(p.id)).slice(0, PAGE_SIZE)

  const choose = (p: { id: number; fullName: string }) => {
    setSelected({ id: p.id, name: p.fullName })
    setText('')
    setOpen(false)
    onChange(p.id)
  }

  const clear = () => { setSelected(null); setText(''); onChange(0) }

  if (selected && Number(value) === selected.id) {
    return (
      <div className="input flex items-center justify-between gap-2" ref={boxRef}>
        <span className="truncate">{selected.name}</span>
        <button type="button" className="text-xs text-gray-500 hover:text-gray-800" onClick={clear}>
          {t('common.clear')}
        </button>
      </div>
    )
  }

  return (
    <div className="relative" ref={boxRef}>
      <input
        id={id}
        className="input"
        type="text"
        role="combobox"
        aria-expanded={open}
        aria-controls={listId}
        aria-autocomplete="list"
        autoComplete="off"
        placeholder={placeholder}
        value={text}
        onFocus={() => setOpen(true)}
        onChange={e => { setText(e.target.value); setOpen(true) }}
        onKeyDown={e => { if (e.key === 'Escape') setOpen(false) }}
      />
      {open && (
        <ul id={listId} role="listbox"
          className="absolute z-20 mt-1 max-h-60 w-full overflow-auto rounded-lg border border-border bg-white shadow-modal">
          {isFetching && items.length === 0 && (
            <li className="flex justify-center p-3"><Spinner className="w-4 h-4" /></li>
          )}
          {!isFetching && items.length === 0 && (
            <li className="px-3 py-2 text-sm text-gray-500">{t('common.noResults')}</li>
          )}
          {items.map(p => (
            <li key={p.id} role="option" aria-selected={false}
              className="cursor-pointer px-3 py-2 text-sm text-gray-800 hover:bg-gray-100"
              onMouseDown={e => e.preventDefault()}
              onClick={() => choose(p)}>
              {p.fullName}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
