// PayLink load test (NFR-02, NFR-03): bill payments at a fixed rate against the mock billers.
//
// Runs with k6 in Docker, no install needed (see loadtest/README.md):
//   docker run --rm -i --network host -e BASE_URL=http://localhost:7080 grafana/k6 run - < loadtest/payments.js
//
// One iteration = one payment: a Quote, then Pay with an Idempotency-Key. Billers in an equal mix (D-24):
// iteration i goes to ElectroCo, AquaCo or TopUpNet by i % 3.
//
// Fraud rules shape the setup: Velocity blocks a customer after more than 5 payments in 60 s, and Basic
// customers may pay 5,000 a day. So setup registers CUSTOMERS customers (default 1,500) and tops each up with
// 2,000. With 6,000 payments each customer pays 4 times, 15 s apart, which stays under both rules.
//
// ELECTROCO_DOWN=true (NFR-03): every ElectroCo payment uses a meter ending 913, which the mock never answers.
// ElectroCo is then down for the whole run: each of its payments waits for the 10 s live timeout and becomes
// Unknown. AquaCo and TopUpNet must keep their success rate.

import http from 'k6/http';
import { check } from 'k6';
import exec from 'k6/execution';
import { Counter, Trend } from 'k6/metrics';

const BASE = (__ENV.BASE_URL || 'http://localhost:5080').replace(/\/$/, '');
const CUSTOMERS = Number(__ENV.CUSTOMERS || 1500);
const RATE = Number(__ENV.RATE || 100);
const DURATION = __ENV.DURATION || '60s';
const ELECTROCO_DOWN = __ENV.ELECTROCO_DOWN === 'true';
// Phones, meters and accounts must be new in every run: a 2-digit run number goes into each of them.
const RUN = String(__ENV.RUN_ID || Math.floor(Math.random() * 100)).padStart(2, '0').slice(-2);
const PASSWORD = 'Load#Test2026';
const TOP_UP = 2000;

const SERVICES = {
  electroco: '5e000000-0000-4000-8000-000000000001',
  aquaco: '5e000000-0000-4000-8000-000000000002',
  topupnet: '5e000000-0000-4000-8000-000000000003',
};
const BILLERS = ['electroco', 'aquaco', 'topupnet'];
const OUTCOMES = ['completed', 'processing', 'not_paid', 'error'];

// One counter per biller and outcome, so the summary shows the success rate of each biller.
const counters = {};
for (const biller of BILLERS) {
  for (const outcome of OUTCOMES) {
    counters[`${biller}_${outcome}`] = new Counter(`pay_${biller}_${outcome}`);
  }
}
const payDuration = new Trend('pay_duration', true);

export const options = {
  setupTimeout: '20m',
  scenarios: {
    payments: {
      executor: 'constant-arrival-rate',
      rate: RATE,
      timeUnit: '1s',
      duration: DURATION,
      // Enough virtual users from the start: with ElectroCo down, each of its payments holds one for 10 s
      // (about 330 at once), and AquaCo's slow answers hold about 270 more. Too few, and k6 itself drops payments.
      preAllocatedVUs: 1200,
      maxVUs: 2000,
    },
  },
  // NFR-02: the rate is held when k6 never has to drop an iteration (no free VU means the system is too slow).
  // The per-biller pay_duration lines are there to be printed: they show whether one biller slows the others.
  thresholds: {
    dropped_iterations: ['count==0'],
    'checks{step:quote}': ['rate>0.99'],
    'pay_duration{biller:electroco}': ['max>=0'],
    'pay_duration{biller:aquaco}': ['max>=0'],
    'pay_duration{biller:topupnet}': ['max>=0'],
  },
  summaryTrendStats: ['avg', 'p(50)', 'p(95)', 'p(99)', 'max'],
};

const json = (token, key) => {
  const headers = { 'Content-Type': 'application/json' };
  if (token) headers.Authorization = `Bearer ${token}`;
  if (key) headers['Idempotency-Key'] = key;
  return { headers };
};

const uuid = () =>
  'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (c) => {
    const r = (Math.random() * 16) | 0;
    return (c === 'x' ? r : (r & 0x3) | 0x8).toString(16);
  });

