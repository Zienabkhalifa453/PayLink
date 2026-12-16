import { useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router';
import { useQuery } from '@tanstack/react-query';
import {
  Activity,
  ArrowRight,
  Ban,
  Building2,
  FlaskConical,
  HandCoins,
  History,
  Plus,
  ReceiptText,
  ScrollText,
  Search,
  ShieldCheck,
  Zap,
} from 'lucide-react';
import { CategoryIcon } from '../components/payment-bits';
import { Alert, Badge, Button, Card, CardHeader, EmptyState, Input, Skeleton, StatTile } from '../components/ui';
import { LedgerTable, WalletCard } from '../components/wallet-bits';
import { api } from '../lib/api';
import { formatDateTime, humanize } from '../lib/format';
import { useMyPayments } from '../lib/payments';
import { useBillers, useEntries, useProfile, useWallet } from '../lib/queries';
import { isStaff, useSession } from '../lib/session';
import { PaymentList } from './PaymentsPage';

export function DashboardPage() {
  const session = useSession();
  return isStaff(session?.role) ? <StaffDashboard /> : <MoneyDashboard />;
}

function greeting() {
  const hour = new Date().getHours();
  return hour < 12 ? 'Good morning' : hour < 18 ? 'Good afternoon' : 'Good evening';
}

// --- Customers and agents ------------------------------------------------------------------

function MoneyDashboard() {
  const session = useSession();
  const profile = useProfile();
  const wallet = useWallet(session?.userId);
  const entries = useEntries(session?.userId, 0, 6);
  const agent = session?.role === 'AGENT';
  const firstName = profile.data?.name.split(' ')[0];

  return (
    <>
      <div className="mb-6">
        <p className="text-sm text-zinc-500 dark:text-zinc-400">{greeting()}</p>
        {firstName ? (
          <h1 className="text-2xl font-semibold tracking-tight">{firstName} 👋</h1>
        ) : (
          <Skeleton className="mt-1 h-8 w-40" />
        )}
      </div>

      {profile.data?.blocked && (
        <Alert tone="danger" icon={<Ban className="size-4" />} title="Your account is blocked" className="mb-6">
          You cannot pay or top up until support lifts the block.
        </Alert>
      )}

      <div className="grid gap-6 lg:grid-cols-[1fr_22rem]">
        <WalletCard
          wallet={wallet.data}
          owner={firstName}
          loading={wallet.isLoading}
          actions={
            <>
              {!agent && (
                <Link to="/pay">
                  <Button className="bg-white text-brand-700 shadow-none hover:bg-white/90" icon={<Zap className="size-4" />}>
                    Pay a bill
                  </Button>
                </Link>
              )}
              {agent && (
                <Link to="/agent">
                  <Button className="bg-white text-brand-700 shadow-none hover:bg-white/90" icon={<HandCoins className="size-4" />}>
                    Cash top-up
                  </Button>
                </Link>
              )}
              <Link to="/wallet">
                <Button className="bg-white/15 text-white shadow-none ring-1 ring-white/25 hover:bg-white/25" icon={<Plus className="size-4" />}>
                  Top up
                </Button>
              </Link>
            </>
          }
        />
        {agent ? <AgentFacts /> : <QuickPay />}
      </div>

      <div className="mt-6 grid gap-6 xl:grid-cols-2">
        {!agent && <RecentPayments />}
        <Card className={agent ? 'xl:col-span-2' : undefined}>
          <CardHeader
            icon={<History className="size-4" />}
            title="Recent wallet activity"
            actions={
              <Link to="/wallet" className="text-sm font-medium text-brand-600 hover:underline dark:text-brand-300">
                All entries
              </Link>
            }
          />
          <LedgerTable entries={entries.data} loading={entries.isLoading} />
        </Card>
      </div>
    </>
  );
}

function QuickPay() {
  const billers = useBillers();
  const services = (billers.data ?? []).flatMap((b) => b.services.filter((s) => s.enabled));

  return (
    <Card>
      <CardHeader title="Quick pay" description="Choose a biller to start." />
      <div className="space-y-1 p-2">
        {billers.isLoading &&
          [0, 1, 2].map((i) => <Skeleton key={i} className="m-2 h-12" />)}
        {services.map((service) => (
          <Link
            key={service.id}
            to={`/pay?service=${service.id}`}
            className="group flex items-center gap-3 rounded-xl p-3 transition hover:bg-zinc-50 dark:hover:bg-zinc-800/50"
          >
            <CategoryIcon category={service.category} size="sm" />
            <span className="min-w-0 flex-1">
              <span className="block text-sm font-medium">{service.billerName}</span>
              <span className="block truncate text-xs text-zinc-500 dark:text-zinc-400">{service.name}</span>
            </span>
            <ArrowRight className="size-4 text-zinc-300 transition group-hover:translate-x-0.5 group-hover:text-brand-500" />
          </Link>
        ))}
      </div>
      <div className="border-t border-zinc-100 p-3 dark:border-zinc-800">
        <Link
          to="/scenarios"
          className="flex items-center gap-2 rounded-lg px-2 py-1.5 text-sm text-zinc-600 hover:text-brand-600 dark:text-zinc-400 dark:hover:text-brand-300"
        >
          <FlaskConical className="size-4" /> Test scenarios for every hard case
        </Link>
      </div>
    </Card>
  );
}

function AgentFacts() {
  return (
    <Card className="p-5">
      <p className="font-semibold">How agent top-ups work</p>
      <ol className="mt-3 space-y-3 text-sm text-zinc-600 dark:text-zinc-300">
        <li className="flex gap-3">
          <Badge tone="brand">1</Badge> Keep money in your float (top up by card).
        </li>
        <li className="flex gap-3">
          <Badge tone="brand">2</Badge> Take cash from a registered customer.
        </li>
        <li className="flex gap-3">
          <Badge tone="brand">3</Badge> Credit their wallet: the amount moves from your float to theirs.
        </li>
      </ol>
    </Card>
  );
}

function RecentPayments() {
  const session = useSession();
  const { payments, loading } = useMyPayments(session?.userId);

  return (
    <Card>
      <CardHeader
        icon={<ReceiptText className="size-4" />}
        title="Recent payments"
        actions={
          <Link to="/payments" className="text-sm font-medium text-brand-600 hover:underline dark:text-brand-300">
            All payments
          </Link>
        }
      />
      {loading ? (
        <div className="space-y-3 p-5">
          {[0, 1, 2].map((i) => (
            <Skeleton key={i} className="h-12" />
          ))}
        </div>
      ) : payments.length === 0 ? (
        <EmptyState icon={<ReceiptText className="size-6" />} title="No payments yet">
          Top up your wallet, then pay your first bill.
        </EmptyState>
      ) : (
        <PaymentList payments={payments.slice(0, 6)} />
      )}
    </Card>
  );
}

// --- Support and admins ------------------------------------------------------------------

function StaffDashboard() {
  const session = useSession();
  const profile = useProfile();
  const navigate = useNavigate();
  const billers = useBillers(true);
  const audit = useQuery({ queryKey: ['audit', 'recent'], queryFn: () => api.audit(undefined, 8) });
  const health = useQuery({ queryKey: ['health', 'ready'], queryFn: () => api.health('ready'), retry: false });
  const [phone, setPhone] = useState('');

  const enabled = billers.data?.filter((b) => b.enabled).length ?? 0;
  const services = billers.data?.reduce((sum, b) => sum + b.services.length, 0) ?? 0;

  const find = (event: FormEvent) => {
    event.preventDefault();
    if (phone.trim()) navigate(`/staff/users?phone=${encodeURIComponent(phone.trim())}`);
  };

  return (
    <>
      <div className="mb-6">
        <p className="text-sm text-zinc-500 dark:text-zinc-400">{greeting()}</p>
        <h1 className="text-2xl font-semibold tracking-tight">
          {profile.data?.name ?? '…'} <Badge tone={session?.role === 'ADMIN' ? 'warning' : 'info'}>{session?.role}</Badge>
        </h1>
      </div>

      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <StatTile
          label="System"
          value={health.data?.status ?? (health.isError ? 'Offline' : '…')}
          icon={<Activity className="size-4" />}
          tone={health.data?.status === 'Healthy' ? 'success' : 'danger'}
          hint="API and MySQL readiness"
        />
        <StatTile
          label="Billers enabled"
          value={billers.data ? `${enabled} / ${billers.data.length}` : '…'}
          icon={<Building2 className="size-4" />}
          hint="Disabled billers are hidden from customers"
        />
        <StatTile label="Services" value={billers.data ? services : '…'} icon={<Zap className="size-4" />} tone="info" />
        <StatTile
          label="Latest audit"
          value={audit.data?.[0] ? humanize(audit.data[0].action) : '—'}
          icon={<ShieldCheck className="size-4" />}
          tone="warning"
          hint={audit.data?.[0] ? formatDateTime(audit.data[0].at) : 'Nothing audited yet'}
        />
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-[22rem_1fr]">
        <Card className="h-fit">
          <CardHeader icon={<Search className="size-4" />} title="Find a customer" description="By phone number." />
          <form onSubmit={find} className="flex gap-2 p-5">
            <Input
              placeholder="01012345678"
              value={phone}
              onChange={(event) => setPhone(event.target.value)}
              className="flex-1"
            />
            <Button type="submit" icon={<ArrowRight className="size-4" />} aria-label="Find" />
          </form>
        </Card>

        <Card>
          <CardHeader
            icon={<ScrollText className="size-4" />}
            title="Recent audit records"
            actions={
              <Link to="/staff/audit" className="text-sm font-medium text-brand-600 hover:underline dark:text-brand-300">
                Audit trail
              </Link>
            }
          />
          {audit.isLoading ? (
            <div className="space-y-3 p-5">
              {[0, 1, 2].map((i) => (
                <Skeleton key={i} className="h-10" />
              ))}
            </div>
          ) : !audit.data?.length ? (
            <EmptyState icon={<ScrollText className="size-6" />} title="No audit records yet" />
          ) : (
            <ul className="divide-y divide-zinc-100 dark:divide-zinc-800">
              {audit.data.map((line) => (
                <li key={line.id} className="flex items-center gap-4 px-5 py-3 text-sm">
                  <Badge tone="brand">{line.action}</Badge>
                  <span className="min-w-0 flex-1 truncate text-zinc-600 dark:text-zinc-300">{line.reason}</span>
                  <span className="text-xs whitespace-nowrap text-zinc-500">{formatDateTime(line.at)}</span>
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>
    </>
  );
}
