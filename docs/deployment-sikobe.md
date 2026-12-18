# Private deployment — `sikobe` (Tailscale)

**Live URL:** <http://100.94.4.92:8090>

The app is reachable only from the Tailscale tailnet. There is no public listener and no TLS
terminator; Tailscale (WireGuard) encrypts the transport. The reviewer must be a member of the same
tailnet.

## Topology

```text
Tailscale 100.94.4.92:8090
        |
   omnia-web (nginx:1.27-alpine)
     |-- /                      -> published Avalonia browser client
     |-- /auth, /clips, /hubs   -> omnia-api:8080
                                   |
                              omnia-api (ASP.NET Core, 127.0.0.1:8085 on the host)
                                   |
                              omnia-postgres (PostgreSQL 17, 127.0.0.1:55432 on the host)
```

- `omnia-api` is bound to loopback on the host and published only inside the Compose network.
- `omnia-web` binds the Tailscale address (`WEB_BIND=100.94.4.92`) and proxies the API and SignalR
  hub on the same origin, so the browser needs no CORS.
- The database is never exposed outside the host.

## Server prerequisites

- Docker Engine 29.x, user in the `docker` group
- Tailscale up; `tailscale ip -4` returns `100.94.4.92`
- No `sudo` required for the app itself

## Deploy

```bash
# 1. Copy the working tree (or clone the repo)
tar -czf - --exclude=.git --exclude=bin --exclude=obj --exclude=artifacts \
  --exclude=.env --exclude=web . | ssh ubuntu@sikobe 'tar -xzf - -C ~/omnia'

# 2. Create ~/omnia/.env (mode 0600) with generated secrets
POSTGRES_USER=omnia
POSTGRES_PASSWORD=<generated>
POSTGRES_DB=omnia
POSTGRES_PORT=55432
ConnectionStrings__Default=Host=postgres;Port=5432;Database=omnia;Username=omnia;Password=<generated>
Jwt__Secret=<generated 48-byte base64>
Jwt__Issuer=omnia
Jwt__Audience=omnia-clients
API_PORT=8085
API_BIND=127.0.0.1
WEB_PORT=8090
WEB_BIND=100.94.4.92
Cors__AllowedOrigins__0=http://100.94.4.92:8090

# 3. Build and start PostgreSQL, the migration job, the API, and the web host
cd ~/omnia
docker compose --profile web up -d --build
```

The browser client is a published static bundle. Build it on a machine with the `wasm-tools`
workload and bake the deployed origin into the build:

```bash
dotnet workload install wasm-tools
dotnet publish src/Omnia.Client.Browser/Omnia.Client.Browser.csproj -c Release \
  -p:OmniaApiBaseUrl=http://100.94.4.92:8090 \
  -p:OmniaAllowInsecureHttp=true \
  -o artifacts/browser-deploy
tar -czf - -C artifacts/browser-deploy/wwwroot . \
  | ssh ubuntu@sikobe 'find ~/omnia/web -mindepth 1 -delete; tar -xzf - -C ~/omnia/web'
```

`OmniaAllowInsecureHttp` is an explicit, browser-only opt-in for a private HTTP origin. The
desktop and Android heads never set it and still reject plaintext HTTP to a remote host.

## Verify

```bash
curl -fsS http://127.0.0.1:8085/ready          # on the server: Healthy
curl -fsS http://100.94.4.92:8090/ready       # through nginx: Healthy
curl -fsSI http://100.94.4.92:8090/           # 200 OK, index.html
```

On the deployed app: sign up, create a clip, confirm it appears in the list, swipe left to delete.
Screenshots: [deployed-login.png](screenshots/deployed-login.png),
[deployed-workspace.png](screenshots/deployed-workspace.png),
[deployed-clip.png](screenshots/deployed-clip.png).

## Known limitation

The browser Clipboard API requires a **secure context** (HTTPS or `localhost`). This deployment is
plain HTTP over a private IP, so tap-to-copy shows "Could not copy the clip to the clipboard" in the
browser. Copy works on Android and Desktop. For a browser copy demo, serve the same stack behind a
TLS terminator (for example `tailscale serve --https=8443`, which needs the Tailscale operator to be
set with sudo).

## Operational notes

- Restart: `docker compose --profile web up -d`
- Logs: `docker compose logs -f api web`
- Stop: `docker compose --profile web down` (never `-v` unless you intend to delete the database)
- The stack has no public ingress; do not open ports 8085/8090 on the host firewall. Public demos use an outbound Cloudflare quick tunnel (`cloudflared tunnel --url http://100.94.4.92:8090 --protocol http2`).

## Refreshing the web CSP after a rebuild

The browser build emits an inline importmap in `index.html`; the nginx CSP allows that exact script by SHA-256. After rebuilding the browser client, refresh the hash before deploying:

```bash
py -3 scripts/update-web-csp.py
# then deploy artifacts/browser-cf/wwwroot and deploy/omnia-web.conf, and restart web
```

The hash changes on every build; never edit it by hand. A blank web page with a CSP violation in the console means the hash is stale.
