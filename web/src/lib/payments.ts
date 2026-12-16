import { useEffect, useMemo, useRef, useState } from 'react';
import { useQueries, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from './api';
import { keys } from './queries';
import { recentPayments } from './recent';
import type { PaymentStatus, PaymentView } from './types';

const finalStatuses: ReadonlySet<PaymentStatus> = new Set(['Completed', 'Failed', 'Rejected', 'Refunded']);

/** Completed, Failed, Rejected or Refunded: the status will not change again. */
export const isFinal = (status: PaymentStatus) => finalStatuses.has(status);

/** A payment, asked for again every 2 s until its result is known; then the wallet is refreshed. */
export function usePayment(paymentId: string | undefined, initial?: PaymentView) {
  const queryClient = useQueryClient();
  const query = useQuery({
    queryKey: keys.payment(paymentId ?? ''),
    queryFn: () => api.payment(paymentId!),
    enabled: !!paymentId,
    initialData: initial,
    refetchInterval: (q) => (q.state.data && isFinal(q.state.data.status) ? false : 2_000),
  });

  const status = query.data?.status;
  const previous = useRef(status);
  useEffect(() => {
    if (status && previous.current && previous.current !== status) {
      void queryClient.invalidateQueries({ queryKey: ['wallet'] });
      void queryClient.invalidateQueries({ queryKey: ['entries'] });
    }
    previous.current = status;
  }, [status, queryClient]);

  return query;
}

/** The current time, updated every intervalMs (countdowns, "12 s ago"). */
export function useNow(intervalMs = 1_000) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), intervalMs);
    return () => clearInterval(timer);
  }, [intervalMs]);
  return now;
}

/**
 * The customer's payments. The API has no list endpoint yet, so this gathers the payment ids found in the
 * wallet's ledger (every payment that held money) and the ones this browser made (including rejected ones),
 * then loads each payment.
 */
export function useMyPayments(userId: string | undefined) {
  const ledger = useQuery({
    queryKey: [...keys.entries(userId ?? ''), 'for-payments'],
    queryFn: () => api.entries(userId!, 0, 200),
    enabled: !!userId,
  });

  const ids = useMemo(() => {
    if (!userId) return [];
    const fromLedger = (ledger.data ?? []).map((entry) => entry.paymentId).filter((id): id is string => !!id);
    return [...new Set([...recentPayments(userId), ...fromLedger])];
  }, [userId, ledger.data]);

  const results = useQueries({
    queries: ids.map((id) => ({
      queryKey: keys.payment(id),
      queryFn: () => api.payment(id),
      refetchInterval: (q: { state: { data?: PaymentView } }) =>
        q.state.data && !isFinal(q.state.data.status) ? 4_000 : false,
    })),
  });

  const payments = results
    .map((result) => result.data)
    .filter((payment): payment is PaymentView => !!payment)
    .sort((a, b) => b.createdAt.localeCompare(a.createdAt));

  return {
    payments,
    loading: ledger.isLoading || (results.length > 0 && results.every((result) => result.isLoading)),
  };
}
