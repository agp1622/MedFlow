import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Paperclip, Send, X } from 'lucide-react'
import toast from 'react-hot-toast'
import { Spinner } from '@/components/ui'
import { fmt } from '@/utils/format'
import type { MessageDto } from '@/types'

const MAX_FILE = 10 * 1024 * 1024
const ACCEPT = 'image/png,image/jpeg,image/gif,image/webp,application/pdf'

interface Props {
  messages: MessageDto[]
  loading?: boolean
  sending: boolean
  onSend: (body: string, file: File | null) => Promise<unknown>
  onDownload: (id: number, fileName: string) => void
  /** Shown above the composer, e.g. why sending is unavailable. When set the composer is disabled. */
  blockedReason?: string
}

/** One conversation: the messages (oldest first) and the composer. Used by the patient portal and the staff inbox. */
export function MessageThread({ messages, loading, sending, onSend, onDownload, blockedReason }: Props) {
  const { t } = useTranslation()
  const [body, setBody] = useState('')
  const [file, setFile] = useState<File | null>(null)
  const fileInput = useRef<HTMLInputElement>(null)
  const bottom = useRef<HTMLDivElement>(null)

  // Keep the newest message in view
  useEffect(() => { bottom.current?.scrollIntoView?.({ block: 'end' }) }, [messages.length])

  const pick = (f: File | undefined) => {
    if (!f) return
    if (f.size > MAX_FILE) { toast.error(t('messages.fileTooLarge')); return }
    setFile(f)
  }

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!body.trim() && !file) return
    try {
      await onSend(body.trim(), file)
      setBody(''); setFile(null)
      if (fileInput.current) fileInput.current.value = ''
    } catch { /* the hook already showed why; the draft stays so nothing typed is lost */ }
  }

  return (
    <div className="flex flex-col min-h-0">
      <div className="flex-1 overflow-y-auto space-y-3 py-2 max-h-[55vh]" aria-live="polite">
        {loading ? <div className="flex justify-center py-6"><Spinner className="w-6 h-6" /></div>
          : messages.length === 0 ? <p className="text-sm text-gray-500 text-center py-6">{t('messages.empty')}</p>
          : messages.map(m => (
            <div key={m.id} className={`flex ${m.fromPatient ? 'justify-start' : 'justify-end'}`}>
              <div className={`max-w-[85%] rounded-2xl px-4 py-2.5 text-sm ${m.fromPatient ? 'bg-gray-100 text-gray-900' : 'bg-primary-600 text-white'}`}>
                <p className={`text-xs mb-0.5 ${m.fromPatient ? 'text-gray-500' : 'text-white/80'}`}>{m.senderName} · {fmt.dateTime(m.sentAt)}</p>
                {m.body && <p className="whitespace-pre-wrap break-words">{m.body}</p>}
                {m.attachment && (
                  <button type="button" onClick={() => onDownload(m.attachment!.id, m.attachment!.fileName)}
                    className={`mt-1 inline-flex items-center gap-1 text-xs underline ${m.fromPatient ? 'text-primary-700' : 'text-white'}`}>
                    <Paperclip size={12} />{m.attachment.fileName}
                  </button>
                )}
              </div>
            </div>
          ))}
        <div ref={bottom} />
      </div>

      {blockedReason ? (
        <p className="text-sm text-amber-700 bg-amber-50 rounded-lg p-3 mt-2">{blockedReason}</p>
      ) : (
        <form onSubmit={submit} className="mt-3 space-y-2">
          <label className="sr-only" htmlFor="msg-body">{t('messages.write')}</label>
          <textarea id="msg-body" className="input min-h-[72px]" maxLength={4000} placeholder={t('messages.write')}
            value={body} onChange={e => setBody(e.target.value)} />
          <div className="flex items-center justify-between gap-2">
            <div className="flex items-center gap-2 min-w-0">
              <input ref={fileInput} type="file" accept={ACCEPT} className="sr-only" id="msg-file" onChange={e => pick(e.target.files?.[0])} />
              <label htmlFor="msg-file" className="btn-secondary cursor-pointer inline-flex items-center gap-1">
                <Paperclip size={14} />{t('messages.attach')}
              </label>
              {file && (
                <span className="text-xs text-gray-600 truncate inline-flex items-center gap-1">
                  {file.name}
                  <button type="button" aria-label={t('messages.removeFile')} onClick={() => { setFile(null); if (fileInput.current) fileInput.current.value = '' }}>
                    <X size={12} />
                  </button>
                </span>
              )}
            </div>
            <button type="submit" className="btn-primary inline-flex items-center gap-1" disabled={sending || (!body.trim() && !file)} aria-busy={sending}>
              {sending ? <Spinner className="w-4 h-4" /> : <Send size={14} />}{t('messages.send')}
            </button>
          </div>
        </form>
      )}
    </div>
  )
}
