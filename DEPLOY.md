# Deploying the Director stack on a fresh VPS (Dokploy)

The stack is `compose.production.yml` (15 services). Images are built by CI
(`.github/workflows/deploy.yml`) and pushed to **private** ghcr packages
`ghcr.io/nikossgo/director-*:latest`.

## How keycloak / the realm works (read this first)
`docker/keycloak/entrypoint.sh` runs `kc.sh import --override=true` on **every
start**, which deletes and re-imports the realm from the baked json
(`docker/keycloak/import/loosely-coupled-monolith-realm.json`).

Consequences:
- The realm json is the source of truth. To change the realm you **must rebuild
  & push the keycloak image** (commit to `main` → CI). Editing the json without
  rebuilding the image does nothing. Live `kcadm` tweaks are wiped on restart.
- Every keycloak restart wipes runtime users/sessions (only seed users
  `admin`/`demo` survive, from the json).
- Yandex IdP must be `providerId: yandex` (NOT generic `oidc` — Yandex is not
  OIDC-compliant) with top-level `"storeToken": false` (omitting it →
  `isStoreToken() NPE` → "Unexpected error when authenticating with identity
  provider"). Scopes: `login:email login:info` (only what the Yandex app has).

## Bring-up checklist on a new VPS
1. **Install Dokploy** and point DNS for your domain at the VPS.
2. **Give the host ghcr pull access** (images are private). Either:
   - `docker login ghcr.io -u <user> -p <read:packages token>` on the host, **and**
   - add a **Registry credential in Dokploy** (Settings → Registry) with the same
     token, so Dokploy's deploy can pull. Without this, deploys can't fetch images.
3. Create a **Compose** service (source type *raw*), paste `compose.production.yml`.
4. Set **environment variables** in Dokploy:
   - `OPENAI_API_KEY`, `OPENAI_BASE_URL`, `OPENAI_MODEL`
   - `VISION_API_KEY`, `VISION_BASE_URL`, `VISION_MODEL`
   - `YANDEX_CLIENT_ID`, `YANDEX_CLIENT_SECRET`
   - `ADMIN_BIND_IP` = this host's tailscale IP (admin UIs bind here; defaults to
     `127.0.0.1` if unset, then reach them via SSH tunnel).
5. **Routing** — the public entrypoint is the `frontend` nginx, published on
   `172.17.0.1:8081` (reachable only by traefik, not public). Add a traefik file
   router at `/etc/dokploy/traefik/dynamic/<name>.yml` (see below), replacing the
   domain. (Alternatively use Dokploy's Domain feature on the `frontend` service.)
6. Deploy. Keycloak imports the realm fresh (no existing DB), so Yandex works
   out of the box.

## If you use a DIFFERENT domain (not director-cut.ru)
Change all of:
- `compose.production.yml`: `Authentication__ValidIssuers__2` → `https://<domain>/realms/...`
- realm json: `redirectUris` / web origins of `director-spa` (rebuild keycloak image)
- the traefik router `Host(...)` rule

## traefik router (host file, NOT tracked in the repo)
`/etc/dokploy/traefik/dynamic/dokploy.yml`:
```yaml
http:
  routers:
    director-cut-http:
      rule: Host(`director-cut.ru`) || Host(`www.director-cut.ru`)
      service: director-frontend
      entryPoints: [web]
      middlewares: [https-redirect]
    director-cut-https:
      rule: Host(`director-cut.ru`) || Host(`www.director-cut.ru`)
      service: director-frontend
      entryPoints: [websecure]
      tls:
        certResolver: letsencrypt
  services:
    director-frontend:
      loadBalancer:
        servers:
          - url: http://172.17.0.1:8081
        passHostHeader: true
  middlewares:
    https-redirect:
      redirectScheme:
        scheme: https
        permanent: true
```

## Shipping a new image to an EXISTING deploy (current manual flow)
Because Dokploy has no ghcr credential yet, it won't auto-pull. Until you add the
registry credential (step 2), to roll out a rebuilt image:
```bash
ssh director@<host>
docker pull ghcr.io/nikossgo/director-<svc>:latest
# then redeploy the compose in Dokploy (recreates that service from the fresh local image)
```
