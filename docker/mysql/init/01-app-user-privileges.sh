#!/bin/sh
# Runs once, when the MySQL container creates a new, empty data volume (docker-entrypoint-initdb.d).
#
# The ledger and audit tables are append-only. Triggers refuse UPDATE and DELETE, but MySQL cannot
# stop TRUNCATE with a trigger. TRUNCATE needs the DROP privilege, so the application user does not
# get it: the API (or anyone with its password) cannot empty those tables.
# A future migration that drops a table must be run by an administrator.
set -e
MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql --protocol=socket -uroot \
  -e "REVOKE DROP ON \`$MYSQL_DATABASE\`.* FROM '$MYSQL_USER'@'%';"
