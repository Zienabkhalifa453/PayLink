import { sessionStore } from './session';
import type {
  AdjustmentReceipt,
  AmountEntry,
  AuditLine,
  BillerCategory,
  BillerView,
  HealthReport,
  NotificationView,
  ReconciliationRunSummary,
  ReconciliationRunView,
  VelocityBlockView,
  LedgerLine,
  LoginResponse,
  PaymentView,
  Problem,
  QuoteView,
  ServiceView,
  SystemInfo,
  TopUpReceipt,
  UserProfile,
  WalletBalance,
} from './types';

/** A failed API call, with the error code the API sent (INSUFFICIENT_FUNDS, VALIDATION_ERROR, ...). */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly problem: Problem;

  constructor(status: number, problem: Problem) {
    super(problem.detail ?? problem.title ?? `The request failed (HTTP ${status}).`);
    this.name = 'ApiError';
    this.status = status;
    this.problem = problem;
    this.code = problem.code ?? problem.title ?? `HTTP_${status}`;
  }
}

interface RequestOptions {
  body?: unknown;
  idempotencyKey?: string;
  /** Don't send the token, and don't log out on 401 (login, register). */
  anonymous?: boolean;
}

const unreachable: Problem = {
  code: 'API_UNREACHABLE',
  title: 'API_UNREACHABLE',
  detail: 'No answer from the PayLink API. Is it running on http://localhost:5080?',
};

/** Longer than the biller's 10 s answer window, so a slow payment still gets its 202. */
const timeoutMs = 30_000;

const timedOut: Problem = {
  code: 'API_TIMEOUT',
  title: 'API_TIMEOUT',
  detail:
    'The PayLink API did not answer within 30 seconds. If it runs in Visual Studio, check that it is not paused at a breakpoint or exception.',
};

async function send(method: string, path: string, options: RequestOptions = {}): Promise<Response> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (options.body !== undefined) headers['Content-Type'] = 'application/json';
  if (options.idempotencyKey) headers['Idempotency-Key'] = options.idempotencyKey;

  const session = options.anonymous ? null : sessionStore.get();
  if (session) headers.Authorization = `Bearer ${session.accessToken}`;

  let response: Response;
  try {
    response = await fetch(path, {
      method,
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      signal: AbortSignal.timeout(timeoutMs),
    });
  } catch (error) {
    // A retry of a payment is safe: it reuses the same Idempotency-Key.
    throw new ApiError(0, error instanceof DOMException && error.name === 'TimeoutError' ? timedOut : unreachable);
  }

  // The token expired or is no longer valid: go back to the login page.
  if (response.status === 401 && session) sessionStore.set(null);
  return response;
}

async function readProblem(response: Response): Promise<Problem> {
  const text = await response.text();
  try {
    return JSON.parse(text) as Problem;
  } catch {
    // The Vite proxy answers 5xx with no JSON when the API is down.
    return response.status >= 500 ? unreachable : { title: response.statusText || `HTTP ${response.status}` };
  }
}

