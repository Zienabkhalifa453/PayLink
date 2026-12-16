import { useState, type FormEvent } from 'react';
import { Link } from 'react-router';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Banknote, HandCoins, Info, Phone, ReceiptText } from 'lucide-react';
import { toast } from 'sonner';
import { toastError } from '../components/payment-bits';
import { Alert, Button, Card, CardHeader, CopyText, EmptyState, Input, PageHeader } from '../components/ui';
import { WalletCard } from '../components/wallet-bits';
import { api, newIdempotencyKey } from '../lib/api';
import { formatMoney, formatTime } from '../lib/format';
import { useProfile, useWallet } from '../lib/queries';
import { useSession } from '../lib/session';
import type { TopUpReceipt } from '../lib/types';

interface Done extends TopUpReceipt {
  customerPhone: string;
}

/** US-1.06: the agent takes cash at the counter and moves the same amount from their float to the customer. */
export function AgentPage() {
  const session = useSession();
  const profile = useProfile();
  const wallet = useWallet(session?.userId);
  const queryClient = useQueryClient();
  const [phone, setPhone] = useState('');
  const [amount, setAmount] = useState('');
  const [key, setKey] = useState(newIdempotencyKey);
  const [done, setDone] = useState<Done[]>([]);

  const topUp = useMutation({
    mutationFn: () => api.agentTopUp(phone.trim(), Number(amount), key),
    onSuccess: (receipt) => {
      setDone((list) => [{ ...receipt, customerPhone: phone.trim() }, ...list]);
      toast.success(`${formatMoney(receipt.amount)} added to ${phone.trim()}`, { description: receipt.reference });
      setKey(newIdempotencyKey());
      setAmount('');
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
    <>
      <PageHeader
        title="Cash top-up"
        description={profile.data?.shopName ? `Counter at ${profile.data.shopName}` : 'Take cash, credit a customer wallet.'}
      />

      <div className="grid gap-6 lg:grid-cols-2">
        <div className="space-y-4">
          <WalletCard wallet={wallet.data} owner="Your float" loading={wallet.isLoading} />
          <Alert tone="info" icon={<Info className="size-4" />}>
            Cash top-ups are paid from your float. Low on float?{' '}
            <Link to="/wallet" className="font-medium underline">
              Top up your own wallet by card
            </Link>
            .
          </Alert>
        </div>

        <Card>
          <CardHeader icon={<HandCoins className="size-4" />} title="Credit a customer" description="The customer must be registered." />
          <form onSubmit={submit} className="space-y-4 p-5">
            <Input
              label="Customer phone"
              placeholder="01012345678"
              inputMode="tel"
              prefix={<Phone className="size-4" />}
              value={phone}
              onChange={(event) => setPhone(event.target.value)}
              required
            />
            <Input
              label="Cash received"
              type="number"
              inputMode="decimal"
              step="0.01"
              prefix="EGP"
              value={amount}
              onChange={(event) => setAmount(event.target.value)}
              required
            />
            <Button type="submit" size="lg" className="w-full" loading={topUp.isPending} icon={<Banknote className="size-4" />}>
              Credit {amount ? formatMoney(Number(amount)) : 'wallet'}
            </Button>
          </form>
        </Card>
      </div>

      <Card className="mt-6">
        <CardHeader title="This session" description="Top-ups you made since opening this page." />
        {done.length === 0 ? (
          <EmptyState icon={<ReceiptText className="size-6" />} title="No top-ups yet" />
        ) : (
          <ul className="divide-y divide-zinc-100 dark:divide-zinc-800">
            {done.map((receipt) => (
              <li key={receipt.topUpId} className="flex items-center gap-4 px-5 py-3 text-sm">
                <span className="tabular w-20 text-zinc-500">{formatTime(receipt.createdAt)}</span>
                <span className="flex-1 font-mono">{receipt.customerPhone}</span>
                <CopyText value={receipt.reference} />
                <span className="tabular w-28 text-right font-semibold text-emerald-600 dark:text-emerald-400">
                  +{formatMoney(receipt.amount)}
                </span>
              </li>
            ))}
          </ul>
        )}
      </Card>
    </>
  );
}
