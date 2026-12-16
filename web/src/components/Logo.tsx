import { useId } from 'react';
import { cn } from './ui';

export function Logo({ compact, light }: { compact?: boolean; light?: boolean }) {
  // Each logo needs its own gradient id: if two share one and the first is hidden, the second has no fill.
  const gradientId = `paylink-logo-${useId().replace(/[^a-zA-Z0-9_-]/g, '')}`;

  return (
    <div className="flex items-center gap-2.5">
      <svg viewBox="0 0 64 64" className="size-8 shrink-0" aria-hidden>
        <defs>
          <linearGradient id={gradientId} x1="0" y1="0" x2="1" y2="1">
            <stop offset="0" stopColor="#7451fd" />
            <stop offset="1" stopColor="#3b189a" />
          </linearGradient>
        </defs>
        <rect width="64" height="64" rx="16" fill={`url(#${gradientId})`} />
        <path
          d="M22 44V20h12a8 8 0 0 1 0 16h-6"
          fill="none"
          stroke="#fff"
          strokeWidth="5"
          strokeLinecap="round"
          strokeLinejoin="round"
        />
        <circle cx="42" cy="44" r="4" fill="#5eead4" />
      </svg>
      {!compact && (
        <span className={cn('text-lg font-semibold tracking-tight', light ? 'text-white' : 'text-zinc-900 dark:text-white')}>
          PayLink
        </span>
      )}
    </div>
  );
}