async function request<T>(method: string, path: string, options?: RequestOptions): Promise<T> {
  const response = await send(method, path, options);
  if (!response.ok) throw new ApiError(response.status, await readProblem(response));
  if (response.status === 204) return undefined as T;
  const text = await response.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

/** A fresh Idempotency-Key. Keep it for retries of the same action (D-08). */
export const newIdempotencyKey = () => crypto.randomUUID();

/** What POST /api/payments said: 200 done, 202 being processed, 422 not paid. */
export interface PayOutcome {
  kind: 'completed' | 'processing' | 'failed';
  httpStatus: number;
  payment: PaymentView;
}

export interface FieldDefinition {
  key: string;
  label: string;
  pattern: string;
}

export interface ServiceDefinition {
  name: string;
  amountEntry: AmountEntry;
  minAmount: number;
  maxAmount: number;
  fields: FieldDefinition[];
  reason?: string;
}

export const api = {
  // --- Accounts ------------------------------------------------------------
  login: (phone: string, password: string) =>
    request<LoginResponse>('POST', '/api/accounts/login', { body: { phone, password }, anonymous: true }),

  register: (name: string, phone: string, password: string) =>
    request<UserProfile>('POST', '/api/accounts/register', { body: { name, phone, password }, anonymous: true }),

  me: () => request<UserProfile>('GET', '/api/accounts/me'),

  myWallet: () => request<WalletBalance>('GET', '/api/accounts/me/wallet'),

  wallet: (userId: string) => request<WalletBalance>('GET', `/api/accounts/${userId}/wallet`),

  entries: (userId: string, skip = 0, take = 50) =>
    request<LedgerLine[]>('GET', `/api/accounts/${userId}/wallet/entries?skip=${skip}&take=${take}`),

  cardTopUp: (amount: number, idempotencyKey: string) =>
    request<TopUpReceipt>('POST', '/api/accounts/me/wallet/top-ups', { body: { amount }, idempotencyKey }),

  agentTopUp: (customerPhone: string, amount: number, idempotencyKey: string) =>
    request<TopUpReceipt>('POST', '/api/accounts/agent/top-ups', { body: { customerPhone, amount }, idempotencyKey }),

  findUser: (phone: string) => request<UserProfile>('GET', `/api/accounts?phone=${encodeURIComponent(phone)}`),

  block: (userId: string, reason: string) =>
    request<UserProfile>('POST', `/api/accounts/${userId}/block`, { body: { reason } }),

  unblock: (userId: string, reason: string) =>
    request<UserProfile>('POST', `/api/accounts/${userId}/unblock`, { body: { reason } }),

  verify: (userId: string, reason: string) =>
    request<UserProfile>('POST', `/api/accounts/${userId}/verify`, { body: { reason } }),

  adjust: (userId: string, amount: number, reason: string, idempotencyKey: string) =>
    request<AdjustmentReceipt>('POST', `/api/accounts/${userId}/wallet/adjustments`, {
      body: { amount, reason },
      idempotencyKey,
    }),

  audit: (subjectId: string | undefined, take: number) =>
    request<AuditLine[]>(
      'GET',
      `/api/accounts/audit?take=${take}${subjectId ? `&subjectId=${encodeURIComponent(subjectId)}` : ''}`,
    ),

  createAgent: (body: { phone: string; name: string; password: string; shopName: string }) =>
    request<UserProfile>('POST', '/api/accounts/agents', { body }),

  // --- Catalog -------------------------------------------------------------
  billers: (includeDisabled = false) =>
    request<BillerView[]>('GET', `/api/catalog/billers${includeDisabled ? '?includeDisabled=true' : ''}`),

  service: (serviceId: string) => request<ServiceView>('GET', `/api/catalog/services/${serviceId}`),

  addBiller: (body: {
    code: string;
    name: string;
    category: BillerCategory;
    services: ServiceDefinition[];
    enabled: boolean;
    reason?: string;
  }) => request<BillerView>('POST', '/api/catalog/billers', { body }),

  updateBiller: (code: string, body: { name?: string; enabled?: boolean; reason?: string }) =>
    request<BillerView>('PATCH', `/api/catalog/billers/${encodeURIComponent(code)}`, { body }),

  addService: (billerCode: string, body: ServiceDefinition) =>
    request<ServiceView>('POST', `/api/catalog/billers/${encodeURIComponent(billerCode)}/services`, { body }),

  updateService: (
    serviceId: string,
    body: { name?: string; minAmount?: number; maxAmount?: number; enabled?: boolean; reason?: string },
  ) => request<ServiceView>('PATCH', `/api/catalog/services/${serviceId}`, { body }),

  // --- Payments ------------------------------------------------------------
  quote: (serviceId: string, fields: Record<string, string>, amount?: number) =>
    request<QuoteView>('POST', '/api/payments/quotes', { body: { serviceId, fields, amount } }),

  async pay(quoteId: string, idempotencyKey: string): Promise<PayOutcome> {
    const response = await send('POST', '/api/payments', { body: { quoteId }, idempotencyKey });
    if (response.status === 200 || response.status === 202) {
      return {
        kind: response.status === 200 ? 'completed' : 'processing',
        httpStatus: response.status,
        payment: (await response.json()) as PaymentView,
      };
    }

    const problem = await readProblem(response);
    if (response.status === 422 && typeof problem.paymentId === 'string') {
      return { kind: 'failed', httpStatus: 422, payment: await api.payment(problem.paymentId) };
    }

    throw new ApiError(response.status, problem);
  },

  payment: (paymentId: string) => request<PaymentView>('GET', `/api/payments/${paymentId}`),

  // --- Fraud, notifications, reconciliation (steps 8-10) ----------------------
  velocityBlock: (customerId: string) =>
    request<VelocityBlockView>('GET', `/api/fraud/customers/${customerId}/velocity-block`),

  notifications: (paymentId: string) =>
    request<NotificationView[]>('GET', `/api/notifications?paymentId=${encodeURIComponent(paymentId)}`),

  myNotifications: () => request<NotificationView[]>('GET', '/api/notifications/me'),

  reconcile: (billerCode: string, date: string) =>
    request<ReconciliationRunView>('POST', '/api/reconciliation/runs', { body: { billerCode, date } }),

  reconciliationRuns: () => request<ReconciliationRunSummary[]>('GET', '/api/reconciliation/runs'),

  reconciliationRun: (runId: string) => request<ReconciliationRunView>('GET', `/api/reconciliation/runs/${runId}`),

  // --- System --------------------------------------------------------------
  systemInfo: () => request<SystemInfo>('GET', '/api/system/info', { anonymous: true }),

  /** Health answers 503 with the same JSON when a check fails, so read the body either way. */
  async health(kind: 'live' | 'ready'): Promise<HealthReport> {
    const response = await send('GET', `/health/${kind}`, { anonymous: true });
    try {
      return (await response.json()) as HealthReport;
    } catch {
      throw new ApiError(response.status, unreachable);
    }
  },
};
