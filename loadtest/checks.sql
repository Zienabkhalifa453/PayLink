-- PayLink load test: checks after a run (NFR-02: 0 double charges, 0 negative balances).
-- Set @run to the RUN_ID of the k6 run first, for example:
--   docker exec -i paylink-load-db-1 mysql -upaylink -ppaylink_dev paylink -e "SET @run='42'; SOURCE /dev/stdin" < loadtest/checks.sql
-- (or paste it into any MySQL client after SET @run = '42';)
-- Wait about 30 s after k6 ends, so TopUpNet's callbacks have arrived.

-- The run's payments: the k6 script puts the run number right after each account's prefix.
DROP TEMPORARY TABLE IF EXISTS run_payments;
CREATE TEMPORARY TABLE run_payments AS
SELECT p.*
FROM payments_bill_payments p
WHERE p.account_number LIKE CONCAT('7', @run, '%') AND p.biller_code = 'electroco'
   OR p.account_number LIKE CONCAT('8', @run, '%') AND p.biller_code = 'aquaco'
   OR p.account_number LIKE CONCAT('012', @run, '%') AND p.biller_code = 'topupnet';

SELECT '1. Payments by biller and final state' AS `check`;
SELECT biller_code, status, COUNT(*) AS payments,
       MIN(created_at) AS first_created, MAX(created_at) AS last_created
FROM run_payments GROUP BY biller_code, status ORDER BY biller_code, status;

SELECT '2. Double charges: a payment with more than one transaction of the same type (expect no rows)' AS `check`;
SELECT e.payment_id, e.type, COUNT(DISTINCT e.transaction_id) AS transactions
FROM accounts_ledger_entries e JOIN run_payments p ON p.id = e.payment_id
GROUP BY e.payment_id, e.type HAVING COUNT(DISTINCT e.transaction_id) > 1;

SELECT '3. Customer money per payment matches its state (expect no rows)' AS `check`;
-- Completed: the customer paid the total. Failed or Refunded: the customer got everything back.
-- Initiated (not yet held, or the request stopped before the hold): no money moved.
-- Unknown, SentToBiller, FundsHeld: the total is held (available -total, held +total).
SELECT p.reference, p.status, p.total, SUM(e.amount) AS customer_net,
       SUM(CASE WHEN e.bucket = 'Held' THEN e.amount ELSE 0 END) AS customer_held
FROM run_payments p
JOIN accounts_wallets w ON w.owner_id = p.customer_id
LEFT JOIN accounts_ledger_entries e ON e.payment_id = p.id AND e.wallet_id = w.id
GROUP BY p.id, p.reference, p.status, p.total
HAVING NOT (
     (p.status = 'Completed' AND COALESCE(SUM(e.amount), 0) = -p.total AND COALESCE(SUM(CASE WHEN e.bucket = 'Held' THEN e.amount ELSE 0 END), 0) = 0)
  OR (p.status IN ('Failed', 'Refunded', 'Rejected', 'Initiated') AND COALESCE(SUM(e.amount), 0) = 0)
  OR (p.status IN ('Unknown', 'SentToBiller', 'FundsHeld') AND COALESCE(SUM(CASE WHEN e.bucket = 'Held' THEN e.amount ELSE 0 END), 0) = p.total)
);

SELECT '4. Negative balances in customer wallets (expect no rows)' AS `check`;
SELECT w.owner_id, e.bucket, SUM(e.amount) AS balance
FROM accounts_wallets w JOIN accounts_ledger_entries e ON e.wallet_id = w.id
WHERE w.owner_id IS NOT NULL
GROUP BY w.owner_id, e.bucket HAVING SUM(e.amount) < 0;

SELECT '5. Unbalanced ledger transactions, double entry (expect no rows)' AS `check`;
SELECT transaction_id, SUM(amount) AS total FROM accounts_ledger_entries
GROUP BY transaction_id HAVING SUM(amount) <> 0;