// 015 + run (2) + customer (5) + 7: never ends in 0991-0993, the mock SMS/push failure scenarios.
const customerPhone = (c) => `015${RUN}${String(c).padStart(5, '0')}7`;

function inBatches(items, size, makeRequest) {
  const responses = [];
  for (let start = 0; start < items.length; start += size) {
    responses.push(...http.batch(items.slice(start, start + size).map(makeRequest)));
  }
  return responses;
}

export function setup() {
  const ids = Array.from({ length: CUSTOMERS }, (_, c) => c);

  const registered = inBatches(ids, 50, (c) => [
    'POST', `${BASE}/api/accounts/register`,
    JSON.stringify({ phone: customerPhone(c), name: `Load customer ${c}`, password: PASSWORD }), json(),
  ]);
  const registerFailures = registered.filter((r) => r.status !== 201 && r.status !== 200).length;
  if (registerFailures > 0) {
    exec.test.abort(`${registerFailures} registrations failed, first: ${registered.find((r) => r.status >= 300).body}`);
  }

  const logins = inBatches(ids, 50, (c) => [
    'POST', `${BASE}/api/accounts/login`, JSON.stringify({ phone: customerPhone(c), password: PASSWORD }), json(),
  ]);
  const tokens = logins.map((r) => (r.status === 200 ? r.json('accessToken') : null));
  if (tokens.some((t) => !t)) {
    exec.test.abort(`${tokens.filter((t) => !t).length} logins failed`);
  }

  const topUps = inBatches(ids, 50, (c) => [
    'POST', `${BASE}/api/accounts/me/wallet/top-ups`, JSON.stringify({ amount: TOP_UP }), json(tokens[c], uuid()),
  ]);
  const topUpFailures = topUps.filter((r) => r.status >= 300).length;
  if (topUpFailures > 0) {
    exec.test.abort(`${topUpFailures} top-ups failed, first: ${topUps.find((r) => r.status >= 300).body}`);
  }

  console.log(`run ${RUN}: ${CUSTOMERS} customers registered and topped up with ${TOP_UP}; ElectroCo down: ${ELECTROCO_DOWN}`);
  return { tokens };
}

function fieldsFor(biller, i) {
  const n = String(i).padStart(6, '0');
  if (biller === 'electroco') {
    // 11 digits: 7 + run + iteration + ending. 000 = answers at once; 913 = never answers (down).
    return { meterNumber: `7${RUN}${n.slice(-5)}${ELECTROCO_DOWN ? '913' : '000'}` };
  }
  if (biller === 'aquaco') {
    // 10 digits, ending in 5: never 201 or 299, the mock's "account closed" and "unknown fault" scenarios.
    return { accountNumber: `8${RUN}${n.slice(-6)}5` };
  }
  return { phoneNumber: `012${RUN}${n.slice(-5)}5` }; // 11 digits; ends in 5, so never 0096-0099 (mock scenarios)
}

export default function (data) {
  const i = exec.scenario.iterationInTest;
  const biller = BILLERS[i % 3];
  const token = data.tokens[i % data.tokens.length];

  const quote = http.post(
    `${BASE}/api/payments/quotes`,
    JSON.stringify({ serviceId: SERVICES[biller], fields: fieldsFor(biller, i), amount: biller === 'topupnet' ? 20 : null }),
    Object.assign(json(token), { tags: { step: 'quote', biller } }),
  );
  if (!check(quote, { 'quote created': (r) => r.status === 201 }, { step: 'quote', biller })) {
    counters[`${biller}_error`].add(1);
    return;
  }

  const pay = http.post(
    `${BASE}/api/payments`,
    JSON.stringify({ quoteId: quote.json('quoteId') }),
    Object.assign(json(token, uuid()), { tags: { step: 'pay', biller }, timeout: '60s' }),
  );
  payDuration.add(pay.timings.duration, { biller });

  // 200 Completed; 202 accepted and still being processed (TopUpNet callback, Unknown); 422 not paid.
  const outcome = pay.status === 200 ? 'completed' : pay.status === 202 ? 'processing' : pay.status === 422 ? 'not_paid' : 'error';
  counters[`${biller}_${outcome}`].add(1);
  check(pay, { 'pay answered (200/202/422)': (r) => [200, 202, 422].includes(r.status) }, { step: 'pay', biller });
}
