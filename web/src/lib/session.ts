import { useSyncExternalStore } from 'react';
import type { LoginResponse } from './types';

/** The logged-in user's token, kept in localStorage so a page reload keeps you logged in. */
export type Session = LoginResponse;

const storageKey = 'paylink.session';
const listeners = new Set<() => void>();
let current: Session | null = load();

function load(): Session | null {
  try {
    const saved = JSON.parse(localStorage.getItem(storageKey) ?? 'null') as Session | null;
    return saved && new Date(saved.expiresAt).getTime() > Date.now() ? saved : null;
  } catch {
    return null;
  }
}

export const sessionStore = {
  get: () => current,

  set(session: Session | null) {
    current = session;
    if (session) {
      localStorage.setItem(storageKey, JSON.stringify(session));
    } else {
      localStorage.removeItem(storageKey);
    }
    listeners.forEach((listener) => listener());
  },

  subscribe(listener: () => void) {
    listeners.add(listener);
    return () => {
      listeners.delete(listener);
    };
  },
};

export function useSession() {
  return useSyncExternalStore(sessionStore.subscribe, sessionStore.get);
}

export const isStaff = (role: string | undefined) => role === 'SUPPORT' || role === 'ADMIN';
