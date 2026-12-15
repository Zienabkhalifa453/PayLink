import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { ArrowDownLeft, ArrowUpRight, Lock, Wallet } from 'lucide-react';
import { formatAmount, formatDateTime, formatSignedMoney, humanize, shortId } from '../lib/format';
import type { LedgerEntryType, LedgerLine, WalletBalance } from '../lib/types';
import { Badge, CopyText, EmptyState, Skeleton, cn, type Tone } from './ui';

/** The gradient balance card: available to spend, and held for payments in progress. */
export function WalletCard({
  wallet,
  owner,
  loading,
  actions,
}: {
  wallet?: WalletBalance;
  owner?: string;
  loading?: boolean;
  actions?: ReactNode;
}) {
  return (
    <div className="relative overflow-hidden rounded-3xl bg-linear-to-br from-brand-600 via-brand-700 to-brand-950 p-6 text-white shadow-xl shadow-brand-900/20 sm:p-7">
      <div className="pointer-events-none absolute -top-24 -right-16 size-72 rounded-full bg-fuchsia-400/30 blur-3xl" />
      <div className="pointer-events-none absolute -bottom-28 -left-10 size-72 rounded-full bg-teal-300/20 blur-3xl" />
      <div className="pointer-events-none absolute inset-0 bg-[radial-gradient(circle_at_1px_1px,rgba(255,255,255,0.08)_1px,transparent_0)] [background-size:22px_22px]" />

      <div className="relative">
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-2 text-sm text-white/70">
            <Wallet className="size-4" />
            <span>{owner ? `${owner}'s wallet` : 'Wallet'}</span>
          </div>
          <span className="rounded-full bg-white/15 px-2.5 py-0.5 text-xs font-medium backdrop-blur">
            {wallet?.currency ?? 'EGP'}
          </span>
        </div>

        <p className="mt-6 text-sm text-white/70">Available balance</p>
        {loading || !wallet ? (
          <Skeleton className="mt-2 h-11 w-56 bg-white/20 dark:bg-white/20" />
        ) : (
          <p className="tabular mt-1 text-4xl font-semibold tracking-tight sm:text-5xl">
            <span className="mr-2 text-xl font-medium text-white/60 sm:text-2xl">EGP</span>
            {formatAmount(wallet.available)}
          </p>
        )}

        <div className="mt-5 flex flex-wrap items-center gap-3">
          <span className="inline-flex items-center gap-1.5 rounded-full bg-white/10 px-3 py-1 text-xs backdrop-blur">
            <Lock className="size-3.5" />
            Held for payments in progress:
            <strong className="tabular font-semibold">{wallet ? formatAmount(wallet.held) : '—'}</strong>
          </span>
        </div>

        {actions && <div className="mt-6 flex flex-wrap gap-2">{actions}</div>}
      </div>
    </div>
  );
}

const typeTone: Record<LedgerEntryType, Tone> = {
  TopUp: 'success',
  Hold: 'warning',
  Release: 'info',
  Charge: 'brand',
  FeeIncome: 'brand',
  Commission: 'success',
  CommissionReversal: 'danger',
  Reversal: 'danger',
  Adjustment: 'neutral',
};

/** Ledger entries, newest first. A hold shows as two lines: out of Available, into Held. */
export function LedgerTable({ entries, loading }: { entries?: LedgerLine[]; loading?: boolean }) {
  if (loading) {
    return (
      <div className="space-y-3 p-5">
        {Array.from({ length: 5 }, (_, i) => (
          <Skeleton key={i} className="h-10" />
        ))}
      </div>
    );
  }

  if (!entries || entries.length === 0) {
    return (
      <EmptyState icon={<Wallet className="size-6" />} title="No wallet activity yet">
        Top-ups, holds and charges appear here as soon as money moves.
      </EmptyState>
    );
  }

  return (
    <div className="scrollbar-thin overflow-x-auto">
      <table className="w-full text-sm">
        <thead>
          <tr className="text-left text-xs font-medium tracking-wide text-zinc-500 uppercase dark:text-zinc-400">
            <th className="px-5 py-3">Entry</th>
            <th className="px-3 py-3">Balance</th>
            <th className="px-3 py-3">Reference</th>
            <th className="px-3 py-3">Payment</th>
            <th className="px-3 py-3">When</th>
            <th className="px-5 py-3 text-right">Amount</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-zinc-100 dark:divide-zinc-800">
          {entries.map((entry, index) => (
            <tr key={`${entry.reference}-${entry.bucket}-${index}`} className="hover:bg-zinc-50/70 dark:hover:bg-zinc-800/40">
              <td className="px-5 py-3">
                <div className="flex items-center gap-3">
                  <span
                    className={cn(
                      'flex size-8 items-center justify-center rounded-full',
                      entry.amount >= 0
                        ? 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/10 dark:text-emerald-400'
                        : 'bg-rose-50 text-rose-600 dark:bg-rose-500/10 dark:text-rose-400',
                    )}
                  >
                    {entry.amount >= 0 ? <ArrowDownLeft className="size-4" /> : <ArrowUpRight className="size-4" />}
                  </span>
                  <Badge tone={typeTone[entry.type]}>{humanize(entry.type)}</Badge>
                </div>
              </td>
              <td className="px-3 py-3 text-zinc-500 dark:text-zinc-400">{entry.bucket}</td>
              <td className="px-3 py-3">
                <CopyText value={entry.reference} />
              </td>
              <td className="px-3 py-3">
                {entry.paymentId ? (
                  <Link
                    to={`/payments/${entry.paymentId}`}
                    className="font-mono text-xs text-brand-600 hover:underline dark:text-brand-300"
                  >
                    {shortId(entry.paymentId)}
                  </Link>
                ) : (
                  <span className="text-zinc-300 dark:text-zinc-600">—</span>
                )}
              </td>
              <td className="px-3 py-3 whitespace-nowrap text-zinc-500 dark:text-zinc-400">
                {formatDateTime(entry.createdAt)}
              </td>
              <td
                className={cn(
                  'tabular px-5 py-3 text-right font-semibold whitespace-nowrap',
                  entry.amount >= 0 ? 'text-emerald-600 dark:text-emerald-400' : 'text-zinc-900 dark:text-zinc-100',
                )}
              >
                {formatSignedMoney(entry.amount)}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
