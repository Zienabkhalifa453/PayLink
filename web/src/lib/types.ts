// The PayLink API's JSON shapes. Field names are camelCase, enums travel as their C# names.

export type Role = 'CUSTOMER' | 'AGENT' | 'SUPPORT' | 'ADMIN';

export interface LoginResponse {
  accessToken: string;
  expiresAt: string;
  userId: string;
  role: Role;
}

export type VerificationLevel = 'Basic' | 'Verified';

export interface UserProfile {
  id: string;
  phone: string;
  name: string;
  role: Role;
  verificationLevel: VerificationLevel | null;
  shopName: string | null;
  blocked: boolean;
  createdAt: string;
}

export interface WalletBalance {
  userId: string;
  available: number;
  held: number;
  currency: string;
}

export type LedgerEntryType =
  | 'TopUp'
  | 'Hold'
  | 'Release'
  | 'Charge'
  | 'FeeIncome'
  | 'Commission'
  | 'CommissionReversal'
  | 'Reversal'
  | 'Adjustment';

export interface LedgerLine {
  reference: string;
  type: LedgerEntryType;
  bucket: 'Available' | 'Held';
  /** Signed: positive adds to the bucket, negative takes from it. */
  amount: number;
  paymentId: string | null;
  createdAt: string;
}

export interface TopUpReceipt {
  topUpId: string;
  reference: string;
  userId: string;
  amount: number;
  method: 'Card' | 'AgentCash';
  availableAfter: number;
  createdAt: string;
}

export interface AdjustmentReceipt {
  reference: string;
  userId: string;
  amount: number;
  availableAfter: number;
  createdAt: string;
}

export interface AuditLine {
  id: string;
  actorId: string | null;
  action: string;
  subjectId: string | null;
  reason: string;
  details: string | null;
  at: string;
}

export type BillerCategory = 'Electricity' | 'Water' | 'Mobile' | 'Internet';
export const billerCategories: BillerCategory[] = ['Electricity', 'Water', 'Mobile', 'Internet'];

export type AmountEntry = 'BillerSetsAmount' | 'CustomerEntersAmount';

export interface ServiceField {
  key: string;
  label: string;
  pattern: string;
}

export interface ServiceView {
  id: string;
  billerCode: string;
  billerName: string;
  name: string;
  category: BillerCategory;
  amountEntry: AmountEntry;
  minAmount: number;
  maxAmount: number;
  enabled: boolean;
  fields: ServiceField[];
}

export interface BillerView {
  id: string;
  code: string;
  name: string;
  category: BillerCategory;
  enabled: boolean;
  services: ServiceView[];
}

export interface QuoteView {
  quoteId: string;
  serviceId: string;
  billerCode: string;
  billerName: string;
  serviceName: string;
  category: BillerCategory;
  accountNumber: string;
  amount: number;
  fee: number;
  total: number;
  currency: string;
  expiresAt: string;
}

export type PaymentStatus =
  | 'Initiated'
  | 'FundsHeld'
  | 'SentToBiller'
  | 'Completed'
  | 'Failed'
  | 'Unknown'
  | 'Rejected'
  | 'Refunded';

export interface PaymentStatusChange {
  from: PaymentStatus | null;
  to: PaymentStatus;
  at: string;
  reason: string | null;
}

export interface PaymentView {
  paymentId: string;
  customerId: string;
  reference: string;
  status: PaymentStatus;
  message: string;
  billerCode: string;
  accountNumber: string;
  amount: number;
  fee: number;
  total: number;
  failureCode: string | null;
  failureReason: string | null;
  billerReference: string | null;
  createdAt: string;
  updatedAt: string;
  history: PaymentStatusChange[];
  failed: boolean;
}

export interface HealthReport {
  status: string;
  durationMs: number;
  checks: { name: string; status: string; description: string | null; durationMs: number }[];
}

export interface SystemInfo {
  service: string;
  version: string | null;
  environment: string;
  modules: { name: string; displayName: string }[];
}

/** RFC 7807 problem body the API returns for every failure. */
export interface Problem {
  status?: number;
  title?: string;
  detail?: string;
  code?: string;
  [extension: string]: unknown;
}

// --- Steps 8-10: velocity block, notifications, reconciliation ---------------

export interface VelocityBlockView {
  customerId: string;
  blocked: boolean;
  blockedUntil: string | null;
}

export type NotificationStatus = 'Pending' | 'Delivered' | 'Undelivered';

export interface NotificationView {
  id: string;
  paymentId: string;
  channel: 'Sms' | 'Push';
  recipient: string;
  title: string;
  text: string;
  status: NotificationStatus;
  attempts: number;
  nextAttemptAt: string | null;
  lastError: string | null;
  createdAt: string;
  deliveredAt: string | null;
}

export type RunStatus = 'Waiting' | 'Completed' | 'FileMissing';

export interface ReconciliationFindingView {
  type: string;
  reference: string | null;
  paymentId: string | null;
  payLinkStatus: string | null;
  payLinkAmount: number | null;
  billerAmount: number | null;
  billerReference: string | null;
  outcome: string | null;
}

export interface ReconciliationRunView {
  id: string;
  billerCode: string;
  businessDate: string;
  status: RunStatus;
  startedAt: string;
  checkedAt: string;
  finishedAt: string | null;
  fileLines: number;
  matched: number;
  findings: ReconciliationFindingView[];
}

export interface ReconciliationRunSummary {
  id: string;
  billerCode: string;
  businessDate: string;
  status: RunStatus;
  startedAt: string;
  fileLines: number;
  matched: number;
  findingCount: number;
}
