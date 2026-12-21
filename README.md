# Helpdesk API

[![CI](https://github.com/OnweEmmanuel/helpdesk-api/actions/workflows/ci.yml/badge.svg)](https://github.com/OnweEmmanuel/helpdesk-api/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

A small support ticket API built with **ASP.NET Core 11**, **EF Core**, **PostgreSQL**, **ASP.NET Core Identity** and **JWT bearer authentication**.

Customers can register, create tickets, track their own tickets and comment. Agents can see all tickets, triage them by status and priority, and reply. Closed tickets are read-only.

There is no UI. Test it with the included HTTP request file, OpenAPI JSON, or curl.

## Features

- ASP.NET Core Web API with controllers and OpenAPI document
- ASP.NET Core Identity for user/password management
- Explicit password policy and password hashing through Identity
- JWT bearer authentication with `Customer` and `Agent` roles
- Owner-scoped ticket access for customers; full triage access for agents
- Ticket comments, status and priority updates
- Status/priority filters and pagination
- Validation with `ProblemDetails` error responses
- Rate limiting on register/login
- EF Core migrations against PostgreSQL
- xUnit unit tests and integration tests using `WebApplicationFactory` + Testcontainers
- GitHub Actions CI

## Tech stack

| Area | Choice |
| --- | --- |
| Runtime | .NET 11 / C# |
| API | ASP.NET Core controllers, OpenAPI |
| Auth | ASP.NET Core Identity + JWT bearer |
| Data | EF Core 11 + Npgsql + PostgreSQL 18 |
| Tests | xUnit, WebApplicationFactory, Testcontainers |
| Local infrastructure | Docker Compose |

## Architecture

```mermaid
flowchart LR
    Client[HTTP client / .http file] --> API[ASP.NET Core API]
    API --> Auth[Identity + JWT]
    API --> Controllers[TicketsController / AuthController]
    Controllers --> Db[AppDbContext]
    Auth --> Db
    Db --> Postgres[(PostgreSQL)]
    API --> Health[/api/health/]
```

The API is intentionally a single project with clear folders:

```text
Helpdesk.Api/
├── Auth/            JWT options, token service, role names
├── Contracts/       Request/response DTOs
├── Controllers/     AuthController, TicketsController
├── Data/            AppDbContext, EF configurations, startup initializer
├── Domain/          Ticket, Comment, enums and domain rules
├── Migrations/      EF Core migrations
└── Program.cs       Composition root
```

## Getting started

### Prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/)
- Docker (for the local PostgreSQL container and integration tests)

### Run locally

```bash
git clone https://github.com/OnweEmmanuel/helpdesk-api.git
cd helpdesk-api

# Start PostgreSQL on localhost:5433
docker compose up -d

# Restore the local EF CLI tool
dotnet tool restore

# Required secrets
dotnet user-secrets set "Jwt:Key" "$(openssl rand -base64 48)" --project Helpdesk.Api
dotnet user-secrets set "Seed:AgentPassword" "Agent123!" --project Helpdesk.Api

# Start the API (HTTPS profile: https://localhost:7248)
dotnet run --project Helpdesk.Api --launch-profile https
```

On startup the app applies pending migrations, creates the `Customer` and `Agent` roles, and seeds the demo agent if `Seed:AgentEmail` and `Seed:AgentPassword` are configured. This is a local/demo convenience; a production deployment would run migrations as a separate step and would not seed demo credentials.

The API is available at `https://localhost:7248`. If your browser or HTTP client does not trust the ASP.NET development certificate:

```bash
dotnet dev-certs https --trust
```

Default development URLs come from `Helpdesk.Api/Properties/launchSettings.json`. PostgreSQL is exposed on host port `5433` to avoid clashing with a local Postgres on `5432`. If `5433` is taken too, change the port mapping in `docker-compose.yml` and the connection string in `Helpdesk.Api/appsettings.Development.json`.

### Demo agent

| Field | Value |
| --- | --- |
| Email | `agent@helpdesk.local` |
| Password | value you set for `Seed:AgentPassword` (example above uses `Agent123!`) |

Registered users always receive the `Customer` role.

### Quick test without a UI

- **OpenAPI JSON:** `https://localhost:7248/openapi/v1.json` (Development only)
- **HTTP requests:** [`Helpdesk.Api/Helpdesk.Api.http`](Helpdesk.Api/Helpdesk.Api.http) — run requests directly in Rider or VS Code's HTTP client
- **Health:** `curl -k https://localhost:7248/api/health` → `Healthy`

Suggested first run:

1. Call `POST /api/auth/register` with an email and password.
2. Call `POST /api/auth/login` with the same credentials and copy `accessToken`.
3. Call `POST /api/tickets` with `Authorization: Bearer <accessToken>`.
4. Log in as the demo agent, copy that token, and call `PATCH /api/tickets/{id}` to change status/priority.
5. Call `GET /api/tickets/{id}` with either token to see comments.

## API conventions

| Convention | Detail |
| --- | --- |
| Base URL (dev) | `https://localhost:7248` |
| Request bodies | JSON, `Content-Type: application/json` |
| Successful responses | JSON, `Content-Type: application/json` (except health, which is `text/plain`) |
| Error responses | `application/problem+json` for validation, conflict, login and rate-limit errors |
| Authentication | `Authorization: Bearer <accessToken>` |
| IDs | UUID strings |
| Timestamps | ISO 8601 UTC, e.g. `2026-12-21T13:08:21.466997+00:00` |
| Enums | Strings, not numbers |
| Rate limiting | `POST /api/auth/register` and `POST /api/auth/login` share a fixed window of **10 requests per 60 seconds per client IP** by default |

### Enum values

- `status`: `Open`, `InProgress`, `Resolved`, `Closed`
- `priority`: `Low`, `Medium`, `High`, `Urgent`

Sending an unknown enum string or a number returns `400`. Unknown enum values in query strings also return `400`.

### `ProblemDetails` error shape

Most errors use RFC 7807-style bodies:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "detail": "Optional extra detail.",
  "errors": {
    "FieldName": ["Validation message"]
  },
  "traceId": "00-a350312b91ab3990a07fc720a4030a1d-c6f4148f6025402a-02"
}
```

- `type` is present on most framework-generated errors; `detail` is present on auth, duplicate-registration, ticket-not-found and closed-ticket errors.
- `errors` is present on validation failures (`400`).
- `traceId` identifies the request in logs.
- `401` for a missing/invalid/expired bearer token and `403` for a wrong role are produced by the authentication/authorization middleware and may have an empty body. Bad credentials on `POST /api/auth/login` return a `ProblemDetails` body.

### Authorization matrix

| Operation | Anonymous | Customer | Agent |
| --- | --- | --- | --- |
| Register / login | Yes | Yes | Yes |
| Get own profile | `401` | Yes | Yes |
| Create ticket | `401` | Yes | `403` |
| List tickets | `401` | Own tickets only | All tickets |
| Get ticket | `401` | Own ticket only; others `404` | Any ticket |
| Update status/priority | `401` | `403` | Any non-closed ticket |
| Add comment | `401` | Own non-closed ticket | Any non-closed ticket |

---

## Endpoint reference

### `GET /api/health`

Checks that the API process is running and that PostgreSQL is reachable.

- **Access:** anonymous
- **Rate limit:** none

**Request:** no body, no auth.

**Response `200 OK`** — `Content-Type: text/plain`

```text
Healthy
```

**Response `503 Service Unavailable`** — `Content-Type: text/plain` when the database is unreachable after the app has started:

```text
Unhealthy
```

> The app applies migrations and seeds data at startup, so PostgreSQL must be up before the API starts. The health endpoint is useful for monitoring after startup (for example, if PostgreSQL goes down while the API is running).

---

### `POST /api/auth/register`

Creates a new customer account and assigns the `Customer` role. The email is trimmed. New accounts cannot choose their role.

- **Access:** anonymous
- **Rate limit:** shares the `auth` bucket: 10 requests per 60 seconds per IP (configurable)

**Request body**

| Field | Type | Required | Rules |
| --- | --- | --- | --- |
| `email` | string | Yes | Valid email format, max 256 characters, unique |
| `password` | string | Yes | 8–128 characters; at least one uppercase, one lowercase, one digit, one non-alphanumeric character |

```json
{
  "email": "customer@example.com",
  "password": "Customer123!"
}
```

**Response `201 Created`**

```json
{
  "id": "cc62ee4b-3484-40c8-8358-eef49e519d02",
  "email": "customer@example.com"
}
```

**Errors**

| Status | When | Body |
| --- | --- | --- |
| `400` | Invalid email, password shorter than 8, or password fails Identity policy | `ProblemDetails` with `errors` keyed by field or Identity error code |
| `409` | Email already registered | `ProblemDetails`: title `Email already registered` |
| `429` | Auth rate limit exceeded | `ProblemDetails`: title `Too many requests` |

Example `400` for a short password:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "Password": ["The field Password must be a string or array type with a minimum length of '8'."]
  },
  "traceId": "00-b24b24acb160b1cc5c37bb54bac1e029-f7e0d84eee56218d-02"
}
```

Example `409`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Email already registered",
  "status": 409,
  "detail": "An account with this email already exists.",
  "traceId": "00-6102978001a093edf47a54b0e6030971-21cb23d1dd840b16-02"
}
```

---

### `POST /api/auth/login`

Verifies credentials and returns a JWT access token.

- **Access:** anonymous
- **Rate limit:** shares the `auth` bucket with register: 10 requests per 60 seconds per IP

**Request body**

| Field | Type | Required | Rules |
| --- | --- | --- | --- |
| `email` | string | Yes | Valid email format, max 256 characters |
| `password` | string | Yes | Max 128 characters |

```json
{
  "email": "customer@example.com",
  "password": "Customer123!"
}
```

**Response `200 OK`**

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "expiresAtUtc": "2026-12-21T14:08:21.384919+00:00",
  "tokenType": "Bearer"
}
```

