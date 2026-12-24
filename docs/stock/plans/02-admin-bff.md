# Plan 2: admin BFF (`ChefLan.Admin.Bff`): cookie session, YARP proxy to the courses and stock APIs

Why: the admin app keeps staff tokens in `localStorage`, where any script on the page can read them, and it is about to
talk to a second, internal-only API. The BFF becomes the admin app's only backend: it signs staff in, keeps the tokens
in an encrypted httpOnly cookie, and forwards every call with the bearer token attached. See [../spec.md](../spec.md).

## Decisions (confirmed)

| | |
|---|---|
| Shape | A new ASP.NET Core 10 project `src/ChefLan.Admin.Bff` with YARP (`Yarp.ReverseProxy`). It is a gateway: no `DbContext`, no Logic, no Domain. It may reference `ChefLan.Commons` only if it needs a shared constant |
| Session | ASP.NET Core cookie authentication. The access token, its expiry and the refresh token are stored in the encrypted cookie (`AuthenticationProperties` tokens). Data Protection keys persisted to a directory (`Bff:DataProtectionKeysPath`, a volume in production) with a fixed application name, so a restart or redeploy does not sign anyone out |
| Scope | Every admin call goes through the BFF: `/api/v1/stock/**` to the stock API, all other `/api/v1/**` to the courses API. The customer website is not involved and keeps calling the courses API directly |
| Same origin | In production the admin app and the BFF share `admin.bonbocon.com` (nginx sends `/api/` to the BFF; plan 5). No CORS |

## Build

1. **Project** `src/ChefLan.Admin.Bff` (add to `ChefLan.slnx`; packages in `Directory.Packages.props`):
   `Program.cs`, `appsettings.json`, options class `BffOptions`.
   - Options: `CoursesApiBaseUrl` (local `http://localhost:5059`), `StockApiBaseUrl` (local `http://localhost:5061`),
     `DataProtectionKeysPath`, `AllowedOrigins` (for the Origin check), `RefreshSkewSeconds` (60).
   - Startup fails fast if a base URL is missing.
   - Local port 5060 (`launchSettings.json`). Same configuration chain as the API, including the
     `appsettings.Local.json` source; copy the pattern from `ChefLan.Courses.API/Program.cs`.
2. **BFF endpoints** (minimal APIs under `/api/bff`, not proxied):
   - `POST /api/bff/login` `{ email, password }`:
     - Calls the courses API `POST /api/v1/admins/auth/login`.
     - On 200, signs in with the cookie (tokens stored, claims: `sub`, `name`, `email`) and returns `{ user }`, the
       `StaffResponse` with `permissions`. Tokens never appear in a BFF response.
     - On failure, passes the API's status and ProblemDetails through unchanged, including 423 lockout and 429.
   - `POST /api/bff/logout`: calls the API logout with the refresh token (best effort), clears the cookie, returns 204.
   - `GET /api/bff/me`: 401 without a session. Otherwise proxies `GET /api/v1/admins/me` with the bearer token, so
     the user and permissions are fresh, and returns its body.
   - `GET /api/bff/health`: 200, anonymous.
3. **Proxy** (YARP, configured in code or `appsettings.json`):
   - Routes: `/api/v1/stock/{**rest}` to the stock cluster, `/api/v1/{**rest}` to the courses cluster.
   - Not proxied, 404 from the BFF:
     - the courses API's own auth endpoints (`/api/v1/admins/auth/login`, `/refresh`, `/logout`);
     - the customer auth endpoints (`/api/v1/auth/**`);
     - the SePay IPN (`/api/v1/payments/**`).

     The admin app has no business with them through this door.
   - A request transform:
     - removes any incoming `Authorization` and `Cookie` headers;
     - adds `Authorization: Bearer <access token>` from the session;
     - keeps `X-Forwarded-For`/`-Proto` (YARP default), so the API still rate-limits by the visitor's IP.
   - No session: 401 with ProblemDetails code `bff.not_signed_in`, without calling the API.
   - Upstream responses (status, body, ProblemDetails) pass through unchanged.
   - Change password needs special handling. The API revokes every refresh token of the user, the caller included, so
     after a 2xx from `POST /api/v1/admins/auth/change-password` the BFF clears the cookie. That endpoint is proxied, as
     the one auth endpoint allowed through.
