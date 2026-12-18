import { useState, type ReactNode } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Activity,
  Bell,
  BookOpenCheck,
  Building2,
  FileSearch,
  FlaskConical,
  HandCoins,
  LayoutDashboard,
  LogOut,
  Menu,
  Moon,
  ReceiptText,
  ScrollText,
  Sun,
  UserPlus,
  Users,
  Wallet,
  X,
  Zap,
} from 'lucide-react';
import { api } from '../lib/api';
import { useNewMessageCount } from '../lib/messages';
import { useProfile } from '../lib/queries';
import { sessionStore, useSession } from '../lib/session';
import { useTheme } from '../lib/theme';
import type { Role } from '../lib/types';
import { Logo } from './Logo';
import { Badge, cn } from './ui';

interface NavItem {
  to: string;
  label: string;
  icon: ReactNode;
  roles: Role[];
}

interface NavGroup {
  title: string;
  items: NavItem[];
}

const all: Role[] = ['CUSTOMER', 'AGENT', 'SUPPORT', 'ADMIN'];
const staff: Role[] = ['SUPPORT', 'ADMIN'];

const navigation: NavGroup[] = [
  {
    title: 'Overview',
    items: [{ to: '/', label: 'Dashboard', icon: <LayoutDashboard className="size-4" />, roles: all }],
  },
  {
    title: 'Money',
    items: [
      { to: '/pay', label: 'Pay a bill', icon: <Zap className="size-4" />, roles: ['CUSTOMER'] },
      { to: '/payments', label: 'Payments', icon: <ReceiptText className="size-4" />, roles: ['CUSTOMER', ...staff] },
      { to: '/wallet', label: 'Wallet', icon: <Wallet className="size-4" />, roles: ['CUSTOMER', 'AGENT'] },
      { to: '/messages', label: 'Messages', icon: <Bell className="size-4" />, roles: ['CUSTOMER'] },
      { to: '/agent', label: 'Cash top-up', icon: <HandCoins className="size-4" />, roles: ['AGENT'] },
    ],
  },
  {
    title: 'Back office',
    items: [
      { to: '/staff/users', label: 'Customers', icon: <Users className="size-4" />, roles: staff },
      { to: '/staff/catalog', label: 'Biller catalog', icon: <Building2 className="size-4" />, roles: staff },
      { to: '/staff/agents', label: 'New agent', icon: <UserPlus className="size-4" />, roles: ['ADMIN'] },
      { to: '/staff/reconciliation', label: 'Reconciliation', icon: <FileSearch className="size-4" />, roles: staff },
      { to: '/staff/audit', label: 'Audit trail', icon: <ScrollText className="size-4" />, roles: staff },
    ],
  },
  {
    title: 'Testing',
    items: [
      { to: '/scenarios', label: 'Test scenarios', icon: <FlaskConical className="size-4" />, roles: all },
      { to: '/system', label: 'System status', icon: <Activity className="size-4" />, roles: all },
    ],
  },
];

const roleTone = { CUSTOMER: 'brand', AGENT: 'success', SUPPORT: 'info', ADMIN: 'warning' } as const;

export function Layout() {
  const [menuOpen, setMenuOpen] = useState(false);
  const location = useLocation();
  const [lastPath, setLastPath] = useState(location.pathname);

  // Close the mobile menu after navigating.
  if (lastPath !== location.pathname) {
    setLastPath(location.pathname);
    setMenuOpen(false);
  }

  return (
    <div className="min-h-dvh lg:pl-68">
      {/* Sidebar */}
      <aside
        className={cn(
          'fixed inset-y-0 left-0 z-40 flex w-68 flex-col border-r border-zinc-200/80 bg-white/95 backdrop-blur transition-transform dark:border-zinc-800 dark:bg-zinc-950/95',
          menuOpen ? 'translate-x-0' : '-translate-x-full lg:translate-x-0',
        )}
      >
        <div className="flex h-16 items-center justify-between px-5">
          <Logo />
          <button
            type="button"
            className="rounded-lg p-1.5 text-zinc-500 hover:bg-zinc-100 lg:hidden dark:hover:bg-zinc-800"
            onClick={() => setMenuOpen(false)}
            aria-label="Close menu"
          >
            <X className="size-5" />
          </button>
        </div>
        <SideNav />
        <SidebarFooter />
      </aside>
      {menuOpen && (
        <div className="fixed inset-0 z-30 bg-zinc-950/40 backdrop-blur-sm lg:hidden" onClick={() => setMenuOpen(false)} />
      )}

      {/* Top bar */}
      <header className="sticky top-0 z-20 flex h-16 items-center gap-3 border-b border-zinc-200/80 bg-zinc-50/80 px-4 backdrop-blur-xl sm:px-6 lg:px-8 dark:border-zinc-800 dark:bg-zinc-950/80">
        <button
          type="button"
          className="rounded-lg p-2 text-zinc-600 hover:bg-zinc-100 lg:hidden dark:text-zinc-300 dark:hover:bg-zinc-800"
          onClick={() => setMenuOpen(true)}
          aria-label="Open menu"
        >
          <Menu className="size-5" />
        </button>
        <div className="lg:hidden">
          <Logo compact />
        </div>
        <div className="flex-1" />
        <MessagesBell />
        <UserMenu />
      </header>

      <main className="mx-auto max-w-6xl animate-fade-in px-4 py-8 sm:px-6 lg:px-8">
        <Outlet />
      </main>
    </div>
  );
}

