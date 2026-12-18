#!/usr/bin/env bash
# Shared helpers for deploy.sh, rollback.sh and restore-db.sh. Sourced, not run directly.
#
# Settings (environment variables; all optional):
#   DEPLOY_PROJECT    compose project of the deployed environment   (default: paylink-staging)
#   DEPLOY_ROOT       where state, backups and the env file live      (default: $HOME/.paylink-deploy)
#   DEPLOY_ENV_FILE   KEY=value file with ports and secrets           (default: $DEPLOY_ROOT/$DEPLOY_PROJECT.env)
#   HEALTH_TIMEOUT    seconds to wait for /health/ready               (default: 180)
#   HEALTH_HOST       host the API port is published on               (default: localhost)
#   BACKUP_KEEP       database backups to keep                        (default: 5)
#
# State lives OUTSIDE the git checkout on purpose: actions/checkout deletes untracked and ignored
# files in the workspace, so a state file inside the repository would be lost between CI runs.

set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DEPLOY_PROJECT="${DEPLOY_PROJECT:-paylink-staging}"
DEPLOY_ROOT="${DEPLOY_ROOT:-$HOME/.paylink-deploy}"
DEPLOY_ENV_FILE="${DEPLOY_ENV_FILE:-$DEPLOY_ROOT/$DEPLOY_PROJECT.env}"
STATE_DIR="$DEPLOY_ROOT/$DEPLOY_PROJECT"
BACKUP_DIR="$STATE_DIR/backups"
HEALTH_TIMEOUT="${HEALTH_TIMEOUT:-180}"
HEALTH_HOST="${HEALTH_HOST:-localhost}"
BACKUP_KEEP="${BACKUP_KEEP:-5}"

log() { printf '[deploy %s] %s\n' "$(date -u +%H:%M:%S)" "$*"; }
err() {
  printf '[deploy %s] ERROR: %s\n' "$(date -u +%H:%M:%S)" "$*" >&2
  if [ "${GITHUB_ACTIONS:-}" = "true" ]; then printf '::error::%s\n' "$*"; fi
}
die() { err "$*"; exit 1; }

