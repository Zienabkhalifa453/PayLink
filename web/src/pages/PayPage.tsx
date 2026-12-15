import { useEffect, useMemo, useState, type FormEvent } from 'react';
import { Link, useSearchParams } from 'react-router';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import {
  ArrowLeft,
  ArrowRight,
  CircleCheck,
  CircleX,
  Clock,
  ExternalLink,
  FlaskConical,
  Hourglass,
  KeyRound,
  Receipt,
  RefreshCw,
  Repeat,
  TriangleAlert,
  Wallet,
} from 'lucide-react';
import { toast } from 'sonner';
import { CategoryIcon, PaymentTimeline, StatusBadge, toastError } from '../components/payment-bits';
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
  cn,
} from '../components/ui';
import { api, newIdempotencyKey, type PayOutcome } from '../lib/api';
import { formatAmount, formatDuration, formatMoney } from '../lib/format';
import { isFinal, useNow, usePayment } from '../lib/payments';
import { useBillers, useWallet } from '../lib/queries';
import { rememberPayment } from '../lib/recent';
import { scenariosByBiller, type Scenario } from '../lib/scenarios';
import { useSession } from '../lib/session';
import type { QuoteView, ServiceView } from '../lib/types';

type Step =
  | { name: 'choose' }
  | { name: 'details'; service: ServiceView }
  | { name: 'review'; service: ServiceView; quote: QuoteView; key: string }
  | { name: 'result'; service: ServiceView; quote: QuoteView; key: string; outcome: PayOutcome };

const steps = ['Biller', 'Details', 'Review', 'Result'] as const;
const stepIndex = { choose: 0, details: 1, review: 2, result: 3 } as const;

export function PayPage() {
  const billers = useBillers();
  const [params, setParams] = useSearchParams();
  const [step, setStep] = useState<Step>({ name: 'choose' });

  const services = useMemo(
    () => (billers.data ?? []).filter((b) => b.enabled).flatMap((b) => b.services.filter((s) => s.enabled)),
    [billers.data],
  );

  // /pay?service=<id>&value=<number>&amount=<n> opens the form already filled (from Test scenarios).
  const preset = { serviceId: params.get('service'), value: params.get('value'), amount: params.get('amount') };
  useEffect(() => {
    if (!preset.serviceId || step.name !== 'choose') return;
    const service = services.find((s) => s.id === preset.serviceId);
    if (service) setStep({ name: 'details', service });
  }, [preset.serviceId, services, step.name]);

  const restart = () => {
    setParams({});
    setStep({ name: 'choose' });
  };

  return (
    <>
      <PageHeader title="Pay a bill" description="Quote first, then pay from your wallet. The price is fixed for 15 minutes." />
      <Stepper current={stepIndex[step.name]} />

      {step.name === 'choose' && (
        <ChooseService
          loading={billers.isLoading}
          services={services}
          onChoose={(service) => setStep({ name: 'details', service })}
        />
      )}

      {step.name === 'details' && (
        <DetailsForm
          key={step.service.id + (preset.value ?? '')}
          service={step.service}
          initialValue={preset.value ?? ''}
          initialAmount={preset.amount ?? ''}
          onBack={restart}
          onQuote={(quote) => setStep({ name: 'review', service: step.service, quote, key: newIdempotencyKey() })}
        />
      )}

      {step.name === 'review' && (
        <Review
          step={step}
          onBack={() => setStep({ name: 'details', service: step.service })}
          onPaid={(outcome) => setStep({ ...step, name: 'result', outcome })}
        />
      )}

      {step.name === 'result' && <Result step={step} onRestart={restart} />}
    </>
  );
}

function Stepper({ current }: { current: number }) {
  return (
    <ol className="mb-8 flex items-center gap-2">
      {steps.map((label, index) => (
        <li key={label} className="flex flex-1 items-center gap-2">
          <span
            className={cn(
              'flex size-7 shrink-0 items-center justify-center rounded-full text-xs font-semibold transition-colors',
              index < current && 'bg-brand-600 text-white',
              index === current && 'bg-brand-600 text-white ring-4 ring-brand-500/20',
              index > current && 'bg-zinc-200 text-zinc-500 dark:bg-zinc-800 dark:text-zinc-400',
            )}
          >
            {index < current ? <CircleCheck className="size-4" /> : index + 1}
          </span>
          <span
            className={cn(
              'hidden text-sm font-medium sm:block',
              index <= current ? 'text-zinc-900 dark:text-zinc-100' : 'text-zinc-400',
            )}
          >
            {label}
          </span>
          {index < steps.length - 1 && (
            <span className={cn('h-px flex-1', index < current ? 'bg-brand-500' : 'bg-zinc-200 dark:bg-zinc-800')} />
          )}
        </li>
      ))}
    </ol>
  );
}

