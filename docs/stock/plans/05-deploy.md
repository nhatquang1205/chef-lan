# Plan 5: deploy the admin BFF and the stock API (images, compose, migrations, nginx, monitoring)

Why: plans 1-3 and admin plan 24 are committed but not deployed. The admin app now calls `/api` on its own host, so
production needs the BFF behind `admin.bonbocon.com/api`, the stock API next to it, and the stock migrations applied
by the deploy. See [../spec.md](../spec.md).

## Decisions (confirmed)

| | |
|---|---|
| Containers | Three containers in the existing compose project `cheflan`, one image each, all tagged with the same git sha: `chef-lan-api` (unchanged), `chef-lan-bff`, `chef-lan-stock` |
| Network | nginx -> BFF on `127.0.0.1:5101`. BFF -> API and stock API over the compose network (`http://api:8080`, `http://stock-api:8080`). The stock API is also bound to `127.0.0.1:5102`, only for the deploy's health check; nginx never routes to it |
| BFF | Exactly one instance (its refresh coordination is in memory). Data Protection keys on a named volume, unencrypted at rest (accepted: anyone who can read the volume can already read `.env` and the database). No secrets in its environment |
| Stock API | Gets only what it needs: the connection string and `Jwt__Internal__SigningKey`. **Not** the whole `.env` (it holds the customer key, SePay, Bunny, SMTP) |
| Migrations | The deploy applies `cheflan-courses.sql` then `cheflan-stock.sql` (both idempotent, generated in CI) before the containers start |
| Monitoring | Dozzle watches and alerts on `cheflan-bff` and `cheflan-stock` as well as `cheflan-api` |
| CORS | Keep `https://admin.bonbocon.com` in the API's CORS until the new admin works, then remove it (last runbook step) |

## Build

1. **`src/ChefLan.Stock.API/Dockerfile`**: same shape as the root `Dockerfile` (restore from the csproj files of the
   five inner projects plus the stock API, publish, aspnet runtime, non-root, port 8080, `ASPNETCORE_ENVIRONMENT=Production`).
   The BFF's `src/ChefLan.Admin.Bff/Dockerfile` exists already; check that it still builds.
2. **`deploy/docker-compose.prod.yml`**:
   - `api`: unchanged, plus `ForwardedHeaders__KnownProxies__1: ${BFF_IP:-172.30.10.20}` in `environment`. The API
     must trust the BFF's address, or every staff member shares one login rate-limit bucket. The `.env` keeps
     `__0` (the nginx gateway).
   - `bff`:
     - Image `${BFF_IMAGE:-ghcr.io/nhatquang1205/chef-lan-bff}:${IMAGE_TAG}`, `container_name: cheflan-bff`.
     - No `env_file`.
     - `ports: 127.0.0.1:${BFF_PORT:-5101}:8080`.
     - Network `cheflan` with fixed `ipv4_address: ${BFF_IP:-172.30.10.20}`.
     - Volume `cheflan-bff-keys:/keys`.
     - Environment:
       - `Bff__CoursesApiBaseUrl=http://api:8080`
       - `Bff__StockApiBaseUrl=http://stock-api:8080`
       - `Bff__AllowedOrigins__0=https://admin.bonbocon.com`
       - `ForwardedHeaders__KnownProxies__0=${API_GATEWAY:-172.30.10.1}`
       - the Serilog compact JSON formatter line the API uses
     - `depends_on: [api, stock-api]`, same logging options.
     - A comment: one instance only.
   - `stock-api`:
     - Image `${STOCK_IMAGE:-ghcr.io/nhatquang1205/chef-lan-stock}:${IMAGE_TAG}`, `container_name: cheflan-stock`.
     - No `env_file`.
     - Environment:
       - `ConnectionStrings__ChefLanDb` built the same way as the API's
       - `Jwt__Internal__SigningKey: ${Jwt__Internal__SigningKey:?...}` (read from `.env` by interpolation)
       - the Serilog formatter
     - `ports: 127.0.0.1:${STOCK_PORT:-5102}:8080`, networks `cheflan` and `postgres`, same logging.
   - Declare the volume. Keep the subnet and gateway comments accurate.
3. **`deploy/deploy-api.sh`**:
   - Pull all three services.
   - Apply `cheflan-courses.sql`, then `cheflan-stock.sql`. Same psql flags; skip each with a message if missing.
   - `up -d --remove-orphans`.
   - Health checks:
     - `http://127.0.0.1:$API_PORT/health`
     - `http://127.0.0.1:$BFF_PORT/api/bff/health`
     - `http://127.0.0.1:$STOCK_PORT/health`
   - Success only when all three answer 200. On failure, print the logs of the failing service(s).
   - `remove_old_images` for all three repositories.
   - Rollback hint unchanged. Note that the first deploy has no previous bff or stock image, so a rollback to an older
     tag starts only the API.
