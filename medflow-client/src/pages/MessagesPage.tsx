import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import toast from 'react-hot-toast'
import { PageHeader } from '@/components/layout/AppLayout'
import { MessageThread } from '@/components/MessageThread'
import { EmptyState, PageSpinner } from '@/components/ui'
import { useMarkThreadRead, useMessageThreads, usePatientThread, useSendStaffMessage } from '@/hooks/queries'
import { attachmentsApi } from '@/api/services'
import { fmt } from '@/utils/format'

/** The clinic inbox: patients with messages on the left (unread first), the selected conversation on the right. */
export function MessagesPage() {
  const { t } = useTranslation()
  const threads = useMessageThreads()
  const [patientId, setPatientId] = useState<number | null>(null)
  const thread = usePatientThread(patientId)
  const send = useSendStaffMessage()
  const markRead = useMarkThreadRead()

  const selected = threads.data?.find(x => x.patientId === patientId)
  const unreadHere = selected?.unreadCount ?? 0

  // Opening a conversation reads it
  useEffect(() => {
    if (patientId != null && unreadHere > 0 && thread.isSuccess && !markRead.isPending) markRead.mutate(patientId)
    // eslint-disable-next-line react-hooks/exhaustive-deps -- only when the conversation data arrives or unread changes
  }, [patientId, unreadHere, thread.isSuccess, thread.dataUpdatedAt])

  const download = async (id: number, fileName: string) => {
    try { await attachmentsApi.download(id, fileName) } catch { toast.error(t('errors.generic')) }
  }

  if (threads.isLoading) return <PageSpinner />

  return (
    <>
      <PageHeader title={t('messages.title')} subtitle={t('messages.subtitle')} />
      <div className="flex-1 overflow-y-auto px-4 sm:px-6 lg:px-8 py-4 sm:py-6">
        {!threads.data?.length ? (
          <EmptyState title={t('messages.inboxEmpty')} />
        ) : (
          <div className="grid grid-cols-1 lg:grid-cols-[320px_1fr] gap-5">
            <ul className="card divide-y divide-border self-start">
              {threads.data.map(x => (
                <li key={x.patientId}>
                  <button type="button" onClick={() => setPatientId(x.patientId)} aria-current={x.patientId === patientId}
                    className={`w-full text-left px-4 py-3 hover:bg-gray-50 ${x.patientId === patientId ? 'bg-primary-50' : ''}`}>
                    <div className="flex items-center justify-between gap-2">
                      <span className="font-medium text-gray-900 truncate">{x.patientName}</span>
                      {x.unreadCount > 0 && (
                        <span className="badge bg-primary-600 text-white" aria-label={t('messages.unreadCount', { count: x.unreadCount })}>{x.unreadCount}</span>
                      )}
                    </div>
                    <p className="text-xs text-gray-500 truncate">{x.lastMessagePreview || t('messages.attachmentOnly')}</p>
                    <p className="text-xs text-gray-400">{fmt.dateTime(x.lastMessageAt)}</p>
                  </button>
                </li>
              ))}
            </ul>
            <section className="card p-5">
              {patientId == null ? (
                <p className="text-sm text-gray-500">{t('messages.pickConversation')}</p>
              ) : (
                <>
                  <h2 className="text-base font-semibold text-gray-900 mb-2">{selected?.patientName}</h2>
                  <MessageThread messages={thread.data ?? []} loading={thread.isLoading} sending={send.isPending}
                    onSend={(body, file) => send.mutateAsync({ patientId, body, file })} onDownload={download} />
                </>
              )}
            </section>
          </div>
        )}
      </div>
    </>
  )
}