4. **Token refresh** (`TokenRefresher`, the delicate part):
   - Before forwarding, if the access token expires within `RefreshSkewSeconds`, call the API refresh and rewrite the
     cookie on the response.
   - **Refresh tokens rotate, and presenting an already-rotated one revokes every token of that account**
     (CLAUDE.md, Auth). Two parallel requests from the same browser carry the same old cookie, so they must not both
     refresh. Use one lock per session, keyed by a hash of the refresh token. A short in-memory cache, kept 2 minutes,
     maps an old refresh-token hash to the new token set. A request that arrives with an already-rotated token reuses the
     new set and rewrites its cookie.
   - Single BFF instance: in-memory is enough; say so in a comment and in CLAUDE.md.
   - If the refresh returns 401 or `identity.invalid_refresh_token`: clear the cookie and return 401
     `bff.session_expired`.
   - The cookie stays valid while the refresh token is valid: persistent, `ExpiresUtc` = refresh token expiry (Internal
     refresh tokens live 1 day and rotate), sliding with each refresh.
5. **Cookie and CSRF**:
   - Cookie name `__Host-cheflan-admin`; `Secure`, `HttpOnly`, `SameSite=Strict`, `Path=/`.
   - For local http dev only, the `__Host-` prefix and `Secure` are dropped when the environment is Development.
   - Every non-GET/HEAD request, to `/api/bff/*` and to the proxy, must carry an `Origin` that is in `AllowedOrigins`.
     Otherwise 403 `bff.bad_origin`. Production: `https://admin.bonbocon.com`. Development: the Vite origin.
6. **Uploads**: the video upload path must stay streamed end to end (CLAUDE.md, uploads).
   - Kestrel `MaxRequestBodySize` = null on the proxy endpoint; the API keeps enforcing its own limits.
   - YARP request body buffering off (the default; do not turn it on).
   - An activity timeout long enough for a large upload (e.g. 30 minutes) on the courses cluster.
7. **Dockerfile** `src/ChefLan.Admin.Bff/Dockerfile` (or a target in the existing Dockerfile; follow the existing one):
   non-root, keys directory writable. CI and compose come in plan 5; this plan only makes the image buildable.
8. **Tests** `tests/ChefLan.Admin.Bff.Tests` (xUnit, in the solution; CI already runs `dotnet test ChefLan.slnx`):
   - `TokenRefresher` with a fake API client and a fake clock: no refresh when fresh; one refresh when close to expiry;
     two concurrent callers with the same old token cause **one** upstream refresh and both get the new set; a rotated
     token within 2 minutes reuses the cached set; a 401 from refresh means session expired.
   - The Origin check.
   - Proxy routing with `WebApplicationFactory` and a fake upstream, if practical: stock vs courses cluster, blocked
     paths 404, `Authorization` injected and incoming one stripped.
9. **Docs**: CLAUDE.md, a short "Admin BFF" section: what goes through it, the cookie, the single-instance refresh lock,
   and "the admin app never sees a token". Tick plan 2 in `../spec.md`.

## API contract (for plan 6, the admin app)

- Base: same origin, `/api`. Requests send cookies automatically (`credentials: 'same-origin'`, the fetch default).
  No `Authorization` header and no token handling in the admin app at all.
- `POST /api/bff/login` `{ email, password }` -> 200 `{ user: StaffResponse }` (with `permissions`). Errors are the
  courses API's: 400 validation, 401 `identity.invalid_credentials`, 423 locked, 429 rate limited.