// --- Step 1 ----------------------------------------------------------------------------------

function ChooseService({
  loading,
  services,
  onChoose,
}: {
  loading: boolean;
  services: ServiceView[];
  onChoose: (service: ServiceView) => void;
}) {
  if (loading) {
    return (
      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
        {[0, 1, 2].map((i) => (
          <Skeleton key={i} className="h-40 rounded-2xl" />
        ))}
      </div>
    );
  }

  if (services.length === 0) {
    return (
      <Card>
        <EmptyState icon={<Receipt className="size-6" />} title="No billers available">
          An admin can enable billers in the catalog.
        </EmptyState>
      </Card>
    );
  }

  return (
    <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
      {services.map((service) => (
        <button
          key={service.id}
          type="button"
          onClick={() => onChoose(service)}
          className="group relative overflow-hidden rounded-2xl border border-zinc-200/80 bg-white p-5 text-left shadow-sm transition hover:-translate-y-0.5 hover:border-brand-300 hover:shadow-lg hover:shadow-brand-500/10 dark:border-zinc-800 dark:bg-zinc-900 dark:hover:border-brand-500/50"
        >
          <div className="flex items-start justify-between">
            <CategoryIcon category={service.category} size="lg" />
            <ArrowRight className="size-5 text-zinc-300 transition group-hover:translate-x-1 group-hover:text-brand-500" />
          </div>
          <p className="mt-5 text-lg font-semibold">{service.billerName}</p>
          <p className="text-sm text-zinc-500 dark:text-zinc-400">{service.name}</p>
          <div className="mt-4 flex flex-wrap gap-2">
            <Badge tone="neutral">{service.category}</Badge>
            <Badge tone={service.amountEntry === 'BillerSetsAmount' ? 'info' : 'brand'}>
              {service.amountEntry === 'BillerSetsAmount' ? 'Bill amount from biller' : 'You choose the amount'}
            </Badge>
          </div>
        </button>
      ))}
    </div>
  );
}

// --- Step 2 ----------------------------------------------------------------------------------