- The token is signed with **HS256**.
- Default lifetime is **60 minutes** (`Jwt:ExpiryMinutes`).
- Claims include the user id (`sub`), email, a `jti`, and one role claim per assigned role.
- There are no refresh tokens; log in again when the token expires.

**Errors**

| Status | When | Body |
| --- | --- | --- |
| `400` | Invalid email format or missing fields | `ProblemDetails` with `errors` |
| `401` | Unknown email or wrong password | `ProblemDetails`: title `Invalid credentials`, detail `Invalid email or password.` |
| `429` | Auth rate limit exceeded | `ProblemDetails`: title `Too many requests`, detail `Too many authentication attempts. Please try again later.` |

The `401` message is intentionally the same for unknown email and wrong password.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Invalid credentials",
  "status": 401,
  "detail": "Invalid email or password.",
  "traceId": "00-1549ca029ccbcd91b0aefdc814b036b5-80aa51344da7f8aa-02"
}
```

Example `429`:

```json
{
  "title": "Too many requests",
  "status": 429,
  "detail": "Too many authentication attempts. Please try again later.",
  "traceId": "00-15c0cbf724df805abbbfa9e2eda63d40-e5c154fbf6f97fb3-02"
}
```

---

### `GET /api/auth/me`

Returns the authenticated user's id, email and roles. Useful for checking which token/role is active.

- **Access:** any authenticated user
- **Rate limit:** none
- **Request body:** none

**Request**

```http
GET /api/auth/me
Authorization: Bearer <accessToken>
```

**Response `200 OK`**

```json
{
  "id": "cc62ee4b-3484-40c8-8358-eef49e519d02",
  "email": "customer@example.com",
  "roles": ["Customer"]
}
```

For the seeded agent, `roles` is `["Agent"]`.

**Errors**

| Status | When |
| --- | --- |
| `401` | Missing, malformed, expired, or invalid-signature token; or token refers to a user that no longer exists |

---

### `POST /api/tickets`

Creates a ticket owned by the authenticated customer.

- **Access:** `Customer` only (agents get `403`)
- **Rate limit:** none

**Request body**

| Field | Type | Required | Rules |
| --- | --- | --- | --- |
| `title` | string | Yes | 5–150 characters; leading/trailing whitespace trimmed before saving |
| `description` | string | Yes | 10–4000 characters; leading/trailing whitespace trimmed before saving |

```json
{
  "title": "Cannot log in to the portal",
  "description": "I get an error every time I try to sign in."
}
```

**Response `201 Created`** — includes a `Location` header pointing to `GET /api/tickets/{id}`.

```json
{
  "id": "8ff7e4a4-5fcb-4b34-ad02-452dae90aea8",
  "title": "Cannot log in to the portal",
  "description": "I get an error every time I try to sign in.",
  "status": "Open",
  "priority": "Medium",
  "createdByUserId": "cc62ee4b-3484-40c8-8358-eef49e519d02",
  "createdAtUtc": "2026-12-21T13:08:21.466997+00:00",
  "updatedAtUtc": "2026-12-21T13:08:21.466997+00:00",
  "comments": []
}
```

- `status` always starts as `Open`.
- `priority` always starts as `Medium`.
- `createdByUserId` comes from the token; it is not accepted in the request body.
- `comments` is always an empty array at creation.

**Errors**

| Status | When | Body |
| --- | --- | --- |
| `400` | Title/description missing or outside length limits | `ProblemDetails` with `errors` |
| `401` | Missing/invalid token | Empty or middleware response |
| `403` | Authenticated user is not a `Customer` (for example, an agent) | Empty body |

Example `400`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "Title": ["The field Title must be a string with a minimum length of 5 and a maximum length of 150."],
    "Description": ["The field Description must be a string with a minimum length of 10 and a maximum length of 4000."]
  },
  "traceId": "00-a350312b91ab3990a07fc720a4030a1d-c6f4148f6025402a-02"
}
```

