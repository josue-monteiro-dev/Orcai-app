#!/usr/bin/env bash
# Deploy used by GitHub Actions (.github/workflows/ci-cd.yml). Same steps as scripts/deploy.ps1:
#   build both images -> migrate with the deploy identity -> switch the API -> switch the site,
# waiting for the new version to answer after each switch and putting the previous image back if it does not.
#
# Expects an Azure login (azure/login) and these variables: TAG, PG_USER (the deploy identity's PostgreSQL role),
# GOOGLE_CLIENT_ID. The API never migrates at startup in Azure: its database user does not own the tables.
# Migrations run as orcai_owner, the group role that owns the schema, so new tables keep the same owner.
set -euo pipefail

RG=rg-orcai-dev-c691
REGISTRY=crorcaidevc691
API_APP=app-orcai-dev-c691-api
WEB_APP=app-orcai-dev-c691-web
API_URL=https://app-orcai-dev-c691-api.azurewebsites.net
WEB_URL=https://app-orcai-dev-c691-web.azurewebsites.net
PG_SERVER=pg-orcai-dev-c691
PG_HOST=$PG_SERVER.postgres.database.azure.com
ROOT=$(cd "$(dirname "$0")/.." && pwd)
: "${TAG:?TAG is required}" "${PG_USER:?PG_USER is required}" "${GOOGLE_CLIENT_ID:?GOOGLE_CLIENT_ID is required}"

step() { printf '\n==> %s\n' "$*"; }

build_images() {
  step "Gerando imagens $TAG"
  az acr build -r "$REGISTRY" -t "orcai-api:$TAG" --build-arg "APP_VERSION=$TAG" "$ROOT/backend" --no-logs -o none &
  local api=$!
  az acr build -r "$REGISTRY" -t "orcai-web:$TAG" --build-arg "APP_VERSION=$TAG" --build-arg "GOOGLE_CLIENT_ID=$GOOGLE_CLIENT_ID" "$ROOT/frontend" --no-logs -o none &
  local web=$!
  wait "$api" && wait "$web"
}

migrate() {
  step "Aplicando migrações"
  # dotnet ef needs the restored projects; restore before opening the firewall to keep that window short.
  (cd "$ROOT/backend" && dotnet restore src/Orcai.Api --nologo -v q)
  # The runner's address changes on every run: it is allowed only while migrating.
  local ip rule="github-${GITHUB_RUN_ID:-local}"
  ip=$(curl -fsS https://api.ipify.org)
  az postgres flexible-server firewall-rule create -g "$RG" --server-name "$PG_SERVER" --name "$rule" --start-ip-address "$ip" --end-ip-address "$ip" -o none
  trap 'az postgres flexible-server firewall-rule delete -g "$RG" --server-name "$PG_SERVER" --name "'"$rule"'" --yes -o none || true' EXIT
  local token
  token=$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv)
  (cd "$ROOT/backend" && dotnet ef database update -p src/Orcai.Infrastructure -s src/Orcai.Api \
    --connection "Host=$PG_HOST;Database=orcai;Username=$PG_USER;Password=$token;SSL Mode=Require;Options=-c role=orcai_owner")
  az postgres flexible-server firewall-rule delete -g "$RG" --server-name "$PG_SERVER" --name "$rule" --yes -o none
  trap - EXIT
}

# switch <app> <image> <check command> <label>
switch() {
  local app=$1 image=$2 check=$3 label=$4 previous
  previous=$(az webapp show -g "$RG" -n "$app" --query siteConfig.linuxFxVersion -o tsv | sed 's/^DOCKER|//')
  step "Trocando $label: $previous -> $image"
  az webapp config container set -g "$RG" -n "$app" -o none --container-image-name "$image"
  az webapp restart -g "$RG" -n "$app" -o none
  for _ in $(seq 1 40); do
    if eval "$check"; then echo "$label no ar com $image"; return 0; fi
    sleep 15
  done
  echo "::error::$label não respondeu com $image; voltando para $previous"
  az webapp config container set -g "$RG" -n "$app" -o none --container-image-name "$previous"
  az webapp restart -g "$RG" -n "$app" -o none
  return 1
}

api_ready() {
  curl -fsS -m 20 "$API_URL/health/live" | grep -q "\"version\":\"$TAG\"" \
    && [ "$(curl -s -o /dev/null -w '%{http_code}' -m 20 "$API_URL/health/ready")" = 200 ]
}
web_ready() { [ "$(curl -fsS -m 20 "$WEB_URL/version.txt" | tr -d '[:space:]')" = "$TAG" ]; }

build_images
migrate
switch "$API_APP" "$REGISTRY.azurecr.io/orcai-api:$TAG" api_ready API
switch "$WEB_APP" "$REGISTRY.azurecr.io/orcai-web:$TAG" web_ready Site
step "Publicado: $TAG"
