import { useQuery } from '@tanstack/react-query';
import { BellRing, MessageSquareText } from 'lucide-react';
import { api } from '../lib/api';
import { formatDateTime } from '../lib/format';
import type { NotificationStatus, NotificationView } from '../lib/types';
import { Badge, Card, CardHeader, Skeleton, type Tone } from './ui';

const statusTone: Record<NotificationStatus, Tone> = { Pending: 'warning', Delivered: 'success', Undelivered: 'danger' };

/**
 * US-8.01 / US-8.02: the SMS and push messages of one payment, with attempts and retries.
 * They are sent in the background after the payment ends, so the list is polled for a while.
 */
export function PaymentMessages({ paymentId, final }: { paymentId: string; final: boolean }) {
  const messages = useQuery({
    queryKey: ['notifications', paymentId],
    queryFn: () => api.notifications(paymentId),
    refetchInterval: (query) => {
      const data = query.state.data;
      if (!final) return 3_000;
      if (!data || data.length === 0) return query.state.dataUpdateCount < 6 ? 2_000 : false;
      return data.some((n) => n.status === 'Pending') ? 5_000 : false;
    },
  });

  return (
    <Card className="h-fit">
      <CardHeader
        icon={<BellRing className="size-4" />}
        title="Messages to the customer"
        description="SMS + push after Completed or Failed (US-8.01); retried 3 times (US-8.02)."
      />
      <div className="space-y-3 p-5">
        {messages.isLoading && <Skeleton className="h-20 rounded-xl" />}
        {messages.data?.length === 0 && (
          <p className="text-sm text-zinc-500 dark:text-zinc-400">
            No messages. They are sent only when a payment is Completed, or Failed with the money returned; never for
            Rejected or Unknown.
          </p>
        )}
        {messages.data?.map((m) => <Message key={m.id} message={m} />)}
      </div>
    </Card>
  );
}

function Message({ message: m }: { message: NotificationView }) {
  return (
    <div className="rounded-xl border border-zinc-200 p-3 dark:border-zinc-800">
      <div className="flex items-center justify-between gap-2">
        <p className="flex items-center gap-1.5 text-sm font-medium">
          <MessageSquareText className="size-4 text-brand-500" />
          {m.channel === 'Sms' ? 'SMS' : 'Push'} · <span className="font-mono text-xs text-zinc-500">{m.recipient}</span>
        </p>
        <Badge tone={statusTone[m.status]}>{m.status}</Badge>
      </div>
      <p className="mt-2 text-sm text-zinc-700 dark:text-zinc-300">{m.text}</p>
      <p className="mt-2 text-xs text-zinc-500 dark:text-zinc-400">
        {m.attempts} attempt{m.attempts === 1 ? '' : 's'}
        {m.deliveredAt && ` · delivered ${formatDateTime(m.deliveredAt)}`}
        {m.nextAttemptAt && ` · next try ${formatDateTime(m.nextAttemptAt)}`}
      </p>
      {m.lastError && <p className="mt-1 text-xs text-red-600 dark:text-red-400">Last error: {m.lastError}</p>}
    </div>
  );
}
