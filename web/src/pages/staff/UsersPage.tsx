import { useState, type FormEvent } from 'react';
import { useSearchParams } from 'react-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Ban, BadgeCheck, History, Scale, ScrollText, Search, ShieldOff, UserRoundSearch } from 'lucide-react';
import { toast } from 'sonner';
import { toastError } from '../../components/payment-bits';
import { ReasonDialog } from '../../components/ReasonDialog';
import {
  Alert,
  Badge,
  Button,
  Card,
  CardHeader,
  CopyText,
  DetailRow,
  EmptyState,
  Input,
  PageHeader,
  Skeleton,
} from '../../components/ui';
import { LedgerTable, WalletCard } from '../../components/wallet-bits';
import { ApiError, api, newIdempotencyKey } from '../../lib/api';
import { formatDateTime, formatMoney } from '../../lib/format';
import { useEntries, useWallet } from '../../lib/queries';
import { useSession } from '../../lib/session';
import type { UserProfile } from '../../lib/types';

export function UsersPage() {
  const [params, setParams] = useSearchParams();
  const phone = params.get('phone') ?? '';
  const [input, setInput] = useState(phone);

  const user = useQuery({
    queryKey: ['user', phone],
    queryFn: () => api.findUser(phone),
    enabled: !!phone,
    retry: false,
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    setParams(input.trim() ? { phone: input.trim() } : {});
  };

  return (
    <>
      <PageHeader title="Customers" description="Find an account by phone number, then help the customer." />

      <Card className="mb-6">
        <form onSubmit={submit} className="flex flex-wrap items-end gap-3 p-5">
          <Input
            label="Phone number"
            placeholder="01012345678"
            inputMode="tel"
            value={input}
            onChange={(event) => setInput(event.target.value)}
            prefix={<Search className="size-4" />}
            className="min-w-64 flex-1"
          />
          <Button type="submit" loading={user.isFetching}>
            Find
          </Button>
        </form>
      </Card>

      {!phone && (
        <Card>
          <EmptyState icon={<UserRoundSearch className="size-6" />} title="Search for an account">
            Customers, agents and staff can all be found by their phone number.
          </EmptyState>
        </Card>
      )}

      {phone && user.isLoading && <Skeleton className="h-72 rounded-2xl" />}

      {phone && user.isError && (
        <Card>
          <EmptyState icon={<UserRoundSearch className="size-6" />} title="No account found">
            {user.error instanceof ApiError ? `${user.error.code}: ${user.error.message}` : 'Try another number.'}
          </EmptyState>
        </Card>
      )}

      {user.data && <Account user={user.data} />}
    </>
  );
}

type Action = 'block' | 'unblock' | 'verify' | null;

function Account({ user }: { user: UserProfile }) {
  const session = useSession();
  const queryClient = useQueryClient();
  const [action, setAction] = useState<Action>(null);
  const [adjusting, setAdjusting] = useState(false);
  const hasWallet = user.role === 'CUSTOMER' || user.role === 'AGENT';
  const wallet = useWallet(hasWallet ? user.id : undefined);
  const entries = useEntries(hasWallet ? user.id : undefined, 0, 10);
  const audit = useQuery({ queryKey: ['audit', user.id], queryFn: () => api.audit(user.id, 20) });
  const admin = session?.role === 'ADMIN';

  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ['user'] });
    void queryClient.invalidateQueries({ queryKey: ['audit'] });
    void queryClient.invalidateQueries({ queryKey: ['wallet', user.id] });
    void queryClient.invalidateQueries({ queryKey: ['entries', user.id] });
  };

  const act = useMutation({
    mutationFn: ({ kind, reason }: { kind: Exclude<Action, null>; reason: string }) =>
      kind === 'block' ? api.block(user.id, reason) : kind === 'unblock' ? api.unblock(user.id, reason) : api.verify(user.id, reason),
    onSuccess: (_, { kind }) => {
      toast.success(kind === 'block' ? 'Account blocked' : kind === 'unblock' ? 'Block lifted' : 'Customer verified');
      setAction(null);
      refresh();
    },
    onError: toastError,
  });

  const initials = user.name
    .split(' ')
    .map((p) => p[0])
    .join('')
    .slice(0, 2)
    .toUpperCase();

  return (
    <div className="grid gap-6 lg:grid-cols-[22rem_1fr]">
      <div className="space-y-6">
        <Card>
          <div className="flex flex-col items-center px-5 pt-6 pb-4 text-center">
            <span className="flex size-16 items-center justify-center rounded-full bg-linear-to-br from-brand-500 to-fuchsia-500 text-xl font-semibold text-white">
              {initials}
            </span>
            <p className="mt-3 text-lg font-semibold">{user.name}</p>
            <p className="font-mono text-sm text-zinc-500">{user.phone}</p>
            <div className="mt-3 flex flex-wrap justify-center gap-1.5">
              <Badge tone="brand">{user.role}</Badge>
              {user.verificationLevel && (
                <Badge tone={user.verificationLevel === 'Verified' ? 'success' : 'neutral'}>{user.verificationLevel}</Badge>
              )}
              {user.blocked ? <Badge tone="danger">Blocked</Badge> : <Badge tone="success">Active</Badge>}
              {user.role === 'CUSTOMER' && <VelocityBadge customerId={user.id} />}
            </div>
          </div>
          <dl className="divide-y divide-zinc-100 border-t border-zinc-100 px-5 dark:divide-zinc-800 dark:border-zinc-800">
            <DetailRow label="User id">
              <CopyText value={user.id} />
            </DetailRow>
            {user.shopName && <DetailRow label="Shop">{user.shopName}</DetailRow>}
            <DetailRow label="Registered">{formatDateTime(user.createdAt)}</DetailRow>
          </dl>
          <div className="grid gap-2 border-t border-zinc-100 p-4 dark:border-zinc-800">
            {hasWallet &&
              (user.blocked ? (
                <Button variant="secondary" icon={<ShieldOff className="size-4" />} onClick={() => setAction('unblock')}>
                  Lift the block
                </Button>
              ) : (
                <Button variant="danger" icon={<Ban className="size-4" />} onClick={() => setAction('block')}>
                  Block account
                </Button>
              ))}
            {admin && user.role === 'CUSTOMER' && user.verificationLevel === 'Basic' && (
              <Button variant="success" icon={<BadgeCheck className="size-4" />} onClick={() => setAction('verify')}>
                Verify customer
              </Button>
            )}
            {hasWallet && (
              <Button variant="secondary" icon={<Scale className="size-4" />} onClick={() => setAdjusting(true)}>
                Adjust wallet
              </Button>
            )}
            {!hasWallet && <p className="text-center text-sm text-zinc-500">Staff accounts have no wallet.</p>}
          </div>
        </Card>
      </div>

      <div className="min-w-0 space-y-6">
        {hasWallet && <WalletCard wallet={wallet.data} owner={user.name.split(' ')[0]} loading={wallet.isLoading} />}
        {hasWallet && (
          <Card>
            <CardHeader icon={<History className="size-4" />} title="Latest ledger entries" />
            <LedgerTable entries={entries.data} loading={entries.isLoading} />
          </Card>
        )}
        <Card>
          <CardHeader icon={<ScrollText className="size-4" />} title="Audit records about this account" />
          {audit.data?.length ? (
            <ul className="divide-y divide-zinc-100 dark:divide-zinc-800">
              {audit.data.map((line) => (
                <li key={line.id} className="flex items-center gap-4 px-5 py-3 text-sm">
                  <Badge tone="brand">{line.action}</Badge>
                  <span className="min-w-0 flex-1 truncate">{line.reason}</span>
                  <span className="text-xs whitespace-nowrap text-zinc-500">{formatDateTime(line.at)}</span>
                </li>
              ))}
            </ul>
          ) : (
            <EmptyState icon={<ScrollText className="size-6" />} title="Nothing audited yet" />
          )}
        </Card>
      </div>

      <ReasonDialog
        open={action !== null}
        title={action === 'block' ? `Block ${user.name}?` : action === 'unblock' ? `Lift the block on ${user.name}?` : `Verify ${user.name}?`}
        description={
          action === 'block'
            ? 'No new payments or top-ups until the block is lifted. Payments in progress continue.'
            : action === 'verify'
              ? 'VERIFIED customers get the higher daily limit.'
              : 'The customer can pay and top up again.'
        }
        confirmLabel={action === 'block' ? 'Block' : action === 'unblock' ? 'Lift block' : 'Verify'}
        danger={action === 'block'}
        loading={act.isPending}
        onClose={() => setAction(null)}
        onConfirm={(reason) => action && act.mutate({ kind: action, reason })}
      />

      <AdjustDialog user={user} open={adjusting} onClose={() => setAdjusting(false)} onDone={refresh} />
    </div>
  );
}