---

### `GET /api/tickets`

Lists tickets visible to the caller, newest first (`createdAtUtc` descending, then `id` descending).

- **Access:** `Customer` or `Agent`
- **Rate limit:** none
- **Request body:** none

**Query parameters**

| Parameter | Type | Required | Default | Rules |
| --- | --- | --- | --- | --- |
| `status` | string enum | No | none | One of `Open`, `InProgress`, `Resolved`, `Closed` |
| `priority` | string enum | No | none | One of `Low`, `Medium`, `High`, `Urgent` |
| `page` | integer | No | `1` | Must be `>= 1` |
| `pageSize` | integer | No | `20` | Must be between `1` and `50` inclusive |

- **Customers** only receive tickets where `createdByUserId` matches their own user id.
- **Agents** receive tickets from all customers.
- Filters are combined with AND.
- Out-of-range pages return an empty `items` array; `totalCount` and `totalPages` still describe the filtered result set.

**Request**

```http
GET /api/tickets?status=Open&priority=High&page=1&pageSize=20
Authorization: Bearer <accessToken>
```

**Response `200 OK`**

```json
{
  "items": [
    {
      "id": "8ff7e4a4-5fcb-4b34-ad02-452dae90aea8",
      "title": "Cannot log in to the portal",
      "status": "Open",
      "priority": "Medium",
      "createdByUserId": "cc62ee4b-3484-40c8-8358-eef49e519d02",
      "createdAtUtc": "2026-12-21T13:08:21.466997+00:00",
      "updatedAtUtc": "2026-12-21T13:08:21.466997+00:00"
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1,
  "totalPages": 1
}
```

