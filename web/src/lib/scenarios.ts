// The mock billers (mocks/PayLink.MockBillers) choose their behaviour from the end of the number you pay.
// These presets fill the form so every hard case can be tried from the UI.

export type ScenarioTone = 'success' | 'warning' | 'danger' | 'neutral';

export interface Scenario {
  value: string;
  /** For services where the customer types the amount. */
  amount?: number;
  title: string;
  outcome: string;
  tone: ScenarioTone;
}

export const scenariosByBiller: Record<string, Scenario[]> = {
  ELECTROCO: [
    {
      value: '01234567890',
      title: 'Normal bill',
      outcome: 'Bill 350.00 + fee 2.50. The biller answers at once: Completed.',
      tone: 'success',
    },
    {
      value: '01234567912',
      title: 'Slow biller (hard case #2)',
      outcome: 'No answer within 10 s: "being processed" (Unknown). The late answer at ~12 s completes it.',
      tone: 'warning',
    },
    {
      value: '01234567913',
      title: 'Paid, but never answers',
      outcome: 'Unknown after 10 s. The re-query ~1 min later finds PAID: Completed.',
      tone: 'warning',
    },
    {
      value: '01234567914',
      title: 'Refused, but never answers',
      outcome: 'Unknown after 10 s. The re-query ~1 min later finds REFUSED: money returned.',
      tone: 'danger',
    },
    {
      value: '01234567915',
      title: 'Silent biller',
      outcome: 'Stays Unknown: every re-query (1, 5, 15 min) times out. Reconciliation must settle it.',
      tone: 'neutral',
    },
    {
      value: '01234567999',
      title: 'Meter disconnected',
      outcome: 'Refused with E-41: METER_DISCONNECTED. The held money is returned.',
      tone: 'danger',
    },
    {
      value: '00000000000',
      title: 'Unknown meter',
      outcome: 'The quote fails: the biller has no bill for this meter.',
      tone: 'danger',
    },
  ],
  AQUACO: [
    {
      value: '1234567890',
      title: 'Normal bill (slow XML)',
      outcome: 'Bill 200.00 + fee 2.50. AquaCo answers after ~3.9 s: Completed.',
      tone: 'success',
    },
    {
      value: '1234567201',
      title: 'Account closed',
      outcome: 'Refused with AQ-201: ACCOUNT_CLOSED. The held money is returned.',
      tone: 'danger',
    },
    {
      value: '1234567299',
      title: 'Unmapped error code',
      outcome: 'Refused with AQ-299, which has no mapping: BILLER_REFUSED. Money returned.',
      tone: 'danger',
    },
  ],
  TOPUPNET: [
    {
      value: '01012345678',
      amount: 50,
      title: 'Normal top-up',
      outcome: 'Accepted, then a signed callback after ~2 s: Completed.',
      tone: 'success',
    },
    {
      value: '01012340099',
      amount: 50,
      title: 'Rejected by callback',
      outcome: 'The callback says FAILED (TN-17): TOPUP_REJECTED. Money returned.',
      tone: 'danger',
    },
    {
      value: '01012340098',
      amount: 50,
      title: 'Duplicate callback',
      outcome: 'SUCCESS arrives twice: completed once, the repeat is logged as DUPLICATE.',
      tone: 'warning',
    },
    {
      value: '01012340097',
      amount: 50,
      title: 'Conflicting callbacks',
      outcome: 'SUCCESS then FAILED: the first answer wins (D-23), the second is a CONFLICT.',
      tone: 'warning',
    },
    {
      value: '01012340096',
      amount: 50,
      title: 'No callback',
      outcome: 'Stays "being processed" until the 30-minute callback timeout.',
      tone: 'neutral',
    },
  ],
};