4. **`.github/workflows/deploy.yml`**:
   - `check` job: also generate `artifacts/cheflan-stock.sql` (`StockDbContext`, startup project `ChefLan.Stock.API`)
     and upload both files in the `schema-sql` artifact.
   - `image` job: a matrix over the three images (name and Dockerfile), each with its own GHA cache `scope`, tags sha
     and latest, push only on main as today.
   - `deploy` job: copy both SQL files.
   - Keep the paths-ignore lists correct: the new Dockerfile is under `src/`, the compose file and script are not
     ignored.
5. **nginx for `admin.bonbocon.com`** (the file lives in `../chef-lan-admin/deploy/nginx.conf`; the main session
   applies this part, so just put the exact blocks in this plan's Implementation notes):
   - `location /api/` -> `http://127.0.0.1:5101`: `proxy_http_version 1.1`, `Host`, `X-Real-IP`,
     `X-Forwarded-For $remote_addr` (overwrite, never append), `X-Forwarded-Proto $scheme`, `client_max_body_size 6m`.
   - `location ^~ /api/v1/admins/uploads/` -> same upstream with the upload settings of `deploy/nginx/api.bonbocon.com`
     (`client_max_body_size 8g`, `proxy_request_buffering off`, 3600 s timeouts).
   - `location = /api/bff/health { return 404; }`.

   The Cloudflare-only include stays first. Cloudflare still caps a request at 100 MB.
6. **Monitoring** (`deploy/monitoring/docker-compose.yml`, `notifications.yml`): Dozzle shows and alerts on
   `cheflan-api`, `cheflan-bff`, `cheflan-stock`, and no other container: list the three explicitly, no prefix match
   (`cheflan-monitoring-*` must not match). Keep the exclusions of the EF Core and request-logger entries for all three.
7. **`deploy/README.md`**: a "Stock module and admin BFF: first deploy" runbook, in this order:
   1. On the VPS:
      - Check that ports 5101 and 5102 are free (`ss -ltnp | grep -E ':510[12]'`).
      - Check that `.env` has `Jwt__Internal__SigningKey` under exactly that name.
   2. Push chef-lan. CI deploys three containers and applies the migrations `StaffPermissions`, `StockInitial` and
      `StockCaseInsensitiveNames`, which only add. The old admin keeps working: it still calls `api.bonbocon.com`.
      Signed-in staff may get 403 for up to 15 minutes, until their token refreshes with permissions.
   3. Edit the live nginx site for `admin.bonbocon.com`, then `sudo nginx -t && sudo systemctl reload nginx`. Add the
      two `location` blocks and keep the certbot lines.
   4. Check:
      - `curl -s https://admin.bonbocon.com/api/bff/me` returns 401 `bff.not_signed_in`.
      - `curl -s -o /dev/null -w '%{http_code}' https://admin.bonbocon.com/api/bff/health` returns 404.
   5. Push chef-lan-admin (plan 24). Sign in at admin.bonbocon.com.
   6. `cd ~/chef-lan-monitoring && docker compose up -d` (the new Dozzle filter).
   7. After a day of normal use: remove `Cors__AllowedOrigins__1` from `.env` and restart the API with
      `IMAGE_TAG=$(cat .last-good-tag)`.
   8. Rollback of the admin only: re-deploy the previous admin release. It still calls the API directly, which works
      while step 7 is not done.
8. **CLAUDE.md** "Deployment": three containers, the ports, BFF single instance and keys volume, the stock API's two
   variables, the two SQL files, nginx `/api` on the admin host. Tick plan 5 in `../spec.md`.

## Done when

- `actionlint` is clean for `deploy.yml`. `bash -n deploy/deploy-api.sh` passes; `shellcheck` too, if it is installed.
- `docker compose -f deploy/docker-compose.prod.yml config` succeeds with a dummy env (`IMAGE_TAG=x`,
  `DB_PASSWORD=x`, `Jwt__Internal__SigningKey=x`) and shows:
  - the stock service with only its variables;
  - the BFF with no `env_file`;
  - the fixed BFF address;
  - the keys volume.
- If the local Docker CLI responds: `docker build` succeeds for all three Dockerfiles, and the stock image starts with
  only the connection string and the internal key (`/health` 200 against the local database). If Docker hangs, say so.
  Do not push images.
- `dotnet build ChefLan.slnx -c Release -warnaserror` and `dotnet test` still pass, and the two `make *-script` targets
  produce SQL matching what CI will run.
- Implementation notes added here, including the exact nginx blocks for the admin host.

## Implementation notes

### Files

- `src/ChefLan.Stock.API/Dockerfile` (new). The BFF's Dockerfile was not changed.
- `deploy/docker-compose.prod.yml`, `deploy/deploy-api.sh`, `.github/workflows/deploy.yml`.
- `deploy/monitoring/docker-compose.yml`, `deploy/monitoring/notifications.yml`.
- `deploy/README.md`, `CLAUDE.md`, `docs/stock/spec.md`.
- No code, migration or package change.

### nginx blocks for `admin.bonbocon.com` (not applied: `../chef-lan-admin/deploy/nginx.conf`)

Add inside the server block, after the `include snippets/cloudflare-only.conf;` line, which stays first. Also drop that
file's TODO comment.

```nginx
    # The BFF's health endpoint is for the deploy only.
    location = /api/bff/health {
        return 404;
    }

    # The admin BFF: the admin's only backend, for courses and stock.
    location /api/ {
        proxy_pass http://127.0.0.1:5101;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Real-IP $remote_addr;
        # OVERWRITE rather than append: the login rate limit goes by this address.
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto $scheme;
        client_max_body_size 6m;
    }

    # Uploads are streamed through to Bunny. `^~` makes this prefix win over `location /api/`.
    location ^~ /api/v1/admins/uploads/ {
        proxy_pass http://127.0.0.1:5101;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto $scheme;

        client_max_body_size 8g;
        proxy_request_buffering off;
        client_body_timeout 3600s;
        proxy_send_timeout 3600s;
        proxy_read_timeout 3600s;
    }
```

### Differences from the plan

- `deploy-api.sh`, rollback to a tag from before this deploy: a plain `pull` of three services would have failed the whole
  rollback. `bff` and `stock-api` are pulled one by one; only a `manifest unknown` answer drops that service (running
  containers of it are left as they are), any other pull failure stops the deploy before the SQL.
- Runbook step 6 also copies the two monitoring files to the VPS and `notifications.yml` into `dozzle-data/`, then restarts
  Dozzle. CI does not ship them, so `docker compose up -d` alone would change nothing.
- Runbook step 2 adds: the new GHCR packages may be private on first push (the pull then says `denied`); make them public and
  re-run the deploy job.
- Dozzle filter is three anchored name regexes (`^/?name$`), comma-separated.

### Verified

- `actionlint` (docker image `rhysd/actionlint`): clean. `bash -n` and `shellcheck` (`koalaman/shellcheck`): clean.
- `docker compose config` with a dummy env: the stock service has only its variables, the BFF has no `env_file`,
  `172.30.10.20`, the keys volume.
- `docker build` of all three Dockerfiles succeeded (slow NuGet downloads inside Docker here). Stock image with only the
  connection string and the internal key, local database: `/health` 200, products without a token 401.
- The real `deploy-api.sh` (`SKIP_PULL=1`, renamed compose project, throwaway Postgres): both SQL files applied to an empty
  database and again on a re-run, all three health checks 200. Through the BFF: seeded admin login, `me`, stock products and
  staff list 200; the API recorded the visitor's forwarded address; five wrong logins from one address then 429 while another
  address still got 401; the cookie survived recreating the BFF.
- Dozzle v11.4.1 with the new filter listed exactly the three containers (not `cheflan-postgres`, `cheflan-pgadmin`), also
  after the BFF was recreated. With the database stopped, the alerts for the stock and courses errors reached a local listener.
- Script branches with stubbed `docker`/`curl`: missing images, `denied`, unhealthy BFF, all healthy. The `manifest unknown`
  wording was checked against the local compose (2.15.1).
- `dotnet build ChefLan.slnx -c Release -warnaserror`: 0 warnings. `dotnet test`: 155 + 40 passed. `make script` and
  `make stock-script` run the same commands as CI.

### Not verified

- Nothing on the VPS or GitHub: the workflow matrix run, GHCR package visibility, the VPS's compose version, nginx.
- The nginx blocks were not loaded into an nginx.
- A BFF `Error` reaching Discord (no way was found to provoke one; the subscription names the container). The BFF answering
  502 for a dead upstream on `/api/bff/*`, or YARP failing to forward, logs no `Error`, so it does not alert.
