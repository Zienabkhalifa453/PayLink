import { useSyncExternalStore } from 'react';

// Light or dark, shared by every component. index.html applies the saved choice before React starts.

const storageKey = 'paylink.theme';
const listeners = new Set<() => void>();

const isDark = () => document.documentElement.classList.contains('dark');

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function useTheme() {
  const dark = useSyncExternalStore(subscribe, isDark);

  const toggle = () => {
    const next = !isDark();
    document.documentElement.classList.toggle('dark', next);
    localStorage.setItem(storageKey, next ? 'dark' : 'light');
    listeners.forEach((listener) => listener());
  };

  return { dark, toggle };
}
