#!/bin/bash
set -e

for f in /opt/keycloak/data/import/*.json; do
  [ -f "$f" ] || continue
  [ -n "$YANDEX_CLIENT_ID" ] && sed -i "s|__YANDEX_CLIENT_ID__|${YANDEX_CLIENT_ID}|g" "$f"
  [ -n "$YANDEX_CLIENT_SECRET" ] && sed -i "s|__YANDEX_CLIENT_SECRET__|${YANDEX_CLIENT_SECRET}|g" "$f"
done

/opt/keycloak/bin/kc.sh import --file /opt/keycloak/data/import/loosely-coupled-monolith-realm.json --override true 2>&1

exec /opt/keycloak/bin/kc.sh start-dev --import-realm
