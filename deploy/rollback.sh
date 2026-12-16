#!/usr/bin/env bash
# Rolls PayLink back to the previous deployed image tag (or to a tag you name), with a health check.
#
#   deploy/rollback.sh            back to the tag recorded as "previous"
#   deploy/rollback.sh <tag>      to that tag (its images must still be on this machine)
#
# This rolls back the APPLICATION only. Database migrations are NOT undone: see
# docs/devops/README.md, "Deploy and rollback", and deploy/restore-db.sh.
# If the rollback target is not healthy either, the version that was running is started again.
#
# Exit codes: 0 rolled back, 1 failed (previous state restored if possible), 2 nothing healthy.

set -euo pipefail
# shellcheck source=deploy/lib.sh
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

[ $# -le 1 ] || die "Usage: deploy/rollback.sh [image-tag]"
TARGET="${1:-$(read_state previous)}"
[ -n "$TARGET" ] || die "No previous version recorded in $STATE_DIR/previous. Name one: deploy/rollback.sh <tag>. Known api tags: $(known_tags)"
validate_tag "$TARGET"

acquire_lock
CURRENT="$(read_state current)"
if [ "$TARGET" = "$CURRENT" ]; then
  log "'$TARGET' is already the current version: redeploying it and checking its health."
fi
log "Rollback requested: '${CURRENT:-nothing}' -> '$TARGET'"
rc=0
deploy_with_rollback "$TARGET" || rc=$?
exit "$rc"
