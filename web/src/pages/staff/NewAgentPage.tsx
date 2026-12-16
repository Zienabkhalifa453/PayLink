import { useState, type FormEvent } from 'react';
import { Link } from 'react-router';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { CircleCheck, KeyRound, Phone, Store, User, UserPlus } from 'lucide-react';
import { toastError } from '../../components/payment-bits';
import { Alert, Button, Card, CardHeader, CopyText, Input, PageHeader } from '../../components/ui';
import { api } from '../../lib/api';
import type { UserProfile } from '../../lib/types';

/** FR-17: only an admin opens agent accounts. */
export function NewAgentPage() {
  const queryClient = useQueryClient();
  const [form, setForm] = useState({ name: '', phone: '', password: '', shopName: '' });
  const [created, setCreated] = useState<UserProfile>();

  const create = useMutation({
    mutationFn: () => api.createAgent({ ...form, name: form.name.trim(), phone: form.phone.trim(), shopName: form.shopName.trim() }),
    onSuccess: (agent) => {
      setCreated(agent);
      setForm({ name: '', phone: '', password: '', shopName: '' });
      void queryClient.invalidateQueries({ queryKey: ['audit'] });
    },
    onError: toastError,
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    create.mutate();
  };

  const set = (key: keyof typeof form) => (event: { target: { value: string } }) =>
    setForm((current) => ({ ...current, [key]: event.target.value }));

  return (
    <>
      <PageHeader title="New agent" description="Agents take cash at their shop and top up customer wallets." />
      <div className="grid gap-6 lg:grid-cols-[1fr_22rem]">
        <Card>
          <CardHeader icon={<UserPlus className="size-4" />} title="Agent details" />
          <form onSubmit={submit} className="grid gap-4 p-5 sm:grid-cols-2">
            <Input label="Full name" prefix={<User className="size-4" />} value={form.name} onChange={set('name')} required />
            <Input label="Shop name" prefix={<Store className="size-4" />} value={form.shopName} onChange={set('shopName')} required />
            <Input
              label="Phone number"
              placeholder="01112345678"
              inputMode="tel"
              prefix={<Phone className="size-4" />}
              value={form.phone}
              onChange={set('phone')}
              required
            />
            <Input
              label="Password"
              type="password"
              autoComplete="new-password"
              prefix={<KeyRound className="size-4" />}
              value={form.password}
              onChange={set('password')}
              hint="At least 8 characters. Give it to the agent."
              required
            />
            <div className="sm:col-span-2">
              <Button type="submit" loading={create.isPending} icon={<UserPlus className="size-4" />}>
                Open agent account
              </Button>
            </div>
          </form>
        </Card>

        {created ? (
          <Card className="h-fit p-5">
            <div className="flex items-center gap-2 font-semibold text-emerald-600 dark:text-emerald-400">
              <CircleCheck className="size-5" /> Agent account opened
            </div>
            <p className="mt-3 font-medium">{created.name}</p>
            <p className="text-sm text-zinc-500">
              {created.shopName} · <span className="font-mono">{created.phone}</span>
            </p>
            <CopyText value={created.id} className="mt-2" />
            <p className="mt-4 text-sm text-zinc-500 dark:text-zinc-400">
              The opening is in the{' '}
              <Link to="/staff/audit" className="text-brand-600 underline dark:text-brand-300">
                audit trail
              </Link>
              . Log out and log in with the agent's phone to try cash top-ups.
            </p>
          </Card>
        ) : (
          <Alert tone="info" className="h-fit" title="Testing tip">
            An agent needs float before cash top-ups: log in as the agent, top up by card, then credit a customer.
          </Alert>
        )}
      </div>
    </>
  );
}
