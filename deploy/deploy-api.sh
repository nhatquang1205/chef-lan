#!/usr/bin/env bash
# Runs on the VPS, piped in over ssh by .github/workflows/deploy.yml (with the compose file and
# the generated schema SQL already copied into $APP_DIR). Also fine to run by hand:
#   IMAGE_TAG=<git-sha> bash deploy-api.sh
set -euo pipefail

APP_DIR="${APP_DIR:-$HOME/chef-lan}"
PG_CONTAINER="${PG_CONTAINER:-postgres}"
DB_NAME="${DB_NAME:-cheflan}"
DB_USER="${DB_USER:-cheflan}"
API_PORT="${API_PORT:-5100}"
BFF_PORT="${BFF_PORT:-5101}"
STOCK_PORT="${STOCK_PORT:-5102}"
IMAGE_TAG="${IMAGE_TAG:?IMAGE_TAG is required}"
COMPOSE=(docker compose -f docker-compose.prod.yml)

cd "$APP_DIR"

if [ ! -f .env ]; then
  echo "✗ $APP_DIR/.env is missing. Create it (see deploy/README.md), then re-run." >&2
  exit 1
fi

# Compose reads .env for ${...} interpolation; load it here too for the psql password.
set -a
# shellcheck disable=SC1091
. ./.env
set +a

previous="$(cat .last-good-tag 2>/dev/null || true)"
export IMAGE_TAG

# Each deploy pulls new tags and nothing else removes the old ones. Keeps this image and the previous one, the
# rollback target, for each of the three. Skipped on a re-run of the same tag, when the previous one is no longer known.
remove_old_images() {
  [ -n "$previous" ] && [ "$previous" != "$IMAGE_TAG" ] || return 0

  local repo tag
  for repo in "${IMAGE:-ghcr.io/nhatquang1205/chef-lan-api}" \
              "${BFF_IMAGE:-ghcr.io/nhatquang1205/chef-lan-bff}" \
              "${STOCK_IMAGE:-ghcr.io/nhatquang1205/chef-lan-stock}"; do
    docker images "$repo" --format '{{.Tag}}' | while read -r tag; do
      if [ "$tag" != "$IMAGE_TAG" ] && [ "$tag" != "$previous" ]; then
        docker rmi "$repo:$tag" >/dev/null || true
      fi
    done
  done
}

services=(api bff stock-api)

if [ -z "${SKIP_PULL:-}" ]; then
  echo "→ pulling images ($IMAGE_TAG)"
  "${COMPOSE[@]}" pull api
  # Tags from before the BFF and the stock API have no image for them: a rollback to one starts only the API
  # (running bff and stock-api containers are left as they are). Any other pull failure stops the deploy.
  for service in bff stock-api; do
    if ! output=$("${COMPOSE[@]}" pull "$service" 2>&1); then
      echo "$output" >&2
      case "$output" in
        *"manifest unknown"*)
          echo "→ no $service image for $IMAGE_TAG; not starting it"
          remaining=()
          for s in "${services[@]}"; do
            [ "$s" = "$service" ] || remaining+=("$s")
          done
          services=("${remaining[@]}")
          ;;
        *) exit 1 ;;
      esac
    fi
  done
fi   # SKIP_PULL is for testing against locally built images only

# Apply the schemas BEFORE the new containers start. The EF scripts are idempotent (guarded by their own
# __EFMigrationsHistory table), so re-running them is safe. They run as the application role, so the
# tables are owned by it. EF wraps each migration in its own BEGIN/COMMIT, and ON_ERROR_STOP
# aborts at the first failure, so a failing migration is rolled back and later ones never run.
for sql in cheflan-courses.sql cheflan-stock.sql; do
  if [ -f "$sql" ]; then
    echo "→ applying $sql"
    docker exec -i -e PGPASSWORD="$DB_PASSWORD" "$PG_CONTAINER" \
      psql -h 127.0.0.1 -U "$DB_USER" -d "$DB_NAME" -v ON_ERROR_STOP=1 -q \
      < "$sql"
  else
    echo "→ no $sql next to the script; skipping it"
  fi
done

echo "→ starting"
"${COMPOSE[@]}" up -d --remove-orphans "${services[@]}"

health_url() {
  case "$1" in
    api) echo "http://127.0.0.1:$API_PORT/health" ;;
    bff) echo "http://127.0.0.1:$BFF_PORT/api/bff/health" ;;
    stock-api) echo "http://127.0.0.1:$STOCK_PORT/health" ;;
  esac
}

echo "→ health check (${services[*]})"
pending=("${services[@]}")
for _ in $(seq 1 30); do
  failing=()
  for service in "${pending[@]}"; do
    code=$(curl -s -m 5 -o /dev/null -w '%{http_code}' "$(health_url "$service")" || true)
    if [ "$code" = "200" ]; then
      echo "   $service → 200"
    else
      failing+=("$service")
    fi
  done

  if [ "${#failing[@]}" -eq 0 ]; then
    echo "$IMAGE_TAG" > .last-good-tag
    remove_old_images || true
    docker image prune -f >/dev/null
    exit 0
  fi
  pending=("${failing[@]}")
  sleep 2
done

echo "   never came back healthy: ${pending[*]}" >&2
"${COMPOSE[@]}" logs --tail=50 "${pending[@]}" >&2 || true
if [ -n "$previous" ] && [ "$previous" != "$IMAGE_TAG" ]; then
  echo "   rollback: IMAGE_TAG=$previous bash deploy-api.sh   (schema changes are forward-only)" >&2
fi
exit 1