# Loads KEY=value lines. A variable already set (non-empty) in the environment wins over the file,
# the file wins over the defaults below: the same order docker compose itself uses.
load_env_file() {
  local line key val
  while IFS= read -r line || [ -n "$line" ]; do
    line="${line%$'\r'}"
    case "$line" in '' | '#'*) continue ;; esac
    key="${line%%=*}"
    val="${line#*=}"
    [[ "$key" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]] || continue
    if [[ "$val" =~ ^\"(.*)\"$ || "$val" =~ ^\'(.*)\'$ ]]; then val="${BASH_REMATCH[1]}"; fi
    if [ -z "${!key:-}" ]; then export "$key=$val"; fi
  done <"$1"
}

mkdir -p "$STATE_DIR" "$BACKUP_DIR"
if [ -f "$DEPLOY_ENV_FILE" ]; then
  load_env_file "$DEPLOY_ENV_FILE"
  COMPOSE_ENV_FILE="$DEPLOY_ENV_FILE"
else
  # An empty env file stops compose from reading a developer's .env in the repository root.
  COMPOSE_ENV_FILE="$STATE_DIR/empty.env"
  : >"$COMPOSE_ENV_FILE"
fi

# Different host ports from the local dev stack (5080/5090/3307), so both can run on one machine.
export API_PORT="${API_PORT:-6080}"
export MOCK_BILLERS_PORT="${MOCK_BILLERS_PORT:-6090}"
export DB_PORT="${DB_PORT:-6307}"

compose() {
  (cd "$REPO_ROOT" && docker compose -p "$DEPLOY_PROJECT" -f docker-compose.yml --env-file "$COMPOSE_ENV_FILE" "$@")
}

validate_tag() {
  [[ "$1" =~ ^[A-Za-z0-9][A-Za-z0-9_.-]{0,127}$ ]] || die "Not a valid image tag: '$1'"
}

read_state() { if [ -f "$STATE_DIR/$1" ]; then tr -d '\r\n' <"$STATE_DIR/$1"; fi; }
write_state() { printf '%s\n' "$2" >"$STATE_DIR/$1"; }
record() { printf '%s %-10s %s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$1" "$2" >>"$STATE_DIR/history.log"; }

# One deploy or rollback at a time on this machine (CI also serialises with a concurrency group).
acquire_lock() {
  if ! mkdir "$STATE_DIR/lock" 2>/dev/null; then
    die "Another deploy is running (lock: $STATE_DIR/lock). If none is, delete that folder and retry."
  fi
  trap 'rmdir "$STATE_DIR/lock" 2>/dev/null || true' EXIT
}

images_exist() {
  docker image inspect "paylink/api:$1" "paylink/mock-billers:$1" >/dev/null 2>&1
}

# True when the service's container runs the image that paylink/<service>:<tag> points to NOW. Compared by
# image id, not by name: deploying the same tag again (a re-run, or a tag pushed again) rebuilds it, and the
# name then points to a new image while the running container still has the old one.
runs_tag_image() {
  local service="$1" tag="$2" cid want have
  cid="$(compose ps -q "$service" 2>/dev/null || true)"
  [ -n "$cid" ] || return 1
  want="$(docker image inspect -f '{{.Id}}' "paylink/$service:$tag" 2>/dev/null)" || return 1
  have="$(docker inspect -f '{{.Image}}' "$cid" 2>/dev/null)" || return 1
  [ "$want" = "$have" ]
}

known_tags() {
  docker image ls paylink/api --format '{{.Tag}}' | grep -v '^<none>$' | tr '\n' ' '
}

# mysqldump of the deployed database before switching versions; keeps the newest $BACKUP_KEEP.
# Skipped on the first deploy (no database yet). A failed backup stops the deploy.
backup_db() {
  if [ -z "$(compose ps --status running -q db 2>/dev/null)" ]; then
    log "No running database in '$DEPLOY_PROJECT' yet (first deploy): no backup needed."
    return 0
  fi
  local file
  file="$BACKUP_DIR/$(date -u +%Y%m%dT%H%M%SZ)-before-$1.sql.gz"
  log "Backing up the database to $file"
  # Root password and database name come from the db container's own environment.
  if ! compose exec -T db sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" exec mysqldump -uroot --single-transaction --routines --triggers --no-tablespaces --add-drop-database --databases "$MYSQL_DATABASE"' |
    gzip >"$file.tmp"; then
    rm -f "$file.tmp"
    die "Database backup failed: nothing was changed. Fix the backup or the db container and retry."
  fi
  mv "$file.tmp" "$file"
  log "Backup done ($(wc -c <"$file" | tr -d ' ') bytes)."
  local old
  # shellcheck disable=SC2012  # file names are generated above: no spaces or newlines
  ls -1t "$BACKUP_DIR"/*.sql.gz 2>/dev/null | tail -n "+$((BACKUP_KEEP + 1))" | while IFS= read -r old; do
    log "Deleting old backup $(basename "$old")"
    rm -f "$old"
  done
}

# Waits until the API answers /health/ready (database reachable) from the expected image.
wait_healthy() {
  local tag="$1" url="http://$HEALTH_HOST:$API_PORT/health/ready"
  local deadline=$((SECONDS + HEALTH_TIMEOUT)) next_note=$((SECONDS + 15)) body image cid status
  log "Waiting up to ${HEALTH_TIMEOUT}s for $url"
  while [ "$SECONDS" -lt "$deadline" ]; do
    image="$(compose ps --format '{{.Image}}' api 2>/dev/null || true)"
    if runs_tag_image api "$tag" && body="$(curl --fail --silent --show-error --max-time 5 "$url" 2>/dev/null)"; then
      log "API is ready: $(printf '%s' "$body" | tr -d '\r\n' | tr -s ' ')"
      if curl --fail --silent --max-time 5 "http://$HEALTH_HOST:$MOCK_BILLERS_PORT/health/live" >/dev/null; then
        log "Mock billers are live."
        return 0
      fi
      log "Mock billers do not answer yet."
    fi
    if [ "$SECONDS" -ge "$next_note" ]; then
      cid="$(compose ps -q api 2>/dev/null || true)"
      status="$( [ -n "$cid" ] && docker inspect -f '{{.State.Status}} {{if .State.Health}}(container health: {{.State.Health.Status}}){{end}}' "$cid" 2>/dev/null || echo 'no container')"
      log "Still waiting ($((HEALTH_TIMEOUT - (deadline - SECONDS)))s of ${HEALTH_TIMEOUT}s): api ${image:-?} is $status"
      next_note=$((SECONDS + 15))
    fi
    sleep 3
  done
  return 1
}

# Starts the given tag (db is left running; only changed services are recreated) and health-checks it.
switch_to() {
  local tag="$1"
  if ! images_exist "$tag"; then
    err "Images paylink/api:$tag and paylink/mock-billers:$tag are not both on this machine. Known api tags: $(known_tags)"
    return 1
  fi
  export IMAGE_TAG="$tag"
  log "Starting $tag in compose project '$DEPLOY_PROJECT' (api :$API_PORT, mock billers :$MOCK_BILLERS_PORT, db :$DB_PORT)"
  if ! compose up --detach --no-build --pull never --remove-orphans; then
    err "docker compose up failed for $tag"
    return 1
  fi
  # docker compose keeps a container when its image NAME is unchanged, even if the tag was rebuilt into a new
  # image (the same commit deployed twice). Recreate the app containers then, so the new image really runs.
  if ! runs_tag_image api "$tag" || ! runs_tag_image mock-billers "$tag"; then
    log "'$tag' was rebuilt since its containers started: recreating api and mock-billers."
    if ! compose up --detach --no-build --pull never --no-deps --force-recreate api mock-billers; then
      err "docker compose up --force-recreate failed for $tag"
      return 1
    fi
  fi
  wait_healthy "$tag"
}

summary() {
  log "Now running: $(read_state current) (previous: $(read_state previous))"
  if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
    {
      echo "### Deploy to \`$DEPLOY_PROJECT\`"
      echo "| Result | Running now | Previous |"
      echo "|---|---|---|"
      echo "| $1 | \`$(read_state current)\` | \`$(read_state previous)\` |"
    } >>"$GITHUB_STEP_SUMMARY"
  fi
}

# Deploys a tag; if it is not healthy in time, goes back to the version that was running.
# Exit codes: 0 deployed, 1 failed and rolled back (or nothing to roll back to), 2 rollback failed too.
deploy_with_rollback() {
  local target="$1" current
  current="$(read_state current)"
  log "Deploying '$target' to '$DEPLOY_PROJECT' (running now: ${current:-nothing})"
  # A missing image fails here, before anything is backed up or stopped.
  if ! images_exist "$target"; then
    err "Images paylink/api:$target and paylink/mock-billers:$target are not both on this machine: nothing was changed. Known api tags: $(known_tags)"
    summary "FAILED \`$target\`: images not found, nothing changed"
    return 1
  fi
  backup_db "$target"

  if switch_to "$target"; then
    if [ -n "$current" ] && [ "$current" != "$target" ]; then write_state previous "$current"; fi
    write_state current "$target"
    record deployed "$target"
    log "SUCCESS: '$target' is deployed and healthy."
    summary "deployed \`$target\`"
    return 0
  fi

  err "'$target' did not start or did not become healthy within ${HEALTH_TIMEOUT}s. Last api log lines:"
  compose logs --no-color --tail 40 api >&2 || true
  record failed "$target"

  if [ -z "$current" ] || [ "$current" = "$target" ]; then
    err "No earlier good version to roll back to: the stack is left as it is."
    summary "FAILED \`$target\`, nothing to roll back to"
    return 1
  fi

  log "ROLLING BACK automatically to '$current'"
  if switch_to "$current"; then
    record rolledback "$current"
    err "Deploy of '$target' failed; rolled back to '$current', which is healthy."
    summary "FAILED \`$target\`, rolled back to \`$current\`"
    return 1
  fi
  record failed "$current"
  err "Rollback to '$current' ALSO failed. Manual action needed: see docs/devops/README.md (Deploy and rollback)."
  summary "FAILED \`$target\` and rollback to \`$current\`"
  return 2
}
