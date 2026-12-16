import { useState, type FormEvent } from 'react';
import { Link, useLocation, useNavigate } from 'react-router';
import { useMutation } from '@tanstack/react-query';
import { ArrowRight, KeyRound, Phone, ShieldCheck, UserCog } from 'lucide-react';
import { toastError } from '../components/payment-bits';
import { Button, Input } from '../components/ui';
import { api } from '../lib/api';
import { sessionStore } from '../lib/session';
import { AuthLayout } from './AuthLayout';

// The users that appsettings.Development.json seeds. Only shown by the dev server.
const demoAccounts = [
  { label: 'Admin', phone: '01000000001', password: 'Admin#2026', icon: <ShieldCheck className="size-4" /> },
  { label: 'Support', phone: '01000000002', password: 'Support#2026', icon: <UserCog className="size-4" /> },
];

export function LoginPage() {
  const navigate = useNavigate();
  const location = useLocation();
  const [phone, setPhone] = useState('');
  const [password, setPassword] = useState('');

  const login = useMutation({
    mutationFn: () => api.login(phone.trim(), password),
    onSuccess: (session) => {
      sessionStore.set(session);
      const from = (location.state as { from?: string } | null)?.from;
      navigate(from && from !== '/login' ? from : '/', { replace: true });
    },
    onError: toastError,
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    login.mutate();
  };

  return (
    <AuthLayout>
      <h2 className="text-2xl font-semibold tracking-tight">Welcome back</h2>
      <p className="mt-1.5 text-sm text-zinc-500 dark:text-zinc-400">Log in with your phone number and password.</p>

      <form onSubmit={submit} className="mt-8 space-y-4">
        <Input
          label="Phone number"
          placeholder="01012345678"
          inputMode="tel"
          autoComplete="username"
          prefix={<Phone className="size-4" />}
          value={phone}
          onChange={(event) => setPhone(event.target.value)}
          required
        />
        <Input
          label="Password"
          type="password"
          autoComplete="current-password"
          prefix={<KeyRound className="size-4" />}
          value={password}
          onChange={(event) => setPassword(event.target.value)}
          required
        />
        <Button type="submit" size="lg" className="w-full" loading={login.isPending}>
          Log in <ArrowRight className="size-4" />
        </Button>
      </form>

      <p className="mt-6 text-center text-sm text-zinc-500 dark:text-zinc-400">
        New to PayLink?{' '}
        <Link to="/register" className="font-medium text-brand-600 hover:underline dark:text-brand-300">
          Create a customer account
        </Link>
      </p>

      {import.meta.env.DEV && (
        <div className="mt-10 rounded-2xl border border-dashed border-zinc-300 p-4 dark:border-zinc-700">
          <p className="text-xs font-medium tracking-wide text-zinc-500 uppercase">Demo staff (development seed)</p>
          <div className="mt-3 grid grid-cols-2 gap-2">
            {demoAccounts.map((account) => (
              <Button
                key={account.label}
                variant="secondary"
                size="sm"
                icon={account.icon}
                onClick={() => {
                  setPhone(account.phone);
                  setPassword(account.password);
                }}
              >
                {account.label}
              </Button>
            ))}
          </div>
          <p className="mt-3 text-xs text-zinc-500">
            Customers register themselves. Agents are opened by an admin under <em>New agent</em>.
          </p>
        </div>
      )}
    </AuthLayout>
  );
}