function SideNav() {
  const session = useSession();
  const role = session?.role;

  return (
    <nav className="scrollbar-thin flex-1 space-y-6 overflow-y-auto px-3 py-4">
      {navigation.map((group) => {
        const items = group.items.filter((item) => role && item.roles.includes(role));
        if (items.length === 0) return null;
        return (
          <div key={group.title}>
            <p className="mb-2 px-3 text-[11px] font-semibold tracking-wider text-zinc-400 uppercase dark:text-zinc-500">
              {group.title}
            </p>
            <ul className="space-y-0.5">
              {items.map((item) => (
                <li key={item.to}>
                  <NavLink
                    to={item.to}
                    end={item.to === '/'}
                    className={({ isActive }) =>
                      cn(
                        'flex items-center gap-3 rounded-xl px-3 py-2 text-sm font-medium transition-colors',
                        isActive
                          ? 'bg-brand-50 text-brand-700 dark:bg-brand-500/10 dark:text-brand-200'
                          : 'text-zinc-600 hover:bg-zinc-100 hover:text-zinc-900 dark:text-zinc-400 dark:hover:bg-zinc-900 dark:hover:text-zinc-100',
                      )
                    }
                  >
                    {item.icon}
                    {item.label}
                  </NavLink>
                </li>
              ))}
            </ul>
          </div>
        );
      })}
    </nav>
  );
}

function SidebarFooter() {
  const { dark, toggle } = useTheme();
  const health = useQuery({
    queryKey: ['health', 'ready'],
    queryFn: () => api.health('ready'),
    refetchInterval: 15_000,
    retry: false,
  });

  const status = health.isError ? 'down' : health.data?.status === 'Healthy' ? 'up' : health.data ? 'degraded' : 'checking';

  return (
    <div className="space-y-3 border-t border-zinc-200/80 p-4 dark:border-zinc-800">
      <NavLink
        to="/system"
        className="flex items-center gap-2.5 rounded-xl bg-zinc-50 px-3 py-2.5 text-xs ring-1 ring-zinc-200/80 ring-inset hover:bg-zinc-100 dark:bg-zinc-900 dark:ring-zinc-800 dark:hover:bg-zinc-800"
      >
        <span className="relative flex size-2.5">
          {status === 'up' && <span className="absolute inset-0 animate-ping rounded-full bg-emerald-400 opacity-60" />}
          <span
            className={cn(
              'relative size-2.5 rounded-full',
              status === 'up' && 'bg-emerald-500',
              status === 'degraded' && 'bg-amber-500',
              status === 'down' && 'bg-rose-500',
              status === 'checking' && 'bg-zinc-400',
            )}
          />
        </span>
        <span className="font-medium text-zinc-700 dark:text-zinc-300">
          {status === 'up' && 'API and database online'}
          {status === 'degraded' && 'Database unreachable'}
          {status === 'down' && 'API offline'}
          {status === 'checking' && 'Checking the API…'}
        </span>
      </NavLink>
      <button
        type="button"
        onClick={toggle}
        className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2 text-xs font-medium text-zinc-600 hover:bg-zinc-100 dark:text-zinc-400 dark:hover:bg-zinc-900"
      >
        {dark ? <Sun className="size-4" /> : <Moon className="size-4" />}
        {dark ? 'Light mode' : 'Dark mode'}
      </button>
    </div>
  );
}

