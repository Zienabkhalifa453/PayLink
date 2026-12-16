import { useEffect, useState } from 'react';
import { Link } from 'react-router';
import { ArrowRight, BellRing, Info, Inbox, MessageSquareText, Smartphone, Zap } from 'lucide-react';
import { Alert, Badge, Button, Card, CardHeader, EmptyState, PageHeader, Skeleton, cn, type Tone } from '../components/ui';
import { formatDateTime, timeAgo } from '../lib/format';
import { markMessagesSeen, messagesSeenAt, useMyMessages } from '../lib/messages';
import { useSession } from '../lib/session';
import type { NotificationStatus, NotificationView } from '../lib/types';

const statusTone: Record<NotificationStatus, Tone> = { Pending: 'warning', Delivered: 'success', Undelivered: 'danger' };

type Filter = 'All' | 'Sms' | 'Push';
const filters: { value: Filter; label: string }[] = [
  { value: 'All', label: 'All' },
  { value: 'Sms', label: 'SMS' },
  { value: 'Push', label: 'Push' },
];

/** US-8.01 / US-8.02 from the customer's side: every SMS and push PayLink sent you, newest first. */
export function MessagesPage() {
  const session = useSession();
  const userId = session?.userId;
  const messages = useMyMessages();
  const [filter, setFilter] = useState<Filter>('All');
  // Read once, before this visit marks everything as seen, so new messages keep their "New" badge.
  const [seenBefore] = useState(() => (userId ? messagesSeenAt(userId) : 0));

  useEffect(() => {
    if (userId && messages.data) markMessagesSeen(userId);
  }, [userId, messages.data]);

  const all = messages.data ?? [];
  const shown = filter === 'All' ? all : all.filter((m) => m.channel === filter);
  const count = (value: Filter) => (value === 'All' ? all.length : all.filter((m) => m.channel === value).length);

  return (
    <>
      <PageHeader title="Messages" description="The SMS and push messages PayLink sent you about your payments." />
      <div className="space-y-6">
        <Alert icon={<Info className="size-4" />} title="These are test messages">
          PayLink sends them to the fake SMS and push provider in <span className="font-mono">mocks/</span>, not to a
          real phone. A message is sent when a payment is Completed, or Failed with the money returned; never for
          Rejected or Unknown.
        </Alert>

        <Card>
          <CardHeader
            icon={<BellRing className="size-4" />}
            title="Your messages"
            description="Newest first, up to 50. Pending messages are retried after 30, 60 and 120 seconds."
            actions={
              <div className="flex rounded-xl bg-zinc-100 p-1 dark:bg-zinc-800">
                {filters.map((f) => (
                  <button
                    key={f.value}
                    type="button"
                    onClick={() => setFilter(f.value)}
                    className={cn(
                      'rounded-lg px-3 py-1 text-xs font-medium transition-colors',
                      filter === f.value
                        ? 'bg-white text-zinc-900 shadow-sm dark:bg-zinc-900 dark:text-zinc-50'
                        : 'text-zinc-500 hover:text-zinc-800 dark:text-zinc-400 dark:hover:text-zinc-200',
                    )}
                  >
                    {f.label} <span className="text-zinc-400">{count(f.value)}</span>
                  </button>
                ))}
              </div>
            }
          />

          {messages.isLoading && (
            <div className="space-y-3 p-5">
              <Skeleton className="h-24 rounded-xl" />
              <Skeleton className="h-24 rounded-xl" />
            </div>
          )}

          {messages.isError && (
            <div className="p-5">
              <Alert tone="danger" title="Could not load your messages">
                Check that the API is running, then refresh the page.
              </Alert>
            </div>
          )}

          {messages.data && shown.length === 0 && (
            <EmptyState
              icon={<Inbox className="size-6" />}
              title={all.length === 0 ? 'No messages yet' : 'No messages of this kind'}
              action={
                all.length === 0 && (
                  <Link to="/pay">
                    <Button icon={<Zap className="size-4" />}>Pay a bill</Button>
                  </Link>
                )
              }
            >
              {all.length === 0 && 'Pay a bill; when it is Completed you get an SMS and a push here.'}
            </EmptyState>
          )}

          {shown.length > 0 && (
            <ul className="divide-y divide-zinc-100 dark:divide-zinc-800">
              {shown.map((m) => (
                <MessageRow key={m.id} message={m} isNew={new Date(m.createdAt).getTime() > seenBefore} />
              ))}
            </ul>
          )}
        </Card>
      </div>
    </>
  );
}

function MessageRow({ message: m, isNew }: { message: NotificationView; isNew: boolean }) {
  const sms = m.channel === 'Sms';

  return (
    <li className={cn('flex gap-4 px-5 py-4', isNew && 'bg-brand-50/50 dark:bg-brand-500/5')}>
      <div
        className={cn(
          'flex size-10 shrink-0 items-center justify-center rounded-xl',
          sms
            ? 'bg-sky-50 text-sky-600 dark:bg-sky-500/10 dark:text-sky-300'
            : 'bg-fuchsia-50 text-fuchsia-600 dark:bg-fuchsia-500/10 dark:text-fuchsia-300',
        )}
      >
        {sms ? <MessageSquareText className="size-5" /> : <Smartphone className="size-5" />}
      </div>

      <div className="min-w-0 flex-1">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p className="flex items-center gap-2 text-sm font-medium text-zinc-900 dark:text-zinc-100">
            {sms ? 'SMS' : m.title || 'Push'}
            <span className="font-mono text-xs font-normal text-zinc-500">{m.recipient}</span>
            {isNew && <Badge tone="brand">New</Badge>}
          </p>
          <Badge tone={statusTone[m.status]}>{m.status}</Badge>
        </div>

        <p className="mt-1.5 text-sm text-zinc-700 dark:text-zinc-300">{m.text}</p>

        <div className="mt-2 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-zinc-500 dark:text-zinc-400">
          <span title={formatDateTime(m.createdAt)}>{timeAgo(m.createdAt)}</span>
          <span>
            {m.attempts} attempt{m.attempts === 1 ? '' : 's'}
          </span>
          {m.deliveredAt && <span>delivered {formatDateTime(m.deliveredAt)}</span>}
          {m.nextAttemptAt && <span>next try {formatDateTime(m.nextAttemptAt)}</span>}
          <Link
            to={`/payments/${m.paymentId}`}
            className="inline-flex items-center gap-1 font-medium text-brand-600 hover:text-brand-500 dark:text-brand-300"
          >
            Open payment <ArrowRight className="size-3" />
          </Link>
        </div>
        {m.lastError && <p className="mt-1 text-xs text-rose-600 dark:text-rose-400">Last error: {m.lastError}</p>}
      </div>
    </li>
  );
}