List items are summaries: they do **not** include `description` or `comments`. Use `GET /api/tickets/{id}` for the full ticket.

If there are no matches:

```json
{
  "items": [],
  "page": 1,
  "pageSize": 20,
  "totalCount": 0,
  "totalPages": 0
}
```

**Errors**

| Status | When | Body |
| --- | --- | --- |
| `400` | `page < 1`, `pageSize` outside `1..50`, invalid `status`/`priority` value | `ProblemDetails` with `errors` |
| `401` | Missing/invalid token | Middleware response |
| `403` | Authenticated user has neither `Customer` nor `Agent` role | Empty body |

---

### `GET /api/tickets/{id}`

Returns one ticket with its comments.

- **Access:** the customer who created the ticket, or any `Agent`
- **Rate limit:** none
- **Request body:** none

**Path parameter**

| Parameter | Type | Notes |
| --- | --- | --- |
| `id` | UUID | Ticket id |

**Request**

```http
GET /api/tickets/8ff7e4a4-5fcb-4b34-ad02-452dae90aea8
Authorization: Bearer <accessToken>
```

**Response `200 OK`**

```json
{
  "id": "8ff7e4a4-5fcb-4b34-ad02-452dae90aea8",
  "title": "Cannot log in to the portal",
  "description": "I get an error every time I try to sign in.",
  "status": "InProgress",
  "priority": "High",
  "createdByUserId": "cc62ee4b-3484-40c8-8358-eef49e519d02",
  "createdAtUtc": "2026-12-21T13:08:21.466997+00:00",
  "updatedAtUtc": "2026-12-21T13:08:21.721107+00:00",
  "comments": [
    {
      "id": "6131fb27-6620-4179-a227-ed29b3637412",
      "authorId": "cc62ee4b-3484-40c8-8358-eef49e519d02",
      "body": "Adding more detail for the agent.",
      "createdAtUtc": "2026-12-21T13:08:21.622234+00:00"
    }
  ]
}
```