/** The customer's messages (US-8.01), with how many arrived since Messages was last opened. */
function MessagesBell() {
  const session = useSession();
  const count = useNewMessageCount();
  if (session?.role !== 'CUSTOMER') return null;

  return (
    <NavLink
      to="/messages"
      aria-label={count > 0 ? `Messages, ${count} new` : 'Messages'}
      title="Messages"
      className={({ isActive }) =>
        cn(
          'relative rounded-xl p-2.5 transition-colors',
          isActive
            ? 'bg-brand-50 text-brand-700 dark:bg-brand-500/10 dark:text-brand-200'
            : 'text-zinc-600 hover:bg-zinc-100 hover:text-zinc-900 dark:text-zinc-300 dark:hover:bg-zinc-900',
        )
      }
    >
      <Bell className="size-5" />
      {count > 0 && (
        <span className="absolute -top-0.5 -right-0.5 flex h-5 min-w-5 items-center justify-center rounded-full bg-rose-500 px-1 text-[11px] font-semibold text-white ring-2 ring-zinc-50 dark:ring-zinc-950">
          {count > 9 ? '9+' : count}
        </span>
      )}
    </NavLink>
  );
}

function UserMenu() {
  const session = useSession();
  const profile = useProfile();
  const newMessages = useNewMessageCount();
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);

  if (!session) return null;
  const name = profile.data?.name ?? '…';
  const initials = name
    .split(' ')
    .map((part) => part[0])
    .join('')
    .slice(0, 2)
    .toUpperCase();

  const logout = () => {
    sessionStore.set(null);
    queryClient.clear();
  };

  return (
    <div className="relative">
      <button
        type="button"
        onClick={() => setOpen((value) => !value)}
        className="flex items-center gap-3 rounded-xl py-1.5 pr-2 pl-1.5 hover:bg-zinc-100 dark:hover:bg-zinc-900"
      >
        <span className="flex size-8 items-center justify-center rounded-full bg-linear-to-br from-brand-500 to-fuchsia-500 text-xs font-semibold text-white">
          {initials}
        </span>
        <span className="hidden text-left sm:block">
          <span className="block text-sm leading-tight font-medium text-zinc-900 dark:text-zinc-100">{name}</span>
          <span className="block text-xs leading-tight text-zinc-500">{profile.data?.phone}</span>
        </span>
        <Badge tone={roleTone[session.role]} className="hidden sm:inline-flex">
          {session.role}
        </Badge>
      </button>

      {open && (
        <>
          <div className="fixed inset-0 z-40" onClick={() => setOpen(false)} />
          <div className="absolute right-0 z-50 mt-2 w-64 animate-fade-in rounded-2xl bg-white p-2 shadow-xl ring-1 ring-zinc-200 dark:bg-zinc-900 dark:ring-zinc-800">
            <div className="px-3 py-2">
              <p className="text-sm font-medium">{name}</p>
              <p className="text-xs text-zinc-500">{profile.data?.phone}</p>
              <div className="mt-2 flex flex-wrap gap-1.5">
                <Badge tone={roleTone[session.role]}>{session.role}</Badge>
                {profile.data?.verificationLevel && <Badge>{profile.data.verificationLevel}</Badge>}
                {profile.data?.blocked && <Badge tone="danger">Blocked</Badge>}
              </div>
            </div>
            <div className="my-1 h-px bg-zinc-100 dark:bg-zinc-800" />
            {session.role === 'CUSTOMER' && (
              <NavLink
                to="/messages"
                onClick={() => setOpen(false)}
                className="flex items-center gap-2 rounded-lg px-3 py-2 text-sm text-zinc-700 hover:bg-zinc-100 dark:text-zinc-300 dark:hover:bg-zinc-800"
              >
                <Bell className="size-4" />
                My messages
                {newMessages > 0 && (
                  <Badge tone="danger" className="ml-auto">
                    {newMessages} new
                  </Badge>
                )}
              </NavLink>
            )}
            <NavLink
              to="/scenarios"
              onClick={() => setOpen(false)}
              className="flex items-center gap-2 rounded-lg px-3 py-2 text-sm text-zinc-700 hover:bg-zinc-100 dark:text-zinc-300 dark:hover:bg-zinc-800"
            >
              <BookOpenCheck className="size-4" />
              How to test PayLink
            </NavLink>
            <button
              type="button"
              onClick={logout}
              className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-sm text-rose-600 hover:bg-rose-50 dark:text-rose-400 dark:hover:bg-rose-500/10"
            >
              <LogOut className="size-4" />
              Log out
            </button>
          </div>
        </>
      )}
    </div>
  );
}
