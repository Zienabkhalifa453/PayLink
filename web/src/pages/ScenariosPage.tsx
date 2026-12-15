import { useState, type ReactNode } from 'react';
import { Link } from 'react-router';
import { useQueryClient } from '@tanstack/react-query';
import { ArrowRight, Ban, BadgeCheck, BellRing, Building2, KeyRound, Play, Rocket, Scale, Timer, Users, Zap } from 'lucide-react';
import { CategoryIcon, StatusBadge, toastError } from '../components/payment-bits';
import { Alert, Badge, Button, Card, CardHeader, PageHeader, Select, cn } from '../components/ui';
import { ApiError, api, newIdempotencyKey, type PayOutcome } from '../lib/api';
import { formatMoney } from '../lib/format';
import { useBillers, useWallet } from '../lib/queries';
import { rememberPayment } from '../lib/recent';
import { notificationScenarios, scenariosByBiller } from '../lib/scenarios';
import { useSession } from '../lib/session';

export function ScenariosPage() {
  const session = useSession();
  const billers = useBillers();
  const customer = session?.role === 'CUSTOMER';

  return (
    <>
      <PageHeader
        title="Test scenarios"
        description="Every hard case of the brief, ready to try. The mock billers react to the end of the number you pay."
      />

      {!customer && (
        <Alert tone="info" className="mb-6" title="Payments need a customer account">
          You are logged in as {session?.role.toLowerCase()}. Log out and register a customer to try the payment scenarios;
          the back-office checks are listed at the bottom.
        </Alert>
      )}

      <div className="space-y-6">
        {Object.entries(scenariosByBiller).map(([code, scenarios]) => {
          const biller = billers.data?.find((b) => b.code.toUpperCase() === code);
          const service = biller?.services[0];
          return (
            <Card key={code}>
              <CardHeader
                icon={service ? <CategoryIcon category={service.category} size="sm" /> : <Building2 className="size-4" />}
                title={biller?.name ?? code}
                description={service ? `${service.name} · ${service.fields[0]?.label ?? ''}` : 'Not in the catalog or disabled.'}
              />
              <div className="scrollbar-thin overflow-x-auto">
                <table className="w-full text-sm">
                  <tbody className="divide-y divide-zinc-100 dark:divide-zinc-800">
                    {scenarios.map((scenario) => (
                      <tr key={scenario.value} className="hover:bg-zinc-50/60 dark:hover:bg-zinc-800/30">
                        <td className="py-3 pr-3 pl-5 whitespace-nowrap">
                          <code className="rounded-md bg-zinc-100 px-2 py-1 font-mono text-xs dark:bg-zinc-800">
                            {scenario.value}
                          </code>
                        </td>
                        <td className="px-3 py-3">
                          <p className="font-medium">{scenario.title}</p>
                          <p className="text-zinc-500 dark:text-zinc-400">{scenario.outcome}</p>
                        </td>
                        <td className="py-3 pr-5 pl-3 text-right">
                          {customer && service ? (
                            <Link
                              to={`/pay?service=${service.id}&value=${scenario.value}${scenario.amount ? `&amount=${scenario.amount}` : ''}`}
                            >
                              <Button size="sm" variant="secondary" icon={<Play className="size-3.5" />}>
                                Try it
                              </Button>
                            </Link>
                          ) : (
                            <Badge
                              tone={
                                scenario.tone === 'success'
                                  ? 'success'
                                  : scenario.tone === 'warning'
                                    ? 'warning'
                                    : scenario.tone === 'danger'
                                      ? 'danger'
                                      : 'neutral'
                              }
                            >
                              {scenario.tone === 'success' ? 'Completes' : scenario.tone === 'danger' ? 'Fails' : 'Waits'}
                            </Badge>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Card>
          );
        })}

        {customer && <RaceLab />}

        <Card>
          <CardHeader icon={<Scale className="size-4" />} title="Rules to check" description="What the API must refuse, and how to see it." />
          <div className="grid gap-px overflow-hidden rounded-b-2xl bg-zinc-100 sm:grid-cols-2 dark:bg-zinc-800">
            <Rule icon={<KeyRound className="size-4" />} title="Pay once (D-08)">
              After any payment, press <em>Send the same request again</em>. The same payment comes back and no money moves twice.
            </Rule>
            <Rule icon={<Scale className="size-4" />} title="Enough money">
              Pay more than your available balance: the payment is <b>Rejected</b> with INSUFFICIENT_FUNDS and nothing is held.
            </Rule>
            <Rule icon={<Timer className="size-4" />} title="Velocity limit">
              Fire 6 payments at once below: by default only 5 per 60 seconds are allowed, and the 6th is rejected with VELOCITY_BLOCKED.
            </Rule>
            <Rule icon={<Zap className="size-4" />} title="Daily limit">
              BASIC customers can pay 5,000 a day by default, VERIFIED customers 30,000 (DAILY_LIMIT_EXCEEDED). An admin verifies customers.
            </Rule>
            <Rule icon={<Ban className="size-4" />} title="Blocked account (staff)">
              Support blocks a customer under <em>Customers</em>. That customer's next payment or top-up is refused.
            </Rule>
            <Rule icon={<Building2 className="size-4" />} title="Disabled biller (admin)">
              Disable a biller in the <em>Biller catalog</em>: customers no longer see it; a quote made before is refused with BILLER_DISABLED.
            </Rule>
            <Rule icon={<BadgeCheck className="size-4" />} title="Quote expiry">
              A quote is valid for 15 minutes. Pay an old one and it is rejected with QUOTE_EXPIRED.
            </Rule>
            <Rule icon={<Users className="size-4" />} title="Audit (staff)">
              Blocks, verifications, adjustments and catalog changes all appear in the <em>Audit trail</em> with the reason.
            </Rule>
            <Rule icon={<Timer className="size-4" />} title="Velocity block (staff view)">
              The 6th payment in 60 s also sets a 10-minute VELOCITY block: support sees it under <em>Customers</em>; top-ups
              still work, and lifting a manual block leaves it in place.
            </Rule>
            <Rule icon={<Scale className="size-4" />} title="Reconciliation (staff)">
              Pay meters ending 915, 916, 917 or 918, then run <em>Reconciliation</em> for ElectroCo today: each one shows up as
              resolved or flagged.
            </Rule>
          </div>
        </Card>

        <Card>
          <CardHeader
            icon={<BellRing className="size-4" />}
            title="SMS and push messages"
            description="The mock provider reads the last 4 digits of the phone you register with. Messages show on the payment's page."
          />
          <div className="divide-y divide-zinc-100 dark:divide-zinc-800">
            {notificationScenarios.map((s) => (
              <p key={s.ending} className="flex gap-3 px-5 py-3 text-sm">
                <span className="font-mono text-zinc-500">…{s.ending}</span>
                <span>{s.outcome}</span>
              </p>
            ))}
            <p className="px-5 py-3 text-sm text-zinc-500 dark:text-zinc-400">
              Any other phone: both messages are delivered at once. Retries run every 5 s in the API (Notifications:PollSeconds).
            </p>
          </div>
        </Card>
      </div>
    </>
  );
}

function Rule({ icon, title, children }: { icon: ReactNode; title: string; children: ReactNode }) {
  return (
    <div className="bg-white p-5 dark:bg-zinc-900">
      <p className="flex items-center gap-2 text-sm font-semibold">
        <span className="text-brand-500">{icon}</span>
        {title}
      </p>
      <p className="mt-1.5 text-sm text-zinc-500 dark:text-zinc-400">{children}</p>
    </div>
  );
}

// --- Several payments at the same moment (hard case #4) -------------------------------------------

interface RaceResult {
  index: number;
  outcome?: PayOutcome;
  error?: string;
}

function RaceLab() {
  const session = useSession();
  const billers = useBillers();
  const wallet = useWallet(session?.userId);
  const queryClient = useQueryClient();
  const [count, setCount] = useState(2);
  const [running, setRunning] = useState(false);
  const [results, setResults] = useState<RaceResult[]>([]);

  const electro = billers.data?.find((b) => b.code.toUpperCase() === 'ELECTROCO')?.services[0];

  const run = async () => {
    if (!electro || !session) return;
    setRunning(true);
    setResults([]);
    try {
      // Quotes first, one by one; then every payment leaves at the same moment.
      const quotes = [];
      for (let i = 0; i < count; i++) {
        quotes.push(await api.quote(electro.id, { [electro.fields[0].key]: `0123456${String(7000 + i).padStart(4, '0')}` }));
      }
      const settled = await Promise.allSettled(quotes.map((quote) => api.pay(quote.quoteId, newIdempotencyKey())));
      setResults(
        settled.map((result, index) => {
          if (result.status === 'fulfilled') {
            rememberPayment(session.userId, result.value.payment.paymentId);
            return { index, outcome: result.value };
          }
          const reason = result.reason;
          return { index, error: reason instanceof ApiError ? `${reason.code}: ${reason.message}` : String(reason) };
        }),
      );
    } catch (error) {
      toastError(error);
    } finally {
      setRunning(false);
      void queryClient.invalidateQueries({ queryKey: ['wallet'] });
      void queryClient.invalidateQueries({ queryKey: ['entries'] });
    }
  };

  const total = 352.5 * count;

  return (
    <Card>
      <CardHeader
        icon={<Rocket className="size-4" />}
        title="Race lab: several payments at once (hard case #4)"
        description="ElectroCo bills of 352.50 each, sent at the same moment. Each payment holds money under a lock, so the wallet can never go below zero."
      />
      <div className="grid gap-6 p-5 lg:grid-cols-[18rem_1fr]">
        <div className="space-y-4">
          <Select label="Payments at the same moment" value={count} onChange={(event) => setCount(Number(event.target.value))}>
            {[2, 3, 4, 5, 6].map((n) => (
              <option key={n} value={n}>
                {n} payments · {formatMoney(352.5 * n)}
              </option>
            ))}
          </Select>
          <p className="text-sm text-zinc-500 dark:text-zinc-400">
            Available now: <b className="tabular">{wallet.data ? formatMoney(wallet.data.available) : '…'}</b>
            {wallet.data && wallet.data.available < total && (
              <span className="mt-1 block text-amber-600 dark:text-amber-400">
                Not enough for all of them: expect some INSUFFICIENT_FUNDS rejections.
              </span>
            )}
          </p>
          <Button onClick={run} loading={running} disabled={!electro} icon={<Zap className="size-4" />} className="w-full">
            Fire {count} payments
          </Button>
        </div>

        <div className="min-h-32 rounded-xl bg-zinc-50 p-2 ring-1 ring-zinc-200/70 ring-inset dark:bg-zinc-950/40 dark:ring-zinc-800">
          {results.length === 0 ? (
            <p className="flex h-full min-h-28 items-center justify-center text-sm text-zinc-400">
              {running ? 'Waiting for every answer…' : 'Results appear here.'}
            </p>
          ) : (
            <ul className="divide-y divide-zinc-200/70 dark:divide-zinc-800">
              {results.map((result) => (
                <li key={result.index} className="flex items-center gap-3 px-3 py-2.5 text-sm">
                  <span className="w-6 text-zinc-400">#{result.index + 1}</span>
                  {result.outcome ? (
                    <>
                      <StatusBadge status={result.outcome.payment.status} />
                      <span className="flex-1 truncate text-zinc-500">
                        {result.outcome.payment.failureCode ?? result.outcome.payment.reference}
                      </span>
                      <Link
                        to={`/payments/${result.outcome.payment.paymentId}`}
                        className={cn('text-brand-600 hover:underline dark:text-brand-300')}
                      >
                        <ArrowRight className="size-4" />
                      </Link>
                    </>
                  ) : (
                    <span className="flex-1 text-rose-600 dark:text-rose-400">{result.error}</span>
                  )}
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </Card>
  );
}
