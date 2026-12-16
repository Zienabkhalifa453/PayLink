import { useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router';
import { useMutation } from '@tanstack/react-query';
import { ArrowRight, KeyRound, Phone, User } from 'lucide-react';
import { toast } from 'sonner';
import { toastError } from '../components/payment-bits';
import { Button, Input } from '../components/ui';
import { api } from '../lib/api';
import { sessionStore } from '../lib/session';
import { AuthLayout } from './AuthLayout';

const egyptianMobile = /^01[0125][0-9]{8}$/;

export function RegisterPage() {
  const navigate = useNavigate();
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [password, setPassword] = useState('');
  const [touched, setTouched] = useState(false);

  const phoneError = touched && phone && !egyptianMobile.test(phone) ? 'An Egyptian mobile number, like 01012345678.' : undefined;
  const passwordError = touched && password && password.length < 8 ? 'At least 8 characters.' : undefined;

  const register = useMutation({
    mutationFn: async () => {
      await api.register(name.trim(), phone.trim(), password);
      return api.login(phone.trim(), password);
    },
    onSuccess: (session) => {
      sessionStore.set(session);
      toast.success('Welcome to PayLink', { description: 'Your wallet is ready. Top it up to pay your first bill.' });
      navigate('/', { replace: true });
    },
    onError: toastError,
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (!egyptianMobile.test(phone) || password.length < 8) return;
    register.mutate();
  };

  return (
    <AuthLayout>
      <h2 className="text-2xl font-semibold tracking-tight">Create your account</h2>
      <p className="mt-1.5 text-sm text-zinc-500 dark:text-zinc-400">
        You get a BASIC customer account and an empty wallet.
      </p>

      <form onSubmit={submit} className="mt-8 space-y-4" noValidate>
        <Input
          label="Full name"
          placeholder="Mona Hassan"
          autoComplete="name"
          prefix={<User className="size-4" />}
          value={name}
          onChange={(event) => setName(event.target.value)}
          required
        />
        <Input
          label="Phone number"
          placeholder="01012345678"
          inputMode="tel"
          autoComplete="tel"
          prefix={<Phone className="size-4" />}
          value={phone}
          onChange={(event) => setPhone(event.target.value)}
          error={phoneError}
          hint="Your login. 11 digits starting with 010, 011, 012 or 015."
          required
        />
        <Input
          label="Password"
          type="password"
          autoComplete="new-password"
          prefix={<KeyRound className="size-4" />}
          value={password}
          onChange={(event) => setPassword(event.target.value)}
          error={passwordError}
          hint="At least 8 characters."
          required
        />
        <Button type="submit" size="lg" className="w-full" loading={register.isPending}>
          Create account <ArrowRight className="size-4" />
        </Button>
      </form>

      <p className="mt-6 text-center text-sm text-zinc-500 dark:text-zinc-400">
        Already registered?{' '}
        <Link to="/login" className="font-medium text-brand-600 hover:underline dark:text-brand-300">
          Log in
        </Link>
      </p>
    </AuthLayout>
  );
}
