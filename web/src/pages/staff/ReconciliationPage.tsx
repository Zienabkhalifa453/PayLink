import { useState, type FormEvent } from 'react';
import { Link } from 'react-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { FileSearch, History, Play, Scale } from 'lucide-react';
import { toast } from 'sonner';
import { toastError } from '../../components/payment-bits';
import { Badge, Button, Card, CardHeader, EmptyState, Input, PageHeader, Select, Skeleton, type Tone } from '../../components/ui';
import { api } from '../../lib/api';
import { formatDateTime, formatMoney } from '../../lib/format';
import { useBillers } from '../../lib/queries';
import type { ReconciliationRunView, RunStatus } from '../../lib/types';

const runTone: Record<RunStatus, Tone> = { Waiting: 'info', Completed: 'success', FileMissing: 'danger' };

/** What each finding means, in the words of D-13 / D-17. Resolutions change the payment; flags only tell support. */
const findingInfo: Record<string, { tone: Tone; text: string }> = {
  RESOLVED_COMPLETED: { tone: 'success', text: 'Unknown, found in the file: now Completed.' },
  RESOLVED_REFUNDED: { tone: 'warning', text: 'Unknown, not in the file: failed and the money was returned.' },
  REFUNDED_BUT_PAID: { tone: 'danger', text: 'PayLink returned the money but the biller lists it as paid (hard case #7).' },
  MISSING_IN_FILE: { tone: 'danger', text: 'Completed at PayLink, but not in the biller\'s file.' },
  AMOUNT_MISMATCH: { tone: 'danger', text: 'The file shows a different amount.' },
  UNKNOWN_TO_PAYLINK: { tone: 'danger', text: 'A line in the file that is not a PayLink payment of that day.' },
  FILE_MISSING: { tone: 'danger', text: 'No file by the due time: Unknown payments stay Unknown (D-17).' },
  UNKNOWN_TOO_LONG: { tone: 'danger', text: 'Still Unknown after 48 hours: needs a person.' },
};

const todayUtc = () => new Date().toISOString().slice(0, 10);

