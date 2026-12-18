import { useSyncExternalStore } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from './api';
import { useSession } from './session';

// The customer's own SMS and push messages (GET /api/notifications/me, US-8.01).
// A message has no "read" flag in the API, so the browser remembers when you last opened Messages,
// and everything newer counts as new on the bell.

export const myMessagesKey = ['notifications', 'me'] as const;

/** Only customers get messages: they are sent to the customer of a payment, also when an agent paid it. */
export function useMyMessages() {
  const session = useSession();
  return useQuery({
    queryKey: myMessagesKey,
    queryFn: api.myNotifications,
    enabled: session?.role === 'CUSTOMER',
    refetchInterval: 15_000,
  });
}

const seenKey = (userId: string) => `paylink.messages.seenAt.${userId}`;
const listeners = new Set<() => void>();

export function messagesSeenAt(userId: string): number {
  return Number(localStorage.getItem(seenKey(userId))) || 0;
}

export function markMessagesSeen(userId: string) {
  localStorage.setItem(seenKey(userId), String(Date.now()));
  listeners.forEach((listener) => listener());
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

/** How many messages arrived since you last opened Messages. */
export function useNewMessageCount(): number {
  const session = useSession();
  const messages = useMyMessages();
  const userId = session?.userId;
  const seenAt = useSyncExternalStore(subscribe, () => (userId ? messagesSeenAt(userId) : 0));
  return messages.data?.filter((m) => new Date(m.createdAt).getTime() > seenAt).length ?? 0;
}