Comments are ordered oldest first (`createdAtUtc`, then `id`).

**Errors**

| Status | When | Body |
| --- | --- | --- |
| `401` | Missing/invalid token | Middleware response |
| `404` | Ticket does not exist **or** it belongs to another customer | `ProblemDetails`: title `Ticket not found`, detail `The ticket was not found.` |

The `404` for another customer's ticket is deliberate: it does not reveal that the ticket exists. To an agent, an existing ticket is always visible.

Example `404`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Ticket not found",
  "status": 404,
  "detail": "The ticket was not found.",
  "traceId": "00-ff91c777ad69d1071c03d8a693193b0b-54af0c030491ccca-02"
}
```

---

### `PATCH /api/tickets/{id}`

Lets an agent change a ticket's status and/or priority.

- **Access:** `Agent` only
- **Rate limit:** none

**Path parameter:** `id` (UUID)

**Request body**

| Field | Type | Required | Rules |
| --- | --- | --- | --- |
| `status` | string enum | No* | One of `Open`, `InProgress`, `Resolved`, `Closed` |
| `priority` | string enum | No* | One of `Low`, `Medium`, `High`, `Urgent` |

\*At least one of `status` or `priority` must be provided. Sending both is allowed and both are updated together. Sending `{}` returns `400`.

**Status rules:** any non-closed ticket can move to any of the four statuses — this is deliberately permissive, not a strict transition graph. Once a ticket is `Closed`, it is terminal: no further status/priority update or comment is allowed.

```json
{
  "status": "InProgress",
  "priority": "High"
}
```

**Response `200 OK`** — returns the full ticket detail (same shape as `GET /api/tickets/{id}`) with updated fields, comments included, and a new `updatedAtUtc`. `createdAtUtc` never changes.

**Errors**

| Status | When | Body |
| --- | --- | --- |
| `400` | Empty body, both fields null, or invalid enum value | `ProblemDetails` with `errors` |
| `401` | Missing/invalid token | Middleware response |
| `403` | Authenticated user is not an `Agent` (for example, the customer who owns the ticket) | Empty body |
| `404` | Unknown ticket id | `ProblemDetails`: title `Ticket not found` |
| `409` | Ticket is already `Closed` | `ProblemDetails`: title `Ticket is closed`, detail `Closed tickets cannot be modified.` |

Example `400` for `{}`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "Status": ["At least one of status or priority must be provided."],
    "Priority": ["At least one of status or priority must be provided."]
  },
  "traceId": "00-fc20b7bd280452fa8098dc9b3a92c329-51d333f45c875165-02"
}
```

