import type { ReactNode } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Activity, Boxes, Database, ExternalLink, HeartPulse, RefreshCw, Server } from 'lucide-react';
import { Badge, Button, Card, CardHeader, DetailRow, PageHeader, Skeleton, cn } from '../components/ui';
import { api } from '../lib/api';
import type { HealthReport } from '../lib/types';

export function SystemPage() {
  const live = useQuery({ queryKey: ['health', 'live'], queryFn: () => api.health('live'), refetchInterval: 10_000, retry: false });
  const ready = useQuery({ queryKey: ['health', 'ready'], queryFn: () => api.health('ready'), refetchInterval: 10_000, retry: false });
  const info = useQuery({ queryKey: ['system-info'], queryFn: api.systemInfo, retry: false });

  return (
    <>
      <PageHeader
        title="System status"
        description="What the API reports about itself. Checked every 10 seconds."
        actions={
          <>
            <a href="/swagger" target="_blank" rel="noreferrer">
              <Button variant="secondary" icon={<ExternalLink className="size-4" />}>
                Swagger
              </Button>
            </a>
            <Button
              variant="secondary"
              icon={<RefreshCw className={cn('size-4', (live.isFetching || ready.isFetching) && 'animate-spin')} />}
              onClick={() => {
                void live.refetch();
                void ready.refetch();
                void info.refetch();
              }}
            >
              Refresh
            </Button>
          </>
        }
      />

      <div className="grid gap-6 md:grid-cols-2">
        <HealthCard
          title="Liveness"
          path="/health/live"
          icon={<HeartPulse className="size-4" />}
          description="The process is up. No dependencies checked."
          report={live.data}
          failed={live.isError}
          loading={live.isLoading}
        />
        <HealthCard
          title="Readiness"
          path="/health/ready"
          icon={<Database className="size-4" />}
          description="The API can serve traffic: MySQL answers."
          report={ready.data}
          failed={ready.isError}
          loading={ready.isLoading}
        />
      </div>

      <div className="mt-6 grid gap-6 md:grid-cols-[1fr_1.4fr]">
        <Card>
          <CardHeader icon={<Server className="size-4" />} title="API" description="GET /api/system/info" />
          {info.data ? (
            <dl className="divide-y divide-zinc-100 px-5 dark:divide-zinc-800">
              <DetailRow label="Service">{info.data.service}</DetailRow>
              <DetailRow label="Version">
                <span className="font-mono">{info.data.version ?? '—'}</span>
              </DetailRow>
              <DetailRow label="Environment">
                <Badge tone={info.data.environment === 'Production' ? 'danger' : 'info'}>{info.data.environment}</Badge>
              </DetailRow>
              <DetailRow label="Web console">
                <span className="font-mono">{import.meta.env.MODE}</span>
              </DetailRow>
            </dl>
          ) : (
            <div className="space-y-3 p-5">
              <Skeleton className="h-6" />
              <Skeleton className="h-6" />
            </div>
          )}
        </Card>

        <Card>
          <CardHeader icon={<Boxes className="size-4" />} title="Modules" description="One deployable, separate modules that talk through contracts." />
          <div className="grid gap-2 p-5 sm:grid-cols-2">
            {info.data?.modules.map((module) => (
              <div
                key={module.name}
                className="flex items-center gap-3 rounded-xl bg-zinc-50 px-3 py-2.5 ring-1 ring-zinc-200/70 ring-inset dark:bg-zinc-800/40 dark:ring-zinc-800"
              >
                <span className="size-2 rounded-full bg-emerald-500" />
                <span className="text-sm font-medium">{module.displayName}</span>
              </div>
            )) ?? <Skeleton className="h-24 sm:col-span-2" />}
          </div>
        </Card>
      </div>
    </>
  );
}

function HealthCard({
  title,
  path,
  icon,
  description,
  report,
  failed,
  loading,
}: {
  title: string;
  path: string;
  icon: ReactNode;
  description: string;
  report?: HealthReport;
  failed: boolean;
  loading: boolean;
}) {
  const healthy = report?.status === 'Healthy';
  return (
    <Card>
      <CardHeader
        icon={icon}
        title={title}
        description={description}
        actions={
          loading ? (
            <Skeleton className="h-6 w-20" />
          ) : (
            <Badge tone={failed ? 'danger' : healthy ? 'success' : 'warning'} icon={<Activity className="size-3" />}>
              {failed ? 'Offline' : report?.status}
            </Badge>
          )
        }
      />
      <div className="p-5">
        <p className="font-mono text-xs text-zinc-500">GET {path}</p>
        {failed && <p className="mt-2 text-sm text-rose-600 dark:text-rose-400">No answer. Start the API (Visual Studio or docker compose).</p>}
        {report && (
          <>
            <p className="tabular mt-2 text-sm text-zinc-500">Answered in {report.durationMs.toFixed(1)} ms</p>
            {report.checks.length > 0 && (
              <ul className="mt-3 space-y-2">
                {report.checks.map((check) => (
                  <li key={check.name} className="flex items-center justify-between rounded-lg bg-zinc-50 px-3 py-2 text-sm dark:bg-zinc-800/40">
                    <span className="font-medium">{check.name}</span>
                    <span className="flex items-center gap-2">
                      {check.description && <span className="text-xs text-zinc-500">{check.description}</span>}
                      <Badge tone={check.status === 'Healthy' ? 'success' : 'danger'}>{check.status}</Badge>
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </>
        )}
      </div>
    </Card>
  );
}
