import type { ReactNode } from 'react';
import { BrowserRouter, Link, Navigate, Route, Routes, useLocation } from 'react-router';
import { Toaster } from 'sonner';
import { ShieldX } from 'lucide-react';
import { Layout } from './components/Layout';
import { Button, Card, EmptyState } from './components/ui';
import { useSession } from './lib/session';
import { useTheme } from './lib/theme';
import type { Role } from './lib/types';
import { AgentPage } from './pages/AgentPage';
import { DashboardPage } from './pages/DashboardPage';
import { LoginPage } from './pages/LoginPage';
import { MessagesPage } from './pages/MessagesPage';
import { PayPage } from './pages/PayPage';
import { PaymentPage } from './pages/PaymentPage';
import { PaymentsPage } from './pages/PaymentsPage';
import { RegisterPage } from './pages/RegisterPage';
import { ScenariosPage } from './pages/ScenariosPage';
import { SystemPage } from './pages/SystemPage';
import { WalletPage } from './pages/WalletPage';
import { AuditPage } from './pages/staff/AuditPage';
import { CatalogPage } from './pages/staff/CatalogPage';
import { NewAgentPage } from './pages/staff/NewAgentPage';
import { ReconciliationPage } from './pages/staff/ReconciliationPage';
import { UsersPage } from './pages/staff/UsersPage';

const staff: Role[] = ['SUPPORT', 'ADMIN'];

export function App() {
  const { dark } = useTheme();

  return (
    <BrowserRouter>
      <Routes>
        <Route path="/login" element={<PublicOnly><LoginPage /></PublicOnly>} />
        <Route path="/register" element={<PublicOnly><RegisterPage /></PublicOnly>} />

        <Route element={<RequireLogin><Layout /></RequireLogin>}>
          <Route index element={<DashboardPage />} />
          <Route path="pay" element={<Only roles={['CUSTOMER']}><PayPage /></Only>} />
          <Route path="payments" element={<Only roles={['CUSTOMER', ...staff]}><PaymentsPage /></Only>} />
          <Route path="payments/:paymentId" element={<PaymentPage />} />
          <Route path="messages" element={<Only roles={['CUSTOMER']}><MessagesPage /></Only>} />
          <Route path="wallet" element={<Only roles={['CUSTOMER', 'AGENT']}><WalletPage /></Only>} />
          <Route path="agent" element={<Only roles={['AGENT']}><AgentPage /></Only>} />
          <Route path="staff/users" element={<Only roles={staff}><UsersPage /></Only>} />
          <Route path="staff/catalog" element={<Only roles={staff}><CatalogPage /></Only>} />
          <Route path="staff/agents" element={<Only roles={['ADMIN']}><NewAgentPage /></Only>} />
          <Route path="staff/audit" element={<Only roles={staff}><AuditPage /></Only>} />
          <Route path="staff/reconciliation" element={<Only roles={staff}><ReconciliationPage /></Only>} />
          <Route path="scenarios" element={<ScenariosPage />} />
          <Route path="system" element={<SystemPage />} />
          <Route path="*" element={<NotFound />} />
        </Route>
      </Routes>
      <Toaster richColors closeButton position="top-right" theme={dark ? 'dark' : 'light'} />
    </BrowserRouter>
  );
}

function RequireLogin({ children }: { children: ReactNode }) {
  const session = useSession();
  const location = useLocation();
  if (!session) return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />;
  return children;
}

function PublicOnly({ children }: { children: ReactNode }) {
  const session = useSession();
  return session ? <Navigate to="/" replace /> : children;
}

/** The API checks roles too; this only hides screens that would answer 403. */
function Only({ roles, children }: { roles: Role[]; children: ReactNode }) {
  const session = useSession();
  if (session && roles.includes(session.role)) return children;
  return (
    <Card>
      <EmptyState
        icon={<ShieldX className="size-6" />}
        title="Not available for your role"
        action={
          <Link to="/">
            <Button variant="secondary">Back to the dashboard</Button>
          </Link>
        }
      >
        This screen is for {roles.join(', ').toLowerCase()} accounts. You are logged in as {session?.role.toLowerCase()}.
      </EmptyState>
    </Card>
  );
}

function NotFound() {
  return (
    <Card>
      <EmptyState
        icon={<ShieldX className="size-6" />}
        title="Page not found"
        action={
          <Link to="/">
            <Button variant="secondary">Back to the dashboard</Button>
          </Link>
        }
      />
    </Card>
  );
}