function DetailsForm({
  service,
  initialValue,
  initialAmount,
  onBack,
  onQuote,
}: {
  service: ServiceView;
  initialValue: string;
  initialAmount: string;
  onBack: () => void;
  onQuote: (quote: QuoteView) => void;
}) {
  const [values, setValues] = useState<Record<string, string>>(() =>
    Object.fromEntries(service.fields.map((field, index) => [field.key, index === 0 ? initialValue : ''])),
  );
  const [amount, setAmount] = useState(initialAmount);
  const [submitted, setSubmitted] = useState(false);
  const customerAmount = service.amountEntry === 'CustomerEntersAmount';
  const scenarios = scenariosByBiller[service.billerCode.toUpperCase()] ?? [];
  const firstKey = service.fields[0]?.key;

  const fieldErrors = Object.fromEntries(
    service.fields.map((field) => {
      const value = values[field.key] ?? '';
      if (!value) return [field.key, 'Required.'];
      return [field.key, safeTest(field.pattern, value) ? undefined : `Does not match ${field.pattern}`];
    }),
  );
  const amountNumber = Number(amount);
  const amountError = !customerAmount
    ? undefined
    : !amount
      ? 'Required.'
      : Number.isNaN(amountNumber) || amountNumber < service.minAmount || amountNumber > service.maxAmount
        ? `Between ${formatAmount(service.minAmount)} and ${formatAmount(service.maxAmount)}.`
        : undefined;

  const quote = useMutation({
    mutationFn: () => api.quote(service.id, values, customerAmount ? amountNumber : undefined),
    onSuccess: onQuote,
    onError: toastError,
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    setSubmitted(true);
    // Invalid input still goes to the API if you insist: press "Send anyway" to see INVALID_INPUT.
    if (Object.values(fieldErrors).some(Boolean) || amountError) return;
    quote.mutate();
  };

  const applyScenario = (scenario: Scenario) => {
    if (firstKey) setValues((current) => ({ ...current, [firstKey]: scenario.value }));
    if (scenario.amount !== undefined) setAmount(String(scenario.amount));
  };

  const hasErrors = Object.values(fieldErrors).some(Boolean) || !!amountError;

  return (
    <div className="grid gap-6 lg:grid-cols-[1fr_22rem]">
      <Card>
        <div className="flex items-center gap-4 border-b border-zinc-100 px-6 py-5 dark:border-zinc-800">
          <CategoryIcon category={service.category} />
          <div className="min-w-0 flex-1">
            <p className="font-semibold">{service.billerName}</p>
            <p className="text-sm text-zinc-500 dark:text-zinc-400">{service.name}</p>
          </div>
          <Button variant="ghost" size="sm" icon={<ArrowLeft className="size-4" />} onClick={onBack}>
            Change
          </Button>
        </div>

        <form onSubmit={submit} className="space-y-5 p-6" noValidate>
          {service.fields.map((field, index) => (
            <Input
              key={field.key}
              label={field.label}
              value={values[field.key] ?? ''}
              onChange={(event) => setValues((current) => ({ ...current, [field.key]: event.target.value.trim() }))}
              error={submitted ? fieldErrors[field.key] : undefined}
              hint={
                <>
                  Format <code className="rounded bg-zinc-100 px-1 py-0.5 font-mono dark:bg-zinc-800">{field.pattern}</code>
                </>
              }
              className="[&_input]:font-mono [&_input]:tracking-wider"
              autoFocus={index === 0}
            />
          ))}

          {customerAmount && (
            <Input
              label="Amount"
              type="number"
              inputMode="decimal"
              step="0.01"
              prefix="EGP"
              value={amount}
              onChange={(event) => setAmount(event.target.value)}
              error={submitted ? amountError : undefined}
              hint={`Between ${formatMoney(service.minAmount)} and ${formatMoney(service.maxAmount)}.`}
            />
          )}

          {!customerAmount && (
            <Alert tone="info" icon={<Receipt className="size-4" />}>
              {service.billerName} tells PayLink how much you owe. You will see the amount and the fee before paying.
            </Alert>
          )}

          <div className="flex flex-wrap items-center gap-3 pt-2">
            <Button type="submit" size="lg" loading={quote.isPending}>
              Get quote <ArrowRight className="size-4" />
            </Button>
            {submitted && hasErrors && (
              <Button variant="ghost" onClick={() => quote.mutate()} disabled={quote.isPending}>
                Send anyway (see the API's validation)
              </Button>
            )}
          </div>
        </form>
      </Card>

      {scenarios.length > 0 && (
        <Card className="h-fit">
          <CardHeader
            icon={<FlaskConical className="size-4" />}
            title="Try a scenario"
            description="The mock biller reacts to the end of the number."
          />
          <ul className="divide-y divide-zinc-100 dark:divide-zinc-800">
            {scenarios.map((scenario) => {
              const active = firstKey && values[firstKey] === scenario.value;
              return (
                <li key={scenario.value}>
                  <button
                    type="button"
                    onClick={() => applyScenario(scenario)}
                    className={cn(
                      'flex w-full gap-3 px-5 py-3 text-left transition hover:bg-zinc-50 dark:hover:bg-zinc-800/50',
                      active && 'bg-brand-50/60 dark:bg-brand-500/10',
                    )}
                  >
                    <span
                      className={cn(
                        'mt-1.5 size-2 shrink-0 rounded-full',
                        scenario.tone === 'success' && 'bg-emerald-500',
                        scenario.tone === 'warning' && 'bg-amber-500',
                        scenario.tone === 'danger' && 'bg-rose-500',
                        scenario.tone === 'neutral' && 'bg-zinc-400',
                      )}
                    />
                    <span className="min-w-0">
                      <span className="flex items-center gap-2 text-sm font-medium">
                        {scenario.title}
                        <code className="font-mono text-xs text-zinc-400">…{scenario.value.slice(-4)}</code>
                      </span>
                      <span className="mt-0.5 block text-xs text-zinc-500 dark:text-zinc-400">{scenario.outcome}</span>
                    </span>
                  </button>
                </li>
              );
            })}
          </ul>
        </Card>
      )}
    </div>
  );
}

function safeTest(pattern: string, value: string) {
  try {
    return new RegExp(pattern).test(value);
  } catch {
    return true; // Let the API judge a pattern the browser cannot read.
  }
}

// --- Step 3 ----------------------------------------------------------------------------------

function Review({
  step,
  onBack,
  onPaid,
}: {
  step: Extract<Step, { name: 'review' }>;
  onBack: () => void;
  onPaid: (outcome: PayOutcome) => void;
}) {
  const { quote, key, service } = step;
  const session = useSession();
  const queryClient = useQueryClient();
  const wallet = useWallet(session?.userId);
  const now = useNow(250);
  const [startedAt, setStartedAt] = useState<number>();

  const created = useMemo(() => Date.now(), []);
  const expiresAt = new Date(quote.expiresAt).getTime();
  const left = Math.max(0, expiresAt - now);
  const expired = left === 0;
  const lifetime = Math.max(1, expiresAt - created);

  const pay = useMutation({
    mutationFn: () => {
      setStartedAt(Date.now());
      return api.pay(quote.quoteId, key);
    },
    onSuccess: (outcome) => {
      if (session) rememberPayment(session.userId, outcome.payment.paymentId);
      void queryClient.invalidateQueries({ queryKey: ['wallet'] });
      void queryClient.invalidateQueries({ queryKey: ['entries'] });
      onPaid(outcome);
    },
    onError: toastError,
  });

  const available = wallet.data?.available;
  const short = available !== undefined && available < quote.total;
  const waited = startedAt ? (now - startedAt) / 1000 : 0;

  return (
    <div className="grid gap-6 lg:grid-cols-[1fr_22rem]">
      <Card className="overflow-hidden">
        <div className="bg-linear-to-br from-zinc-50 to-white px-6 py-6 dark:from-zinc-900 dark:to-zinc-900/60">
          <div className="flex items-center gap-4">
            <CategoryIcon category={quote.category} size="lg" />
            <div className="min-w-0">
              <p className="text-lg font-semibold">{quote.billerName}</p>
              <p className="text-sm text-zinc-500 dark:text-zinc-400">
                {quote.serviceName} · <span className="font-mono">{quote.accountNumber}</span>
              </p>
            </div>
          </div>
        </div>

        <dl className="divide-y divide-dashed divide-zinc-200 px-6 dark:divide-zinc-800">
          <DetailRow label="Bill amount">{formatMoney(quote.amount, quote.currency)}</DetailRow>
          <DetailRow label="PayLink fee">{formatMoney(quote.fee, quote.currency)}</DetailRow>
          <div className="flex items-center justify-between py-4">
            <dt className="font-medium">Total</dt>
            <dd className="tabular text-3xl font-semibold tracking-tight">{formatMoney(quote.total, quote.currency)}</dd>
          </div>
        </dl>

        <div className="space-y-4 border-t border-zinc-100 px-6 py-5 dark:border-zinc-800">
          {expired ? (
            <Alert tone="danger" icon={<Clock className="size-4" />} title="This quote has expired">
              Prices are only fixed for 15 minutes. Get a new quote. (Paying anyway shows the API's QUOTE_EXPIRED answer.)
            </Alert>
          ) : (
            <div>
              <div className="flex items-center justify-between text-sm">
                <span className="flex items-center gap-1.5 text-zinc-500 dark:text-zinc-400">
                  <Clock className="size-4" /> Quote valid for
                </span>
                <span className="tabular font-medium">{formatCountdown(left)}</span>
              </div>
              <div className="mt-2 h-1.5 overflow-hidden rounded-full bg-zinc-100 dark:bg-zinc-800">
                <div className="h-full rounded-full bg-brand-500 transition-all" style={{ width: `${(left / lifetime) * 100}%` }} />
              </div>
            </div>
          )}

          {short && (
            <Alert tone="warning" icon={<TriangleAlert className="size-4" />} title="Not enough money in your wallet">
              You have {formatMoney(available!)} available.{' '}
              <Link to="/wallet" className="font-medium underline">
                Top up
              </Link>{' '}
              first, or pay anyway to see the API reject it with INSUFFICIENT_FUNDS.
            </Alert>
          )}

          {pay.isPending && (
            <div className="rounded-xl bg-amber-50 p-4 ring-1 ring-amber-200 ring-inset dark:bg-amber-500/10 dark:ring-amber-500/30">
              <div className="flex items-center justify-between text-sm font-medium text-amber-900 dark:text-amber-200">
                <span className="flex items-center gap-2">
                  <Hourglass className="size-4 animate-pulse" /> Waiting for {quote.billerName}…
                </span>
                <span className="tabular">{waited.toFixed(1)} s</span>
              </div>
              <div className="mt-2 h-1.5 overflow-hidden rounded-full bg-amber-200/60 dark:bg-amber-500/20">
                <div
                  className="h-full rounded-full bg-amber-500 transition-all"
                  style={{ width: `${Math.min(100, (waited / 10) * 100)}%` }}
                />
              </div>
              <p className="mt-2 text-xs text-amber-800/80 dark:text-amber-200/70">
                The biller has 10 seconds to answer. After that you get “being processed” and PayLink keeps listening.
              </p>
            </div>
          )}

          <div className="flex flex-wrap gap-3">
            <Button variant="secondary" size="lg" icon={<ArrowLeft className="size-4" />} onClick={onBack} disabled={pay.isPending}>
              Change details
            </Button>
            <Button size="lg" className="flex-1" loading={pay.isPending} onClick={() => pay.mutate()}>
              Pay {formatMoney(quote.total, quote.currency)}
            </Button>
          </div>
        </div>
      </Card>

      <div className="space-y-4">
        <Card className="p-5">
          <div className="flex items-center gap-2 text-sm text-zinc-500 dark:text-zinc-400">
            <Wallet className="size-4" /> Your wallet
          </div>
          <p className="tabular mt-2 text-2xl font-semibold">
            {available === undefined ? '…' : formatMoney(available)}
          </p>
          {available !== undefined && (
            <p className={cn('mt-1 text-sm', short ? 'text-rose-600 dark:text-rose-400' : 'text-zinc-500 dark:text-zinc-400')}>
              After this payment: {formatMoney(available - quote.total)}
            </p>
          )}
        </Card>

        <Card className="p-5">
          <div className="flex items-center gap-2 text-sm font-medium">
            <KeyRound className="size-4 text-brand-500" /> Idempotency-Key
          </div>
          <CopyText value={key} className="mt-2" />
          <p className="mt-2 text-xs text-zinc-500 dark:text-zinc-400">
            Sent with the payment. Clicking twice, or retrying after a timeout, sends the same key, so you can never pay
            this {service.billerName} bill twice.
          </p>
        </Card>
      </div>
    </div>
  );
}

function formatCountdown(ms: number) {
  const total = Math.ceil(ms / 1000);
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, '0')}`;
}

// --- Step 4 ----------------------------------------------------------------------------------

function Result({ step, onRestart }: { step: Extract<Step, { name: 'result' }>; onRestart: () => void }) {
  const { outcome, quote, key } = step;
  const payment = usePayment(outcome.payment.paymentId, outcome.payment);
  const current = payment.data ?? outcome.payment;
  const [replays, setReplays] = useState<{ httpStatus: number; reference: string; at: string }[]>([]);

  const settledLate = outcome.kind === 'processing' && isFinal(current.status);
  useEffect(() => {
    if (!settledLate) return;
    if (current.status === 'Completed') {
      toast.success('The biller confirmed your payment', { description: `Reference ${current.reference}` });
    } else {
      toast.error('The payment did not go through', { description: current.message });
    }
  }, [settledLate, current.status, current.reference, current.message]);

  const replay = useMutation({
    mutationFn: () => api.pay(quote.quoteId, key),
    onSuccess: (again) => {
      setReplays((list) => [{ httpStatus: again.httpStatus, reference: again.payment.reference, at: new Date().toISOString() }, ...list]);
      toast.success(`Same payment returned (HTTP ${again.httpStatus})`, {
        description: `Reference ${again.payment.reference}. No second charge.`,
      });
    },
    onError: toastError,
  });

  const kind = isFinal(current.status) ? (current.status === 'Completed' ? 'completed' : 'failed') : 'processing';
  const first = current.history[0];
  const last = current.history[current.history.length - 1];

  return (
    <div className="grid gap-6 lg:grid-cols-[1fr_22rem]">
      <Card className="overflow-hidden">
        <div
          className={cn(
            'flex flex-col items-center px-6 pt-10 pb-8 text-center',
            kind === 'completed' && 'bg-linear-to-b from-emerald-50 to-transparent dark:from-emerald-500/10',
            kind === 'processing' && 'bg-linear-to-b from-amber-50 to-transparent dark:from-amber-500/10',
            kind === 'failed' && 'bg-linear-to-b from-rose-50 to-transparent dark:from-rose-500/10',
          )}
        >
          <div className="animate-pop">
            {kind === 'completed' && (
              <span className="flex size-20 items-center justify-center rounded-full bg-emerald-500 text-white shadow-xl shadow-emerald-500/30">
                <CircleCheck className="size-10" />
              </span>
            )}
            {kind === 'processing' && (
              <span className="relative flex size-20 items-center justify-center rounded-full bg-amber-500 text-white shadow-xl shadow-amber-500/30">
                <span className="absolute -inset-1.5 animate-spin rounded-full border-4 border-amber-300 border-t-transparent" />
                <Hourglass className="size-9" />
              </span>
            )}
            {kind === 'failed' && (
              <span className="flex size-20 items-center justify-center rounded-full bg-rose-500 text-white shadow-xl shadow-rose-500/30">
                <CircleX className="size-10" />
              </span>
            )}
          </div>
          <h2 className="mt-6 text-2xl font-semibold tracking-tight">
            {kind === 'completed' && 'Payment complete'}
            {kind === 'processing' && 'Your payment is being processed'}
            {kind === 'failed' && 'Payment not completed'}
          </h2>
          <p className="mt-2 max-w-md text-sm text-zinc-600 dark:text-zinc-300">{current.message}</p>
          <div className="mt-4 flex flex-wrap justify-center gap-2">
            <StatusBadge status={current.status} />
            <Badge tone="neutral">
              First answer: HTTP {outcome.httpStatus}
              {outcome.httpStatus === 200 ? ' OK' : outcome.httpStatus === 202 ? ' Accepted' : ' Unprocessable'}
            </Badge>
            {first && last && first !== last && <Badge tone="neutral">Took {formatDuration(first.at, last.at)}</Badge>}
            {kind === 'processing' && (
              <Badge tone="warning" icon={<RefreshCw className="size-3 animate-spin" />}>
                Live
              </Badge>
            )}
          </div>
        </div>

        <dl className="divide-y divide-zinc-100 px-6 dark:divide-zinc-800">
          <DetailRow label="Reference">
            <CopyText value={current.reference} />
          </DetailRow>
          <DetailRow label="Biller">
            {quote.billerName} · <span className="font-mono">{current.accountNumber}</span>
          </DetailRow>
          <DetailRow label="Amount + fee">
            {formatMoney(current.amount)} + {formatMoney(current.fee)}
          </DetailRow>
          <DetailRow label="Total">
            <span className="tabular text-base">{formatMoney(current.total)}</span>
          </DetailRow>
          {current.billerReference && (
            <DetailRow label="Biller receipt">
              <CopyText value={current.billerReference} />
            </DetailRow>
          )}
          {current.failureCode && (
            <DetailRow label="Reason">
              <Badge tone="danger">{current.failureCode}</Badge>
            </DetailRow>
          )}
        </dl>

        <div className="flex flex-wrap gap-3 border-t border-zinc-100 px-6 py-5 dark:border-zinc-800">
          <Button onClick={onRestart} icon={<Receipt className="size-4" />}>
            Pay another bill
          </Button>
          <Link to={`/payments/${current.paymentId}`}>
            <Button variant="secondary" icon={<ExternalLink className="size-4" />}>
              Payment page
            </Button>
          </Link>
        </div>
      </Card>

      <div className="space-y-4">
        <Card>
          <CardHeader title="What happened" description="Each status change, with the time it took." />
          <div className="p-5">
            <PaymentTimeline history={current.history} live={kind === 'processing'} />
          </div>
        </Card>

        <Card className="p-5">
          <div className="flex items-center gap-2 text-sm font-medium">
            <Repeat className="size-4 text-brand-500" /> Test idempotency
          </div>
          <p className="mt-1.5 text-xs text-zinc-500 dark:text-zinc-400">
            Send the very same request again, same Idempotency-Key. The API must return this payment, not take money twice.
          </p>
          <Button variant="secondary" size="sm" className="mt-3" loading={replay.isPending} onClick={() => replay.mutate()}>
            Send the same request again
          </Button>
          {replays.length > 0 && (
            <ul className="mt-3 space-y-1.5">
              {replays.map((r) => (
                <li key={r.at} className="flex items-center justify-between text-xs">
                  <span className="font-mono text-zinc-500">HTTP {r.httpStatus}</span>
                  <span className={cn('font-mono', r.reference === current.reference ? 'text-emerald-600' : 'text-rose-600')}>
                    {r.reference === current.reference ? 'same payment ✓' : r.reference}
                  </span>
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>
    </div>
  );
}
