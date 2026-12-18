# Load test (NFR-02, NFR-03)

[`payments.js`](payments.js) is a [k6](https://k6.io) script: bill payments (Quote, then Pay) at a fixed rate,
an equal mix of ElectroCo, AquaCo and TopUpNet (D-24). [`checks.sql`](checks.sql) checks the database afterwards:
final state of every payment, no double charge, no negative balance, every ledger transaction balanced.
k6 runs in Docker, so nothing is installed.

| Target | From |
|---|---|
| NFR-02: ≥ 100 payments/s for 60 s (6,000 payments), equal biller mix, 0 double charges, 0 negative balances | requirements §3.3, D-24 |
| NFR-03: one biller down for the whole run, the other billers' success rate within ±1% of the normal run | requirements §3.3, D-25 |

## How to run it

A separate stack, so it does not touch the one you work with (ports 7080, 7090, 7307):

```bash
API_PORT=7080 MOCK_BILLERS_PORT=7090 DB_PORT=7307 docker compose -p paylink-load up -d --build

# NFR-02: 1,500 customers are registered and topped up first (about a minute), then 100 payments/s for 60 s
docker run --rm -i --network paylink-load_default -e BASE_URL=http://api:8080 -e RUN_ID=21 \
  grafana/k6 run - < loadtest/payments.js

# NFR-03: the same, with ElectroCo down for the whole run (new RUN_ID: phones and accounts must be new)
docker run --rm -i --network paylink-load_default -e BASE_URL=http://api:8080 -e RUN_ID=22 -e ELECTROCO_DOWN=true \
  grafana/k6 run - < loadtest/payments.js

# 30 s later (TopUpNet's callbacks), check the database; set @run to the run's RUN_ID
(echo "SET @run='21';"; cat loadtest/checks.sql) | docker exec -i paylink-load-db-1 mysql -upaylink -ppaylink_dev paylink -t

docker compose -p paylink-load down -v
```

Settings (`-e NAME=value`): `BASE_URL`, `RATE` (payments per second, 100), `DURATION` (60s), `CUSTOMERS` (1500),
`RUN_ID` (two digits, new for every run on the same database), `ELECTROCO_DOWN` (false).

**Why 1,500 customers.** The fraud rules apply during a load test too: Velocity blocks a customer after more than
5 payments in 60 s, and a Basic customer may pay 5,000 a day. 6,000 payments over 1,500 customers is 4 each,
15 s apart, each customer topped up with 2,000.

**How ElectroCo is "down".** Every ElectroCo payment uses a meter ending in 913, which the mock never answers.
That is the harshest outage for PayLink: each ElectroCo payment holds a request for the 10 s live timeout
(`Billers:LiveTimeoutSeconds`) and then becomes Unknown, with the money still held (hard case #2).

**What a pass means.** k6's `dropped_iterations` is 0 (k6 always had a free virtual user, so the system kept up
with the rate), and every query in `checks.sql` after "1." returns no rows.

## Results (18 Dec 2026)

Machine: one laptop (Intel i7-11370H, 4 cores / 8 threads, 16 GB), Docker Desktop with 8 CPUs and 7.7 GB for
containers; k6 and the whole stack on the same machine. Settings as committed: MySQL `max-connections` 500,
API connection pool 400 (see *What the load test found* below). Each run: 1,500 new customers, then 100 payments/s
for 60 s, an equal mix of the three billers. Database checked 30 s after the run.

| | NFR-02 (run 32): all billers up | NFR-03 (run 31): ElectroCo down for the whole run |
|---|---|---|
| Payments started / dropped by k6 | 6,000 / **0** | 6,001 / **0** |
| HTTP errors | 0 of 16,500 | 0 of 16,502 |
| ElectroCo | 2,000 Completed; pay p95 3.27 s | 2,001 **Unknown, money held** (no answer, 10 s timeout); pay p95 10.47 s |
| AquaCo | **2,000 / 2,000 Completed (100%)**; pay p95 7.29 s | **2,000 / 2,000 Completed (100%)**; pay p95 4.48 s |
| TopUpNet | **2,000 / 2,000 Completed (100%)**; pay p95 2.87 s | **2,000 / 2,000 Completed (100%)**; pay p95 0.51 s |
| Double charges / negative balances / unbalanced transactions | **0 / 0 / 0** | **0 / 0 / 0** |

- **NFR-02 passes:** 100 payments/s held for 60 s (k6 never had to drop one), 0 double charges, 0 negative balances.
- **NFR-03 passes:** with ElectroCo down, AquaCo and TopUpNet stay at 100% success, the same as with all billers up
  (target: within ±1%). ElectroCo's payments wait for the 10 s timeout and become Unknown with the money held;
  the follow-up re-queries them later (hard case #2).
- AquaCo's pay time is mostly its own 3.9 s answer (`Mock:AquaCoDelayMilliseconds`). Times vary between runs on a
  laptop; the other billers were not slower with ElectroCo down (it does less database work while it waits).

## What the load test found

The first NFR-03 run, with the default settings and enough k6 virtual users, **failed**: the ElectroCo outage
spread to the other billers (24% of requests failed, AquaCo and TopUpNet took about 17 s, many payments stopped
at Initiated, 1,583 dropped). The API logged `All pooled connections are in use` thousands of times.

**Why.** Each module has its own `DbContext`. `PaymentService.CheckAndHoldAsync` opens a Payments transaction
(connection 1, with the payer lock) and, while it holds it, calls Fraud (connection 2) and the wallet hold in
Accounts (connection 3, its own transaction). So one payment needs up to three connections at once and takes them
one after another. With the default pool of 100, a burst can fill the pool with payments that each hold their
first connection and wait for a second one: nobody can go on until the 15 s connect timeout fails them. During
that run MySQL showed up to 85 connections *idle in an open transaction*, while its CPU was at 7% and no query
waited for a lock, so the database itself was not the bottleneck. The ElectroCo outage adds database work
(Unknown payments, follow-ups) and pushed the system over that edge. Money stayed correct: the checks found no
double charge and no negative balance even in the failed run.

**What we changed.** Configuration only: the API's pool is 400 (`Maximum Pool Size=400` in the connection
string) and MySQL allows 500 connections (`--max-connections=500` in `docker-compose.yml`). The results above
are with these settings.

**What is still true.** A bigger pool moves the edge; it does not remove it. The lasting fix is to stop holding a
connection while waiting for another one: for example, let only a limited number of payments run the
check-and-hold step at the same time (a semaphore below a third of the pool), or do the fraud check before the
payer lock is taken. Both change the payment flow, so we did not do them on the due date.

**Recovery after the outage is slow.** After the runs with ElectroCo down, the follow-up worker re-queried the
Unknown payments one at a time (about 0.5 per second, so 2,000 take about an hour), and the stalled-payment
recovery waited behind FundsHeld payments it sent to the silent ElectroCo, 10 s each. Nothing was lost: each of
those payments either had its money held or had moved none (`checks.sql` check 3).