function AdjustDialog({
  user,
  open,
  onClose,
  onDone,
}: {
  user: UserProfile;
  open: boolean;
  onClose: () => void;
  onDone: () => void;
}) {
  const [amount, setAmount] = useState('');
  const [key, setKey] = useState(newIdempotencyKey);

  const adjust = useMutation({
    mutationFn: (reason: string) => api.adjust(user.id, Number(amount), reason, key),
    onSuccess: (receipt) => {
      toast.success(`Adjusted by ${formatMoney(receipt.amount)}`, {
        description: `Available now: ${formatMoney(receipt.availableAfter)} · ${receipt.reference}`,
      });
      setKey(newIdempotencyKey());
      setAmount('');
      onDone();
      onClose();
    },
    onError: toastError,
  });

  return (
    <ReasonDialog
      open={open}
      title={`Adjust ${user.name}'s wallet`}
      description="Writes an ADJUSTMENT ledger entry. Positive adds money, negative takes it away."
      confirmLabel="Adjust"
      loading={adjust.isPending}
      onClose={onClose}
      onConfirm={(reason) => adjust.mutate(reason)}
    >
      <Input
        label="Amount"
        type="number"
        step="0.01"
        prefix="EGP"
        placeholder="e.g. 25 or -25"
        value={amount}
        onChange={(event) => setAmount(event.target.value)}
      />
      <Alert tone="neutral">Corrections never edit old entries: the ledger is append-only.</Alert>
    </ReasonDialog>
  );
}

/** US-6.02: the automatic VELOCITY block is separate from support's MANUAL block, and lifting one keeps the other. */
function VelocityBadge({ customerId }: { customerId: string }) {
  const block = useQuery({
    queryKey: ['velocity-block', customerId],
    queryFn: () => api.velocityBlock(customerId),
    refetchInterval: 15_000,
  });
  if (!block.data?.blocked || !block.data.blockedUntil) return null;
  return <Badge tone="warning">Velocity block until {formatDateTime(block.data.blockedUntil)}</Badge>;
}
