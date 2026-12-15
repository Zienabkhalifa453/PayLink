import { Link, useParams } from 'react-router';
import { ArrowLeft, RefreshCw, SearchX } from 'lucide-react';
import { PaymentTimeline, StatusBadge, statusMeta } from '../components/payment-bits';
import { PaymentMessages } from '../components/PaymentMessages';
import { Alert, Badge, Button, Card, CardHeader, CopyText, DetailRow, EmptyState, Skeleton } from '../components/ui';
import { ApiError } from '../lib/api';
import { formatDateTime, formatDuration, formatMoney } from '../lib/format';
import { isFinal, usePayment } from '../lib/payments';

export function PaymentPage() {
  const { paymentId } = useParams();
  const payment = usePayment(paymentId);
  const back = '/payments';

  if (payment.isLoading) {
    return (
      <div className="space-y-4">
        <Skeleton className="h-8 w-64" />
        <Skeleton className="h-64 rounded-2xl" />
      </div>
    );
  }

  if (payment.isError || !payment.data) {
    const error = payment.error;
    const forbidden = error instanceof ApiError && error.status === 403;
    return (
      <Card>
        <EmptyState
          icon={<SearchX className="size-6" />}
          title={forbidden ? 'Not your payment' : 'Payment not found'}
          action={
            <Link to={back}>
              <Button variant="secondary">Back to payments</Button>
            </Link>
          }
        >
          {forbidden
            ? 'Only the customer who paid, support and admins can see a payment.'
            : error instanceof Error
              ? error.message
              : 'There is no payment with this id.'}
        </EmptyState>
      </Card>
    );
  }

  const p = payment.data;
  const live = !isFinal(p.status);
  const first = p.history[0];
  const last = p.history[p.history.length - 1];

  return (
    <>
      <Link
        to={back}
        className="mb-4 inline-flex items-center gap-1.5 text-sm text-zinc-500 hover:text-zinc-900 dark:hover:text-zinc-100"
      >
        <ArrowLeft className="size-4" /> Payments
      </Link>

      <div className="mb-6 flex flex-wrap items-center justify-between gap-4">
        <div>
          <p className="text-sm text-zinc-500 dark:text-zinc-400">
            {p.billerCode} · <span className="font-mono">{p.accountNumber}</span>
          </p>
          <h1 className="tabular mt-1 text-3xl font-semibold tracking-tight">{formatMoney(p.total)}</h1>
        </div>
        <div className="flex items-center gap-2">
          {live && (
            <Badge tone="warning" icon={<RefreshCw className="size-3 animate-spin" />}>
              Updating live
            </Badge>
          )}
          <StatusBadge status={p.status} className="px-3 py-1 text-sm" />
        </div>
      </div>

      {live && (
        <Alert tone="warning" className="mb-6" title={statusMeta[p.status].label}>
          {p.message}
        </Alert>
      )}

      <div className="grid gap-6 lg:grid-cols-[1fr_24rem]">
        <Card>
          <CardHeader title="Details" />
          <dl className="divide-y divide-zinc-100 px-5 dark:divide-zinc-800">
            <DetailRow label="Payment id">
              <CopyText value={p.paymentId} />
            </DetailRow>
            <DetailRow label="Reference">
              <CopyText value={p.reference} />
            </DetailRow>
            <DetailRow label="Customer id">
              <CopyText value={p.customerId} />
            </DetailRow>
            <DetailRow label="Biller">{p.billerCode}</DetailRow>
            <DetailRow label="Account number">
              <span className="font-mono">{p.accountNumber}</span>
            </DetailRow>
            <DetailRow label="Bill amount">{formatMoney(p.amount)}</DetailRow>
            <DetailRow label="Fee">{formatMoney(p.fee)}</DetailRow>
            <DetailRow label="Total">{formatMoney(p.total)}</DetailRow>
            {p.billerReference && (
              <DetailRow label="Biller receipt">
                <CopyText value={p.billerReference} />
              </DetailRow>
            )}
            {p.failureCode && (
              <DetailRow label="Failure">
                <Badge tone="danger">{p.failureCode}</Badge>
              </DetailRow>
            )}
            {p.failureReason && <DetailRow label="Reason">{p.failureReason}</DetailRow>}
            <DetailRow label="Created">{formatDateTime(p.createdAt)}</DetailRow>
            <DetailRow label="Last change">{formatDateTime(p.updatedAt)}</DetailRow>
            {first && last && first !== last && (
              <DetailRow label="Start to last change">{formatDuration(first.at, last.at)}</DetailRow>
            )}
          </dl>
          {!live && <p className="px-5 py-4 text-sm text-zinc-500 dark:text-zinc-400">{p.message}</p>}
        </Card>

        <div className="space-y-6">
          <Card className="h-fit">
            <CardHeader title="Status history" description="Every change is kept (FR-20)." />
            <div className="p-5">
              <PaymentTimeline history={p.history} live={live} />
            </div>
          </Card>
          <PaymentMessages paymentId={p.paymentId} final={!live} />
        </div>
      </div>
    </>
  );
}
