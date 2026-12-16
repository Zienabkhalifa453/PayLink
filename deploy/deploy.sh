#!/usr/bin/env bash
# Deploys one image tag of PayLink on this machine, health-checks it, and rolls back on failure.
#
#   deploy/deploy.sh <image-tag>        e.g. deploy/deploy.sh 3f9c2ab
#
# The images paylink/api:<tag> and paylink/mock-billers:<tag> must already be on this machine
# (CI builds them with: IMAGE_TAG=<tag> docker compose build).
#
# Steps: back up the database -> docker compose up the new tag -> wait for /health/ready ->
#        record the tag as "current" (the old one becomes "previous").
# If the API is not healthy in time, the version that was running before is started again
# and the script exits non-zero. Settings: see deploy/lib.sh. Runbook: docs/devops/README.md.
#
# Exit codes: 0 deployed, 1 failed (rolled back if possible), 2 failed and rollback failed too.

set -euo pipefail
# shellcheck source=deploy/lib.sh
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

[ $# -eq 1 ] || die "Usage: deploy/deploy.sh <image-tag>"
TAG="$1"
validate_tag "$TAG"
command -v docker >/dev/null || die "docker is not on PATH"
command -v curl >/dev/null || die "curl is not on PATH"

acquire_lock
rc=0
deploy_with_rollback "$TAG" || rc=$?
exit "$rc"
