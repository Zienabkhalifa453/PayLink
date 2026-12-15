import { Fragment, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { ChevronDown, RefreshCw, ScrollText, Search } from 'lucide-react';
import { Badge, Button, Card, CopyText, EmptyState, Input, PageHeader, Select, Skeleton, cn, type Tone } from '../../components/ui';
import { api } from '../../lib/api';
import { formatDateTime, shortId } from '../../lib/format';

function toneFor(action: string): Tone {
  if (/BLOCK|DISABLED/.test(action)) return 'danger';
  if (/VERIF|ENABLED|UNBLOCK/.test(action)) return 'success';
  if (/ADJUST/.test(action)) return 'warning';
  if (/ADDED|CREATED/.test(action)) return 'brand';
  return 'info';
}

/** FR-25: who did what to whom, when and why. Newest first; nobody can change or delete a record. */
export function AuditPage() {
  const [subject, setSubject] = useState('');
  const [filter, setFilter] = useState<string>();
  const [take, setTake] = useState(50);
  const [open, setOpen] = useState<string>();

  const audit = useQuery({ queryKey: ['audit', filter ?? 'all', take], queryFn: () => api.audit(filter, take) });

  return (
    <>
      <PageHeader
        title="Audit trail"
        description="Append-only. A database trigger refuses any change or deletion."
        actions={
          <Button variant="secondary" icon={<RefreshCw className={cn('size-4', audit.isFetching && 'animate-spin')} />} onClick={() => audit.refetch()}>
            Refresh
          </Button>
        }
      />

      <Card className="mb-6">
        <form
          className="flex flex-wrap items-end gap-3 p-5"
          onSubmit={(event) => {
            event.preventDefault();
            setFilter(subject.trim() || undefined);
          }}
        >
          <Input
            label="Subject id"
            placeholder="A user, biller or service id"
            value={subject}
            onChange={(event) => setSubject(event.target.value)}
            prefix={<Search className="size-4" />}
            className="min-w-72 flex-1 [&_input]:font-mono"
          />
          <Select label="Show" value={take} onChange={(event) => setTake(Number(event.target.value))} className="w-32">
            {[50, 100, 200].map((n) => (
              <option key={n} value={n}>
                {n} records
              </option>
            ))}
          </Select>
          <Button type="submit">Filter</Button>
          {filter && (
            <Button
              variant="ghost"
              onClick={() => {
                setSubject('');
                setFilter(undefined);
              }}
            >
              Clear
            </Button>
          )}
        </form>
      </Card>

      <Card>
        {audit.isLoading ? (
          <div className="space-y-3 p-5">
            {[0, 1, 2, 3].map((i) => (
              <Skeleton key={i} className="h-10" />
            ))}
          </div>
        ) : !audit.data?.length ? (
          <EmptyState icon={<ScrollText className="size-6" />} title="No audit records">
            Block a customer or change the catalog, and the record shows up here.
          </EmptyState>
        ) : (
          <div className="scrollbar-thin overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="text-left text-xs font-medium tracking-wide text-zinc-500 uppercase">
                  <th className="px-5 py-3">When</th>
                  <th className="px-3 py-3">Action</th>
                  <th className="px-3 py-3">Reason</th>
                  <th className="px-3 py-3">Actor</th>
                  <th className="px-3 py-3">Subject</th>
                  <th className="px-5 py-3" />
                </tr>
              </thead>
              <tbody className="divide-y divide-zinc-100 dark:divide-zinc-800">
                {audit.data.map((line) => (
                  <Fragment key={line.id}>
                    <tr className="hover:bg-zinc-50/60 dark:hover:bg-zinc-800/30">
                      <td className="px-5 py-3 whitespace-nowrap text-zinc-500">{formatDateTime(line.at)}</td>
                      <td className="px-3 py-3">
                        <Badge tone={toneFor(line.action)}>{line.action}</Badge>
                      </td>
                      <td className="max-w-72 truncate px-3 py-3">{line.reason}</td>
                      <td className="px-3 py-3">
                        {line.actorId ? <CopyText value={line.actorId} display={shortId(line.actorId)} /> : <span className="text-zinc-400">system</span>}
                      </td>
                      <td className="px-3 py-3">
                        {line.subjectId ? <CopyText value={line.subjectId} display={shortId(line.subjectId)} /> : '—'}
                      </td>
                      <td className="px-5 py-3 text-right">
                        {line.details && (
                          <Button
                            variant="ghost"
                            size="sm"
                            aria-label="Details"
                            onClick={() => setOpen(open === line.id ? undefined : line.id)}
                            icon={<ChevronDown className={cn('size-4 transition', open === line.id && 'rotate-180')} />}
                          />
                        )}
                      </td>
                    </tr>
                    {open === line.id && line.details && (
                      <tr>
                        <td colSpan={6} className="bg-zinc-50 px-5 py-3 dark:bg-zinc-950/40">
                          <pre className="font-mono text-xs break-all whitespace-pre-wrap text-zinc-600 dark:text-zinc-300">
                            {pretty(line.details)}
                          </pre>
                        </td>
                      </tr>
                    )}
                  </Fragment>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </>
  );
}

function pretty(details: string) {
  try {
    return JSON.stringify(JSON.parse(details), null, 2);
  } catch {
    return details;
  }
}
