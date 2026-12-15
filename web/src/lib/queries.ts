import { useQuery } from '@tanstack/react-query';
import { api } from './api';
import { useSession } from './session';

// Shared queries. The keys are reused so a payment or top-up can refresh every screen at once.

export const keys = {
  me: ['me'] as const,
  wallet: (userId: string) => ['wallet', userId] as const,
  entries: (userId: string) => ['entries', userId] as const,
  billers: (includeDisabled: boolean) => ['billers', includeDisabled] as const,
  payment: (paymentId: string) => ['payment', paymentId] as const,
  audit: ['audit'] as const,
};

export function useProfile() {
  const session = useSession();
  return useQuery({ queryKey: keys.me, queryFn: api.me, enabled: !!session });
}

export function useWallet(userId: string | undefined, options?: { refetchInterval?: number | false }) {
  return useQuery({
    queryKey: keys.wallet(userId ?? ''),
    queryFn: () => api.wallet(userId!),
    enabled: !!userId,
    refetchInterval: options?.refetchInterval,
  });
}

export function useEntries(userId: string | undefined, skip = 0, take = 20) {
  return useQuery({
    queryKey: [...keys.entries(userId ?? ''), skip, take],
    queryFn: () => api.entries(userId!, skip, take),
    enabled: !!userId,
  });
}

export function useBillers(includeDisabled = false) {
  return useQuery({ queryKey: keys.billers(includeDisabled), queryFn: () => api.billers(includeDisabled) });
}