- `POST /api/bff/logout` -> 204, always.
- `GET /api/bff/me` -> 200 `StaffResponse` or 401 `bff.not_signed_in` / `bff.session_expired`.
- Every other `/api/v1/...` path is unchanged from the courses API (and later the stock API) contract.
- 401 with code `bff.not_signed_in` or `bff.session_expired` means: go to the login page.
- 403 `bff.bad_origin` is a bug or an attack, not a user error.
- After a successful change password the session is gone: the next call returns 401, so the app sends the user to log in.

## Done when

- `dotnet build ChefLan.slnx -c Release -warnaserror` and `dotnet test` pass.
- With the local courses API (`Smtp__Host=` empty) and the BFF running, curl with a cookie jar and an `Origin` header:
  - login sets one cookie and the body has no token;
  - `GET /api/v1/admins/courses` through the BFF returns 200;
  - without the cookie it returns 401 `bff.not_signed_in`;
  - `POST` without `Origin` returns 403;
  - `/api/v1/admins/auth/refresh` and `/api/v1/auth/login` through the BFF return 404;
  - logout clears the cookie, and the old cookie then gets 401;
  - with `Jwt:Internal:AccessTokenMinutes=1`, a call after expiry refreshes once and keeps working;
  - ten parallel calls at expiry cause one refresh and no "token reused" revocation (check the API logs or the
    refresh-token table).
- The stock cluster returns 502 until the stock API exists; that is expected.
- Implementation notes added here.

## Implementation notes

Files: `src/ChefLan.Admin.Bff/` (new), `tests/ChefLan.Admin.Bff.Tests/` (new), `ChefLan.slnx`,
`Directory.Packages.props` (Yarp 2.3.0, Mvc.Testing 10.0.12), `CLAUDE.md`, `../spec.md`. No migration; no change to the
courses API.

Differences from the plan:
- `Bff:SessionLifetimeHours` (24) added: the API does not return the refresh token's expiry.
- `ForwardedHeaders:KnownProxies` added: without it the APIs would see nginx's address, not the visitor's.
- The rotation memory is 2 minutes **after the refreshing request ends**, not after the refresh. The new cookie travels
  with the response, so during a long upload other requests still send the old one; after 2 minutes that would revoke
  every session. For the same reason the cookie is written as the response starts, and skipped if it is stale by then.
- Ended sessions are remembered in memory, so a copy of the cookie is refused after logout or password change (needed
  for "old cookie gets 401"; a stateless cookie would work until the access token expired). Lost on restart.
- A set taken from that memory is reused until it expires (not until the skew), or access tokens no longer than the skew
  would cause one refresh per waiter.
- A refresh that fails for another reason (API down, 429) keeps the session: the old access token is used while valid,
  then 502 (or 429) `bff.upstream_unavailable`.
- Also 404: everything else under `/api/v1/admins/auth/`, and paths still holding `%`, `\`, `//` or dot segments.
- `TimeProvider` instead of `IClock`: the BFF references no other project.

Verified: Release build with `-warnaserror -p:NuGetAudit=false` 0 warnings; 126 logic tests and 40 BFF tests pass. Real
run against the local courses API (1-minute access tokens): every "Done when" item, including one refresh for ten
parallel calls and no revocation; session survived a BFF restart; change password cleared the cookie. Production-mode
BFF with a fake upstream: `__Host-` cookie, visitor IP forwarded, 400 MB upload with about 6 MB more memory.

Not verified: a browser; an upload through to Bunny; nginx in front (plan 5).

**NuGet audit:** `dotnet build -warnaserror` without that flag fails at HEAD too (NU1903, `Microsoft.Bcl.Cryptography`
10.0.2 via `JwtBearer`), so CI would fail. Not fixed here.

For plan 5: one BFF instance; volume for `/keys` (they are stored unencrypted); BFF `ForwardedHeaders__KnownProxies__0`
= nginx's gateway; add the BFF's address to the API's `ForwardedHeaders__KnownProxies`; nginx needs the upload location
(`proxy_request_buffering off`, 8g) on the admin host too; Dozzle only watches `cheflan-api`.