Example `409`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Ticket is closed",
  "status": 409,
  "detail": "Closed tickets cannot be modified.",
  "traceId": "00-c5b1bba38a6542662ecbdefe526568f8-b79a36aecd61af0a-02"
}
```

---

### `POST /api/tickets/{id}/comments`

Adds a comment to a ticket. The comment author is the authenticated user.

- **Access:** the customer who owns the ticket, or any `Agent`
- **Rate limit:** none

**Path parameter:** `id` (UUID)

**Request body**

| Field | Type | Required | Rules |
| --- | --- | --- | --- |
| `body` | string | Yes | 1–2000 characters; leading/trailing whitespace trimmed before saving |

```json
{
  "body": "Adding more detail for the agent."
}
```

**Response `201 Created`** — includes a `Location` header pointing to `GET /api/tickets/{id}`.

```json
{
  "id": "6131fb27-6620-4179-a227-ed29b3637412",
  "authorId": "cc62ee4b-3484-40c8-8358-eef49e519d02",
  "body": "Adding more detail for the agent.",
  "createdAtUtc": "2026-12-21T13:08:21.622234+00:00"
}
```

Side effect: the ticket's `updatedAtUtc` is set to the comment time. The new comment appears in subsequent ticket detail responses.

**Errors**

| Status | When | Body |
| --- | --- | --- |
| `400` | Missing/empty/whitespace-only or longer than 2000 characters | `ProblemDetails` with `errors` |
| `401` | Missing/invalid token | Middleware response |
| `404` | Unknown ticket id **or** the caller is a customer who does not own the ticket | `ProblemDetails`: title `Ticket not found` |
| `409` | Ticket is `Closed` | `ProblemDetails`: title `Ticket is closed`, detail `Closed tickets cannot be modified.` |

---

## Testing it with curl

```bash
BASE=https://localhost:7248

# 1. Register a customer
curl -sk -X POST "$BASE/api/auth/register" \
  -H 'Content-Type: application/json' \
  -d '{"email":"customer@example.com","password":"Customer123!"}'

# 2. Login and keep the token
TOKEN=$(curl -sk -X POST "$BASE/api/auth/login" \
  -H 'Content-Type: application/json' \
  -d '{"email":"customer@example.com","password":"Customer123!"}' \
  | python3 -c 'import json,sys; print(json.load(sys.stdin)["accessToken"])')

# 3. Create a ticket
curl -sk -X POST "$BASE/api/tickets" \
  -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{"title":"Cannot log in to the portal","description":"I get an error every time I try to sign in."}'

