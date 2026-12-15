import type { ReactNode } from 'react';
import { CircleCheck, Droplets, ShieldCheck, Smartphone, Zap } from 'lucide-react';
import { Logo } from '../components/Logo';

/** Split screen for login and registration: brand panel on the left, the form on the right. */
export function AuthLayout({ children }: { children: ReactNode }) {
  return (
    <div className="grid min-h-dvh lg:grid-cols-[1.1fr_1fr]">
      <div className="relative hidden overflow-hidden bg-brand-950 p-12 text-white lg:flex lg:flex-col">
        <div className="pointer-events-none absolute -top-40 -left-24 size-[32rem] rounded-full bg-brand-600/50 blur-3xl" />
        <div className="pointer-events-none absolute -right-32 -bottom-40 size-[30rem] rounded-full bg-fuchsia-500/25 blur-3xl" />
        <div className="pointer-events-none absolute inset-0 bg-[radial-gradient(circle_at_1px_1px,rgba(255,255,255,0.07)_1px,transparent_0)] [background-size:24px_24px]" />

        <div className="relative">
          <Logo light />
        </div>

        <div className="relative my-auto max-w-lg">
          <h1 className="text-4xl leading-tight font-semibold tracking-tight xl:text-5xl">
            Every bill,
            <br />
            <span className="bg-linear-to-r from-brand-200 via-fuchsia-200 to-teal-200 bg-clip-text text-transparent">
              one wallet.
            </span>
          </h1>
          <p className="mt-5 text-lg text-white/70">
            Pay electricity, water and mobile top-ups in seconds. If a biller is slow, PayLink keeps your money safe and
            tells you the result.
          </p>

          <div className="mt-10 space-y-3">
            <Feature icon={<Zap className="size-4" />} title="ElectroCo" text="Electricity bills, amount from the biller" />
            <Feature icon={<Droplets className="size-4" />} title="AquaCo" text="Water bills over the legacy XML gateway" />
            <Feature icon={<Smartphone className="size-4" />} title="TopUpNet" text="Mobile top-ups with signed callbacks" />
          </div>
        </div>

        <div className="relative flex items-center gap-6 text-sm text-white/60">
          <span className="flex items-center gap-2">
            <ShieldCheck className="size-4" /> Double-entry ledger
          </span>
          <span className="flex items-center gap-2">
            <CircleCheck className="size-4" /> Pay once, even if you click twice
          </span>
        </div>
      </div>

      <div className="flex items-center justify-center px-6 py-12">
        <div className="w-full max-w-sm animate-fade-in">
          <div className="mb-10 lg:hidden">
            <Logo />
          </div>
          {children}
        </div>
      </div>
    </div>
  );
}

function Feature({ icon, title, text }: { icon: ReactNode; title: string; text: string }) {
  return (
    <div className="flex items-center gap-4 rounded-2xl bg-white/5 px-4 py-3 ring-1 ring-white/10 backdrop-blur">
      <span className="flex size-9 items-center justify-center rounded-xl bg-white/10">{icon}</span>
      <div>
        <p className="font-medium">{title}</p>
        <p className="text-sm text-white/60">{text}</p>
      </div>
    </div>
  );
}
