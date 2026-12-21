# Helpdesk API

[![CI](https://github.com/OnweEmmanuel/helpdesk-api/actions/workflows/ci.yml/badge.svg)](https://github.com/OnweEmmanuel/helpdesk-api/actions/workflows/ci.yml)

A small support ticket API built with **ASP.NET Core 11**, **EF Core**, **PostgreSQL**, **ASP.NET Core Identity** and **JWT bearer authentication**.

Customers can register, create tickets, track their own tickets and comment. Agents can see all tickets, triage them by status and priority, and reply. Closed tickets are read-only.

## Features

- ASP.NET Core Web API with controllers and OpenAPI document
- ASP.NET Core Identity for user/password management
- JWT bearer authentication with `Customer` and `Agent` roles
- Owner-scoped ticket access for customers; full triage access for agents
- Ticket comments, status and priority updates
- Status/priority filters and pagination
- Validation with `ProblemDetails` error responses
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

On startup the app applies pending migrations, creates the `Customer` and `Agent` roles, and seeds the demo agent if `Seed:AgentEmail` and `Seed:AgentPassword` are configured. This is a local/demo convenience; a production deployment would run migrations as a separate step.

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

## API

OpenAPI JSON is available in Development at `https://localhost:7248/openapi/v1.json`. The repo includes [`Helpdesk.Api/Helpdesk.Api.http`](Helpdesk.Api/Helpdesk.Api.http) with ready-to-run requests for Rider/VS Code HTTP clients.

| Method | Route | Access | Notes |
| --- | --- | --- | --- |
| `GET` | `/api/health` | Anonymous | API + database health |
| `POST` | `/api/auth/register` | Anonymous | Creates a `Customer` account |
| `POST` | `/api/auth/login` | Anonymous | Returns a JWT access token |
| `GET` | `/api/auth/me` | Authenticated | Current user id, email and roles |
| `POST` | `/api/tickets` | Customer | Create a ticket; defaults to `Open` / `Medium` |
| `GET` | `/api/tickets` | Customer, Agent | Customers see their own; agents see all. Supports `status`, `priority`, `page`, `pageSize` |
| `GET` | `/api/tickets/{id}` | Owner or Agent | Ticket detail with comments |
| `PATCH` | `/api/tickets/{id}` | Agent | Update `status` and/or `priority` |
| `POST` | `/api/tickets/{id}/comments` | Owner or Agent | Add a comment |

### Rules

- Enums use string values in JSON:
  - Status: `Open`, `InProgress`, `Resolved`, `Closed`
  - Priority: `Low`, `Medium`, `High`, `Urgent`
- A customer can only read or comment on their own tickets. Another customer's ticket returns `404` rather than `403`, so the API does not reveal whether it exists.
- Agents can read and triage all tickets and can comment on any non-closed ticket.
- A `Closed` ticket is read-only: status/priority changes and new comments return `409 Conflict`.
- `page` defaults to `1`; `pageSize` defaults to `20` and is capped at `50`.

### Error responses

Validation, auth and conflict failures use HTTP status codes with `ProblemDetails` bodies where applicable:

- `400` validation errors (for example invalid title length, empty PATCH body, invalid filter enum, `pageSize > 50`)
- `401` missing/invalid/expired token or bad login credentials
- `403` authenticated but wrong role (for example a customer trying to PATCH a ticket, or an agent trying to create one)
- `404` unknown ticket or ticket owned by someone else
- `409` duplicate registration or modifying/commenting on a closed ticket

### Example: create and triage a ticket

```bash
# Register and login as a customer
curl -sk -X POST https://localhost:7248/api/auth/register \
  -H 'Content-Type: application/json' \
  -d '{"email":"customer@example.com","password":"Customer123!"}'

TOKEN=$(curl -sk -X POST https://localhost:7248/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"email":"customer@example.com","password":"Customer123!"}' \
  | python3 -c 'import json,sys; print(json.load(sys.stdin)["accessToken"])')

# Create a ticket
curl -sk -X POST https://localhost:7248/api/tickets \
  -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{"title":"Cannot log in to the portal","description":"I get an error every time I try to sign in."}'
```

## Tests

```bash
dotnet test
```

- **5 unit tests** cover ticket creation, updates, comments and the closed-ticket rule.
- **6 integration tests** start a real PostgreSQL Testcontainer, boot the API with `WebApplicationFactory`, and exercise health, auth, role/ownership rules, triage, closed-ticket conflicts, filters/pagination and validation.

Docker must be running for the integration tests. The test fixture uses a throwaway PostgreSQL container and its own test configuration, so tests do not touch the development database.

## Design decisions

- **`AddIdentityCore` instead of `AddIdentity`** — avoids cookie authentication competing with JWT as the default scheme for an API.
- **One API project** — small enough that Domain/Infrastructure/Application projects would add ceremony without benefit. Folders keep the concerns separated.
- **Domain methods on `Ticket`** — the closed-ticket rule lives in the domain (`Ticket.Update`, `Ticket.AddComment`) and is unit-tested independently of HTTP and EF Core.
- **Options pattern for JWT and DbContext configuration** — values resolve from final configuration at startup, which keeps tests isolated and avoids eager config reads in `Program.cs`.
- **Database constraints and indexes** — string enums, max lengths, foreign keys to Identity users, and indexes on ticket owner/status/priority/timestamps.
- **Owner checks return `404`** — prevents leaking the existence of other customers' tickets.
- **Testcontainers** — integration tests run against real PostgreSQL behavior rather than EF Core's in-memory provider.

## Possible next steps

- Refresh tokens and token revocation
- Rate limiting and account lockout tuning
- Ticket assignment and audit history
- Attachments and email notifications
- Swagger/Scalar UI over the existing OpenAPI document
- Structured logging with correlation IDs and metrics
- Dockerfile and deployment pipeline

## License

No license has been added yet.
