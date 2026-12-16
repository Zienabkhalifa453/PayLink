import { useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router';
import { ArrowRight, Info, ReceiptText, Search, Zap } from 'lucide-react';
import { StatusBadge } from '../components/payment-bits';
import { Alert, Button, Card, CardHeader, EmptyState, Input, PageHeader, Skeleton } from '../components/ui';
import { formatDateTime, formatMoney } from '../lib/format';
import { useMyPayments } from '../lib/payments';
import { isStaff, useSession } from '../lib/session';
import type { PaymentView } from '../lib/types';

export function PaymentsPage() {
  const session = useSession();
  const staff = isStaff(session?.role);

  return (
    <>
      <PageHeader
        title="Payments"
        description={staff ? 'Open any payment by its id.' : 'Your bill payments and their results.'}
        actions={
          !staff && (
            <Link to="/pay">
              <Button icon={<Zap className="size-4" />}>Pay a bill</Button>
            </Link>
          )
        }
      />
      <div className="space-y-6">
        <FindPayment />
        {!staff && <MyPayments />}
      </div>
    </>
  );
}

function FindPayment() {
  const navigate = useNavigate();
  const [id, setId] = useState('');
  const valid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(id.trim());

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (valid) navigate(`/payments/${id.trim()}`);
  };

  return (
    <Card>
      <form onSubmit={submit} className="flex flex-wrap items-end gap-3 p-5">
        <Input
          label="Payment id"
          placeholder="3f2b9c1e-…"
          value={id}
          onChange={(event) => setId(event.target.value)}
          prefix={<Search className="size-4" />}
          className="min-w-64 flex-1 [&_input]:font-mono"
        />
        <Button type="submit" disabled={!valid} icon={<ArrowRight className="size-4" />}>
          Open
        </Button>
      </form>
    </Card>
  );
}

function MyPayments() {
  const session = useSession();
  const { payments, loading } = useMyPayments(session?.userId);

  return (
    <Card>
      <CardHeader title="Your payments" description="Newest first. Payments still in progress update by themselves." />
      {loading ? (
        <div className="space-y-3 p-5">
          {[0, 1, 2].map((i) => (
            <Skeleton key={i} className="h-12" />
          ))}
        </div>
      ) : payments.length === 0 ? (
        <EmptyState
          icon={<ReceiptText className="size-6" />}
          title="No payments yet"
          action={
            <Link to="/pay">
              <Button>Pay your first bill</Button>
            </Link>
          }
        />
      ) : (
        <PaymentList payments={payments} />
      )}
      <div className="border-t border-zinc-100 p-4 dark:border-zinc-800">
        <Alert tone="neutral" icon={<Info className="size-4" />}>
          The API has no “list my payments” endpoint yet, so this list comes from your wallet's ledger plus the payments
          made in this browser.
        </Alert>
      </div>
    </Card>
  );
}

export function PaymentList({ payments }: { payments: PaymentView[] }) {
  return (
    <ul className="divide-y divide-zinc-100 dark:divide-zinc-800">
      {payments.map((payment) => (
        <li key={payment.paymentId}>
          <Link
            to={`/payments/${payment.paymentId}`}
            className="flex items-center gap-4 px-5 py-3.5 transition hover:bg-zinc-50 dark:hover:bg-zinc-800/40"
          >
            <div className="min-w-0 flex-1">
              <p className="truncate text-sm font-medium">
                {payment.billerCode} <span className="font-mono font-normal text-zinc-500">{payment.accountNumber}</span>
              </p>
              <p className="text-xs text-zinc-500 dark:text-zinc-400">
                {formatDateTime(payment.createdAt)} · <span className="font-mono">{payment.reference}</span>
              </p>
            </div>
            <StatusBadge status={payment.status} />
            <p className="tabular w-28 text-right text-sm font-semibold">{formatMoney(payment.total)}</p>
          </Link>
        </li>
      ))}
    </ul>
  );
}