# 4. Read it back
curl -sk "$BASE/api/tickets" -H "Authorization: Bearer $TOKEN"
```

The `.http` file also logs in as the seeded agent and shows triage/comment/close requests.

## Security and best practices

### Implemented

- **Password storage:** ASP.NET Core Identity hashes passwords; plaintext passwords are never stored or returned.
- **Password policy:** minimum 8 characters with uppercase, lowercase, digit and non-alphanumeric requirements; enforced both by request validation and Identity.
- **JWT validation:** issuer, audience, lifetime and signing key are validated; only `HS256` is accepted (`ValidAlgorithms` pinned); 30-second clock skew; token lifetime defaults to 60 minutes.
- **Secrets:** `Jwt:Key` and `Seed:AgentPassword` are read from .NET user secrets locally and are not committed. The committed PostgreSQL credentials are local development credentials only.
- **Role authorization:** `[Authorize(Roles = ...)]` on create/triage and explicit owner/agent checks on reads and comments. Agents cannot create tickets; customers cannot triage.
- **Object-level authorization:** customers can only read/comment on their own tickets; another customer's ticket returns `404`, not `403`, to avoid confirming its existence.
- **Mass-assignment protection:** endpoints accept dedicated request DTOs; fields such as `createdByUserId`, `status`, `priority` on create, and roles cannot be supplied by the client.
- **Input validation:** required fields, length limits, email format, enum validation, `pageSize` cap, and a custom "at least one field" rule for PATCH.
- **Rate limiting:** `register` and `login` share a fixed-window limiter (10 requests per 60 seconds per client IP by default) and return `429` with `ProblemDetails` when exceeded. Configurable via `RateLimiting:AuthPermitLimit` and `RateLimiting:AuthWindowSeconds`.
- **SQL injection resistance:** all database access goes through EF Core parameterized queries; there is no raw SQL.
- **No account enumeration on login:** unknown email and wrong password return the same `401` message.
- **Error hygiene:** unhandled exceptions go through the exception handler with `ProblemDetails`; validation errors do not expose stack traces. OpenAPI is mapped only in Development.
- **Transport:** HTTPS redirection is enabled; HSTS is added outside Development.
- **CORS:** no permissive CORS policy is configured, so browsers cannot call it cross-origin by default. Add explicit allowed origins only if a frontend is introduced.
- **Health endpoint:** public health returns only `Healthy`/`Unhealthy`, not connection strings or exception details.
- **Tests:** domain rules, authentication, role boundaries, owner isolation, closed-ticket conflicts, validation, pagination/filtering and rate limiting.

### Known limitations / not production-hardened

- **No refresh tokens, logout/revocation, or token rotation.** A stolen JWT stays valid until it expires. The 60-minute lifetime limits exposure.
- **No email verification, password reset, or two-factor authentication.**
- **No account lockout.** Repeated failed logins are constrained by the rate limiter, not by Identity lockout counters.
- **Registration returns `409` for an existing email**, which reveals whether an account exists. Login does not.
- **Rate limiting is in-memory and per API instance.** It keys on the connection's remote IP; behind a reverse proxy, configure forwarded headers so the real client IP is used. A distributed store (for example Redis) would be needed for multiple instances.
- **Automatic migration + demo seeding at startup** is convenient for local/demo use, not a production migration strategy. Set a strong `Seed:AgentPassword` or omit it to skip seeding.
- **No audit log, request logging, metrics, or alerting** beyond the `traceId` in `ProblemDetails`.
- **No concurrency token on tickets**, so two simultaneous agent updates follow last-write-wins.
- **No Swagger/Scalar UI is bundled** — the OpenAPI JSON and HTTP request file are available instead.

## Tests

```bash
dotnet test
```

- **5 unit tests** cover ticket creation, updates, comments and the closed-ticket rule.
- **7 integration tests** start a real PostgreSQL Testcontainer, boot the API with `WebApplicationFactory`, and exercise health, auth, role/ownership rules, triage, closed-ticket conflicts, filters/pagination, validation and rate limiting (429).

Docker must be running for the integration tests. The test fixture uses a throwaway PostgreSQL container and its own test configuration, so tests do not touch the development database. Tests raise the auth rate limit so the normal test suite does not trip it; a dedicated test uses a low limit to verify `429`.

## Design decisions

- **`AddIdentityCore` instead of `AddIdentity`** — avoids cookie authentication competing with JWT as the default scheme for an API.
- **One API project** — small enough that Domain/Infrastructure/Application projects would add ceremony without benefit. Folders keep concerns separated.
- **Domain methods on `Ticket`** — the closed-ticket rule lives in the domain (`Ticket.Update`, `Ticket.AddComment`) and is unit-tested independently of HTTP and EF Core.
- **Options pattern for JWT, rate limiting and DbContext configuration** — values resolve from final configuration, which keeps tests isolated and avoids eager config reads in `Program.cs`.
- **Database constraints and indexes** — string enums, max lengths, foreign keys to Identity users, and indexes on ticket owner/status/priority/timestamps.
- **Owner checks return `404`** — prevents leaking the existence of other customers' tickets.
- **Testcontainers** — integration tests run against real PostgreSQL behavior rather than EF Core's in-memory provider.

## Possible next steps

- Refresh tokens and token revocation
- Account lockout and email verification
- Ticket assignment and audit history
- Attachments and email notifications
- Swagger/Scalar UI over the existing OpenAPI document
- Structured logging with correlation IDs and metrics
- Distributed rate limiting and Dockerfile/deployment pipeline

## License

This project is licensed under the [MIT License](LICENSE) — © 2026 Emmanuel Onwe.
