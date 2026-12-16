import { useState, type FormEvent } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { ChevronLeft, ChevronRight, CreditCard, History, Plus } from 'lucide-react';
import { toast } from 'sonner';
import { toastError } from '../components/payment-bits';
import { Button, Card, CardHeader, Input, PageHeader, cn } from '../components/ui';
import { LedgerTable, WalletCard } from '../components/wallet-bits';
import { api, newIdempotencyKey } from '../lib/api';
import { formatMoney } from '../lib/format';
import { useEntries, useProfile, useWallet } from '../lib/queries';
import { useSession } from '../lib/session';

const pageSize = 15;

export function WalletPage() {
  const session = useSession();
  const profile = useProfile();
  const wallet = useWallet(session?.userId);
  const [page, setPage] = useState(0);
  const entries = useEntries(session?.userId, page * pageSize, pageSize);

  return (
    <>
      <PageHeader title="Wallet" description="Your balance and every ledger entry behind it." />
      <div className="grid gap-6 lg:grid-cols-[1fr_24rem]">
        <WalletCard wallet={wallet.data} owner={profile.data?.name.split(' ')[0]} loading={wallet.isLoading} />
        <TopUpCard />
      </div>

      <Card className="mt-6">
        <CardHeader
          icon={<History className="size-4" />}
          title="Ledger entries"
          description="Double-entry: a hold moves money from Available to Held; a charge takes it from Held."
          actions={
            <div className="flex items-center gap-1">
              <Button
                variant="ghost"
                size="sm"
                aria-label="Newer"
                disabled={page === 0}
                onClick={() => setPage((p) => Math.max(0, p - 1))}
                icon={<ChevronLeft className="size-4" />}
              />
              <span className="tabular w-14 text-center text-xs text-zinc-500">Page {page + 1}</span>
              <Button
                variant="ghost"
                size="sm"
                aria-label="Older"
                disabled={(entries.data?.length ?? 0) < pageSize}
                onClick={() => setPage((p) => p + 1)}
                icon={<ChevronRight className="size-4" />}
              />
            </div>
          }
        />
        <LedgerTable entries={entries.data} loading={entries.isLoading} />
      </Card>
    </>
  );
}

const quickAmounts = [100, 250, 500, 1000];

/** Card top-up of your own wallet (US-1.05): simulated card, no fee, needs an Idempotency-Key. */
export function TopUpCard() {
  const queryClient = useQueryClient();
  const [amount, setAmount] = useState('500');
  const [key, setKey] = useState(newIdempotencyKey);

  const topUp = useMutation({
    mutationFn: () => api.cardTopUp(Number(amount), key),
    onSuccess: (receipt) => {
      toast.success(`Added ${formatMoney(receipt.amount)}`, {
        description: `Available now: ${formatMoney(receipt.availableAfter)} · ${receipt.reference}`,
      });
      setKey(newIdempotencyKey()); // the next top-up is a new action
      void queryClient.invalidateQueries({ queryKey: ['wallet'] });
      void queryClient.invalidateQueries({ queryKey: ['entries'] });
    },
    onError: toastError,
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    topUp.mutate();
  };

  return (
    <Card>
      <CardHeader icon={<CreditCard className="size-4" />} title="Top up by card" description="Simulated card. No fee." />
      <form onSubmit={submit} className="space-y-4 p-5">
        <div className="relative h-28 overflow-hidden rounded-xl bg-linear-to-br from-zinc-800 to-zinc-950 p-4 text-white shadow-lg">
          <div className="absolute -top-10 -right-10 size-32 rounded-full bg-brand-500/30 blur-2xl" />
          <div className="relative flex h-full flex-col justify-between">
            <div className="flex items-center justify-between text-xs text-white/60">
              <span>Test card</span>
              <span className="font-semibold tracking-widest text-white/80">VISA</span>
            </div>
            <p className="font-mono text-lg tracking-[0.2em]">•••• •••• •••• 4242</p>
          </div>
        </div>

        <Input
          label="Amount"
          type="number"
          inputMode="decimal"
          step="0.01"
          min="0"
          prefix="EGP"
          value={amount}
          onChange={(event) => setAmount(event.target.value)}
        />
        <div className="grid grid-cols-4 gap-2">
          {quickAmounts.map((value) => (
            <button
              key={value}
              type="button"
              onClick={() => setAmount(String(value))}
              className={cn(
                'rounded-lg py-1.5 text-xs font-medium ring-1 transition ring-inset',
                Number(amount) === value
                  ? 'bg-brand-50 text-brand-700 ring-brand-300 dark:bg-brand-500/10 dark:text-brand-200 dark:ring-brand-500/40'
                  : 'text-zinc-600 ring-zinc-200 hover:bg-zinc-50 dark:text-zinc-300 dark:ring-zinc-700 dark:hover:bg-zinc-800',
              )}
            >
              {value}
            </button>
          ))}
        </div>
        <Button type="submit" className="w-full" loading={topUp.isPending} icon={<Plus className="size-4" />}>
          Top up {amount && !Number.isNaN(Number(amount)) ? formatMoney(Number(amount)) : ''}
        </Button>
      </form>
    </Card>
  );
}
