// The API has no "my payments" list yet, so the browser remembers the payments it made.
// Rejected payments never touch the wallet, so the ledger alone would not show them.

const keyFor = (userId: string) => `paylink.payments.${userId}`;
const limit = 50;

export function rememberPayment(userId: string, paymentId: string) {
  const ids = recentPayments(userId).filter((id) => id !== paymentId);
  localStorage.setItem(keyFor(userId), JSON.stringify([paymentId, ...ids].slice(0, limit)));
}

export function recentPayments(userId: string): string[] {
  try {
    const ids = JSON.parse(localStorage.getItem(keyFor(userId)) ?? '[]');
    return Array.isArray(ids) ? ids.filter((id): id is string => typeof id === 'string') : [];
  } catch {
    return [];
  }
}
