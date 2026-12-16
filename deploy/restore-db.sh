#!/usr/bin/env bash
# Restores a database backup taken by deploy.sh (use after a bad migration; see the runbook).
#
#   deploy/restore-db.sh <backup.sql.gz> --yes
#
# The backup DROPS and recreates the database, so every change made after the backup is lost.
# The api is stopped during the restore and started again afterwards, then health-checked.
# Run deploy/rollback.sh FIRST if the running app version needs the newer schema to go away.

set -euo pipefail
# shellcheck source=deploy/lib.sh
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

[ $# -eq 2 ] && [ "$2" = "--yes" ] || die "Usage: deploy/restore-db.sh <backup.sql.gz> --yes   (backups: $BACKUP_DIR)"
FILE="$1"
[ -f "$FILE" ] || die "No such file: $FILE"
gzip -t "$FILE" || die "$FILE is not a valid gzip file"

acquire_lock
TAG="$(read_state current)"
[ -n "$TAG" ] || die "Nothing deployed in '$DEPLOY_PROJECT' (no $STATE_DIR/current)."
export IMAGE_TAG="$TAG"
[ -n "$(compose ps --status running -q db)" ] || die "The db container of '$DEPLOY_PROJECT' is not running."

log "Stopping the api of '$DEPLOY_PROJECT'"
compose stop api
log "Restoring $FILE"
gzip -dc "$FILE" | compose exec -T db sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" exec mysql -uroot'
record restored "$(basename "$FILE")"
log "Starting the api ($TAG) again"
compose start api
wait_healthy "$TAG" || die "The api is not healthy after the restore. Check: docker compose -p $DEPLOY_PROJECT logs api"
log "Database restored and api healthy."