export function ReconciliationPage() {
  const billers = useBillers(true);
  const queryClient = useQueryClient();
  const [billerCode, setBillerCode] = useState('electroco');
  const [date, setDate] = useState(todayUtc);
  const [selected, setSelected] = useState<string | null>(null);

  const runs = useQuery({ queryKey: ['reconciliation-runs'], queryFn: api.reconciliationRuns });
  const run = useQuery({
    queryKey: ['reconciliation-run', selected],
    queryFn: () => api.reconciliationRun(selected!),
    enabled: selected !== null,
  });

  const start = useMutation({
    mutationFn: () => api.reconcile(billerCode, date),
    onSuccess: (result) => {
      toast.success(`Run ${result.status}: ${result.findings.length} finding(s), ${result.matched} matched`);
      queryClient.setQueryData(['reconciliation-run', result.id], result);
      setSelected(result.id);
      void queryClient.invalidateQueries({ queryKey: ['reconciliation-runs'] });
      void queryClient.invalidateQueries({ queryKey: ['payment'] });
    },
    onError: toastError,
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    start.mutate();
  };

  return (
    <>
      <PageHeader
        title="Reconciliation"
        description="Compare a biller's settlement file with PayLink's payments of one UTC day (US-10.01). The nightly job does this for yesterday."
      />

      <div className="grid gap-6 lg:grid-cols-[22rem_1fr]">
        <div className="space-y-6">
          <Card>
            <CardHeader icon={<Scale className="size-4" />} title="Run now" />
            <form onSubmit={submit} className="space-y-4 p-5">
              <Select label="Biller" value={billerCode} onChange={(e) => setBillerCode(e.target.value)}>
                {(billers.data ?? []).map((b) => (
                  <option key={b.code} value={b.code}>
                    {b.name} ({b.code})
                  </option>
                ))}
              </Select>
              <Input
                label="Business day (UTC)"
                type="date"
                value={date}
                max={todayUtc()}
                onChange={(e) => setDate(e.target.value)}
                hint="Today's file holds the payments so far. A biller with no file is Waiting until 06:00 UTC the next day, then FILE_MISSING."
              />
              <Button type="submit" loading={start.isPending} icon={<Play className="size-4" />} className="w-full">
                Reconcile
              </Button>
            </form>
          </Card>

          <Card>
            <CardHeader icon={<History className="size-4" />} title="Latest runs" />
            <div className="divide-y divide-zinc-100 dark:divide-zinc-800">
              {runs.isLoading && <Skeleton className="m-5 h-16" />}
              {runs.data?.length === 0 && <p className="p-5 text-sm text-zinc-500">No runs yet.</p>}
              {runs.data?.map((r) => (
                <button
                  key={r.id}
                  type="button"
                  onClick={() => setSelected(r.id)}
                  className="flex w-full items-center justify-between gap-2 px-5 py-3 text-left text-sm hover:bg-zinc-50 dark:hover:bg-zinc-800/50"
                >
                  <span>
                    <span className="font-medium">{r.billerCode}</span> · {r.businessDate}
                    <span className="block text-xs text-zinc-500">
                      {r.findingCount} finding(s) · {r.matched} matched · {formatDateTime(r.startedAt)}
                    </span>
                  </span>
                  <Badge tone={runTone[r.status]}>{r.status}</Badge>
                </button>
              ))}
            </div>
          </Card>
        </div>

        {run.data ? (
          <RunDetails run={run.data} />
        ) : (
          <Card>
            <EmptyState icon={<FileSearch className="size-6" />} title="Pick or start a run">
              Try it: pay ElectroCo meters ending 915 (silent), 916, 917 or 918 as a customer, then reconcile ElectroCo for
              today.
            </EmptyState>
          </Card>
        )}
      </div>
    </>
  );
}

function RunDetails({ run }: { run: ReconciliationRunView }) {
  return (
    <Card className="h-fit">
      <CardHeader
        icon={<FileSearch className="size-4" />}
        title={`${run.billerCode} · ${run.businessDate}`}
        description={`${run.fileLines} line(s) in the file · ${run.matched} payment(s) matched · checked ${formatDateTime(run.checkedAt)}`}
        actions={<Badge tone={runTone[run.status]}>{run.status}</Badge>}
      />
      {run.findings.length === 0 ? (
        <p className="p-5 text-sm text-zinc-500 dark:text-zinc-400">
          {run.status === 'Waiting'
            ? 'No file yet, and it is not due: nothing was changed. Run again later.'
            : 'Every payment agrees with the file.'}
        </p>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead className="text-left text-xs text-zinc-500 uppercase">
              <tr>
                <th className="px-5 py-2 font-medium">Finding</th>
                <th className="px-3 py-2 font-medium">Payment</th>
                <th className="px-3 py-2 font-medium">PayLink</th>
                <th className="px-3 py-2 font-medium">Biller</th>
                <th className="px-5 py-2 font-medium">Result</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-zinc-100 dark:divide-zinc-800">
              {run.findings.map((f, i) => {
                const info = findingInfo[f.type] ?? { tone: 'neutral' as Tone, text: '' };
                return (
                  <tr key={`${f.type}-${f.reference ?? i}`} className="align-top">
                    <td className="px-5 py-3">
                      <Badge tone={info.tone}>{f.type}</Badge>
                      <p className="mt-1 max-w-xs text-xs text-zinc-500 dark:text-zinc-400">{info.text}</p>
                    </td>
                    <td className="px-3 py-3 font-mono text-xs">
                      {f.paymentId ? (
                        <Link to={`/payments/${f.paymentId}`} className="text-brand-600 hover:underline dark:text-brand-400">
                          {f.reference}
                        </Link>
                      ) : (
                        (f.reference ?? '—')
                      )}
                    </td>
                    <td className="px-3 py-3 text-xs">
                      {f.payLinkStatus ?? '—'}
                      {f.payLinkAmount !== null && <span className="block tabular">{formatMoney(f.payLinkAmount)}</span>}
                    </td>
                    <td className="px-3 py-3 text-xs">
                      {f.billerAmount !== null ? <span className="tabular">{formatMoney(f.billerAmount)}</span> : '—'}
                      {f.billerReference && <span className="block font-mono text-zinc-500">{f.billerReference}</span>}
                    </td>
                    <td className="px-5 py-3 text-xs">{f.outcome ?? 'Flag for support'}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  );
}
