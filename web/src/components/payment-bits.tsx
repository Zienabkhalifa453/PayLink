import type { ReactNode } from 'react';
import {
  Ban,
  CircleCheck,
  CircleDashed,
  CircleHelp,
  CircleX,
  Droplets,
  Hourglass,
  Lock,
  Send,
  Smartphone,
  Undo2,
  Wifi,
  Zap,
} from 'lucide-react';
import { toast } from 'sonner';
import { ApiError } from '../lib/api';
import { formatDuration, formatTime } from '../lib/format';
import type { BillerCategory, PaymentStatus, PaymentStatusChange } from '../lib/types';
import { Badge, cn, type Tone } from './ui';

// --- Payment status ---------------------------------------------------------------

interface StatusMeta {
  label: string;
  tone: Tone;
  icon: ReactNode;
  final: boolean;
  description: string;
}

export const statusMeta: Record<PaymentStatus, StatusMeta> = {
  Initiated: {
    label: 'Initiated',
    tone: 'neutral',
    icon: <CircleDashed className="size-3.5" />,
    final: false,
    description: 'Payment created, checks running.',
  },
  FundsHeld: {
    label: 'Funds held',
    tone: 'info',
    icon: <Lock className="size-3.5" />,
    final: false,
    description: 'The total is held in the wallet.',
  },
  SentToBiller: {
    label: 'Sent to biller',
    tone: 'info',
    icon: <Send className="size-3.5" />,
    final: false,
    description: 'Waiting for the biller to answer.',
  },
  Unknown: {
    label: 'Being processed',
    tone: 'warning',
    icon: <Hourglass className="size-3.5" />,
    final: false,
    description: 'The biller did not answer in time. PayLink keeps asking; do not pay again.',
  },
  Completed: {
    label: 'Completed',
    tone: 'success',
    icon: <CircleCheck className="size-3.5" />,
    final: true,
    description: 'The biller confirmed the payment.',
  },
  Failed: {
    label: 'Failed',
    tone: 'danger',
    icon: <CircleX className="size-3.5" />,
    final: true,
    description: 'The biller refused the payment.',
  },
  Refunded: {
    label: 'Refunded',
    tone: 'danger',
    icon: <Undo2 className="size-3.5" />,
    final: true,
    description: 'The held money went back to the wallet.',
  },
  Rejected: {
    label: 'Rejected',
    tone: 'danger',
    icon: <Ban className="size-3.5" />,
    final: true,
    description: 'PayLink refused it before any money moved.',
  },
};

export function StatusBadge({ status, className }: { status: PaymentStatus; className?: string }) {
  const meta = statusMeta[status] ?? { label: status, tone: 'neutral' as Tone, icon: <CircleHelp className="size-3.5" /> };
  return (
    <Badge tone={meta.tone} icon={meta.icon} className={className}>
      {meta.label}
    </Badge>
  );
}

// --- Biller categories ------------------------------------------------------------

const categoryStyle: Record<BillerCategory, { icon: typeof Zap; className: string }> = {
  Electricity: { icon: Zap, className: 'from-amber-400 to-orange-500 shadow-orange-500/30' },
  Water: { icon: Droplets, className: 'from-sky-400 to-blue-600 shadow-blue-500/30' },
  Mobile: { icon: Smartphone, className: 'from-fuchsia-500 to-brand-600 shadow-brand-500/30' },
  Internet: { icon: Wifi, className: 'from-emerald-400 to-teal-600 shadow-teal-500/30' },
};

export function CategoryIcon({ category, size = 'md' }: { category: BillerCategory; size?: 'sm' | 'md' | 'lg' }) {
  const style = categoryStyle[category] ?? categoryStyle.Electricity;
  const Icon = style.icon;
  return (
    <span
      className={cn(
        'inline-flex shrink-0 items-center justify-center bg-linear-to-br text-white shadow-lg',
        style.className,
        size === 'sm' && 'size-8 rounded-lg',
        size === 'md' && 'size-11 rounded-xl',
        size === 'lg' && 'size-14 rounded-2xl',
      )}
    >
      <Icon className={cn(size === 'sm' ? 'size-4' : size === 'md' ? 'size-5' : 'size-7')} />
    </span>
  );
}

// --- Status history -----------------------------------------------------------------

/** The payment's life cycle, oldest first, with the time each step took (hard case #2: 10 s). */
export function PaymentTimeline({ history, live }: { history: PaymentStatusChange[]; live?: boolean }) {
  return (
    <ol className="relative">
      {history.map((change, index) => {
        const meta = statusMeta[change.to];
        const previous = history[index - 1];
        const last = index === history.length - 1;
        return (
          <li key={`${change.to}-${change.at}`} className="relative flex gap-4 pb-6 last:pb-0">
            {!last && <span className="absolute top-8 left-3.75 h-[calc(100%-2rem)] w-px bg-zinc-200 dark:bg-zinc-800" />}
            <span
              className={cn(
                'relative z-10 flex size-8 shrink-0 items-center justify-center rounded-full ring-4 ring-white dark:ring-zinc-900',
                meta.tone === 'success' && 'bg-emerald-500 text-white',
                meta.tone === 'danger' && 'bg-rose-500 text-white',
                meta.tone === 'warning' && 'bg-amber-500 text-white',
                (meta.tone === 'info' || meta.tone === 'neutral') && 'bg-zinc-100 text-zinc-600 dark:bg-zinc-800 dark:text-zinc-300',
              )}
            >
              {meta.icon}
              {last && live && !meta.final && (
                <span className="absolute inset-0 animate-ping rounded-full bg-amber-400/40" />
              )}
            </span>
            <div className="min-w-0 flex-1 pt-1">
              <div className="flex flex-wrap items-baseline justify-between gap-x-3">
                <p className="text-sm font-medium text-zinc-900 dark:text-zinc-100">{meta.label}</p>
                <p className="tabular text-xs text-zinc-500 dark:text-zinc-400">
                  {formatTime(change.at)}
                  {previous && <span className="ml-1.5 text-zinc-400">+{formatDuration(previous.at, change.at)}</span>}
                </p>
              </div>
              <p className="mt-0.5 text-sm text-zinc-500 dark:text-zinc-400">{change.reason ?? meta.description}</p>
            </div>
          </li>
        );
      })}
    </ol>
  );
}

// --- Errors ---------------------------------------------------------------------------

/** Shows the API's error code and message as a toast. */
export function toastError(error: unknown) {
  if (error instanceof ApiError) {
    toast.error(error.code, { description: error.message });
  } else {
    toast.error('Something went wrong', { description: error instanceof Error ? error.message : String(error) });
  }
}
