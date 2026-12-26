# .NET 8 Clean Architecture Boilerplate

A production-ready, clean-code **.NET 8 Web API** boilerplate built with **Clean Architecture** and modern C# practices. Every essential backend capability is wired up and ready to use out of the box.

## Features

- **Clean Architecture**: Strict separation of `Domain`, `Application`, `Infrastructure`, and `Api` layers.
- **Routing & API Versioning**: URL segment (`api/v1/...`) and header (`X-Api-Version`) versioning via `Asp.Versioning`, plus Swagger/OpenAPI with JWT & custom header support.
- **Full CRUD Feature (`Products`)**: Pagination, search/category filtering, soft-delete, SKU uniqueness, FluentValidation, Redis read-through caching, and Kafka event publishing.
- **Database & EF Core Migrations**: PostgreSQL (`Npgsql.EntityFrameworkCore.PostgreSQL`), Fluent API entity configurations, automatic auditing (`CreatedAtUtc`, `UpdatedAtUtc`, `CreatedBy`, `UpdatedBy`), initial migration included, auto-migrate option, and database seeding.
- **Redis Distributed Caching**: `ICacheService` backed by `StackExchange.Redis` (with automatic fallback to `DistributedMemoryCache` when `Redis:Enabled=false`).
- **Apache Kafka Messaging**: Idempotent `Confluent.Kafka` producer with `X-Correlation-Id` header propagation and a `BackgroundService` consumer worker (`ProductEventsConsumerWorker`).
- **Background Scheduler / Jobs (Quartz.NET)**: Cron-scheduled jobs (`CleanupExpiredTokensJob`, `SystemHeartbeatJob`) with `[DisallowConcurrentExecution]` and graceful shutdown.
- **Authentication & Authorization**: JWT Bearer access tokens, refresh token rotation, BCrypt password hashing, and Role/Policy-based authorization (`Admin`, `User`).
- **Middleware Pipeline**:
  - `CorrelationIdMiddleware` (`X-Correlation-Id` propagation to response headers, `Activity`, and Serilog `LogContext`)
  - `SecurityHeadersMiddleware` (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`)
  - `IdempotencyMiddleware` (`Idempotency-Key` with SHA-256 request payload verification and `X-Idempotent-Replayed` header)
  - `GlobalExceptionMiddleware` (RFC 7807 `ProblemDetails`, structured error codes, correlation ID, safe production messages)
  - Built-in Rate Limiting (`FixedWindowLimiter`) & CORS
- **External API Integration**: Typed `HttpClient` (`ExternalApiClient`) with `Microsoft.Extensions.Http.Resilience` (Polly retry, circuit breaker, timeout), correlation ID forwarding, and duration metrics.
- **Helpers**: `StringHelper` (slugify, email masking, truncate, SKU normalization), `HashHelper` (SHA-256), `DateTimeHelper`, and `Guard` clauses.
- **Observability (Logging & Metrics)**:
  - Structured logging with **Serilog** enriched with `CorrelationId`, `MachineName`, and `ThreadId`.
  - **OpenTelemetry** tracing & metrics + custom `System.Diagnostics.Metrics` counters/histograms exposed at `/metrics` (Prometheus format).
  - Health checks at `/health` (liveness) and `/health/ready` (PostgreSQL & Redis readiness).
- **Unit Tests**: xUnit + Moq + FluentAssertions covering services, helpers, validators, and middleware.

---

## Project Structure

```text
DotNetBoilerplate.sln
├── docker-compose.yml              # API + PostgreSQL 16 + Redis 7 + Kafka (KRaft)
├── Dockerfile                      # Multi-stage .NET 8 production image
├── .env.example                    # Sample environment variables
├── src/
│   ├── DotNetBoilerplate.Domain/
│   │   ├── Common/                 # BaseEntity, AuditableEntity, PagedList, Result
│   │   ├── Entities/               # User, RefreshToken, Product, IdempotencyRecord
│   │   ├── Enums/                  # UserRoles
│   │   ├── Exceptions/             # AppException, NotFound, Conflict, Validation, Unauthorized, Forbidden
│   │   └── Interfaces/             # Repositories, UnitOfWork, Cache, Kafka, Token, Metrics
│   ├── DotNetBoilerplate.Application/
│   │   ├── Common/Helpers/         # StringHelper, HashHelper, DateTimeHelper, Guard
│   │   ├── DTOs/                   # ApiResponse, Auth, Products, External
│   │   ├── Events/                 # KafkaTopics, ProductEvent
│   │   ├── Services/               # AuthService, ProductService
│   │   └── Validators/             # FluentValidation validators
│   ├── DotNetBoilerplate.Infrastructure/
│   │   ├── Caching/                # RedisCacheService
│   │   ├── ExternalApis/           # ExternalApiClient (Resilient HttpClient)
│   │   ├── Jobs/                   # Quartz.NET scheduled jobs
│   │   ├── Messaging/              # KafkaProducerService & ProductEventsConsumerWorker
│   │   ├── Observability/          # AppMetrics (OpenTelemetry Meter)
│   │   ├── Persistence/            # ApplicationDbContext, Configurations, Repositories, Migrations, Seeder
│   │   └── Security/               # JwtSettings, TokenService, PasswordHasher
│   └── DotNetBoilerplate.Api/
│       ├── Controllers/V1/         # Auth, Products, ExternalIntegration, System
│       ├── Extensions/             # Versioning, JWT, Swagger, OpenTelemetry, HealthChecks
│       ├── Middleware/             # CorrelationId, SecurityHeaders, Idempotency, GlobalException
│       ├── Services/               # CurrentUserService
│       └── Program.cs
└── tests/
    └── DotNetBoilerplate.UnitTests/
        ├── Helpers/
        ├── Middleware/
        ├── Services/
        └── Validators/
```

---

## Quick Start

### Option 1: Run Full Stack with Docker Compose (Recommended)

Starts **API**, **PostgreSQL 16**, **Redis 7**, and **Apache Kafka (KRaft)** automatically, applies EF Core migrations, and seeds initial data:

```bash
docker compose up --build
```

- **Swagger UI**: `http://localhost:8080/swagger`
- **Health (Liveness)**: `http://localhost:8080/health`
- **Health (Readiness)**: `http://localhost:8080/health/ready`
- **Prometheus Metrics**: `http://localhost:8080/metrics`

### Option 2: Run Locally with .NET 8 SDK

1. Start dependencies (PostgreSQL, Redis, Kafka) via Docker:
   ```bash
   docker compose up -d postgres redis kafka
   ```
2. Update connection strings in `src/DotNetBoilerplate.Api/appsettings.Development.json` (or copy `.env.example`).
3. Restore, build, and run:
   ```bash
   dotnet restore
   dotnet run --project src/DotNetBoilerplate.Api
   ```

---

## Default Seeded Accounts

When `Database:AutoMigrate` is `true`, `DatabaseSeeder` creates two accounts on first startup:

| Role  | Email                     | Password    |
|-------|---------------------------|-------------|
| Admin | `admin@boilerplate.local` | `Admin123!` |
| User  | `user@boilerplate.local`  | `User1234!` |

---

## Database Migrations (EF Core)

An initial migration (`20261226000000_InitialCreate`) is already included. To add new migrations or apply them manually:

```bash
# Install EF Core CLI tool (once)
dotnet tool install --global dotnet-ef

# Add a new migration
dotnet ef migrations add <MigrationName> \
  --project src/DotNetBoilerplate.Infrastructure \
  --startup-project src/DotNetBoilerplate.Api \
  --output-dir Persistence/Migrations

# Apply migrations to database
dotnet ef database update \
  --project src/DotNetBoilerplate.Infrastructure \
  --startup-project src/DotNetBoilerplate.Api
```

---

## API Endpoints Overview

### Authentication (`/api/v1/auth`)
| Method | Endpoint                | Auth      | Description |
|--------|-------------------------|-----------|-------------|
| POST   | `/api/v1/auth/register` | Public    | Register a new user and return JWT + refresh token |
| POST   | `/api/v1/auth/login`    | Public    | Authenticate and return JWT + refresh token |
| POST   | `/api/v1/auth/refresh`  | Public    | Rotate refresh token and issue new access token |
| GET    | `/api/v1/auth/me`       | Bearer    | Get current authenticated user profile |

### Products CRUD (`/api/v1/products`)
| Method | Endpoint                     | Auth            | Description |
|--------|------------------------------|-----------------|-------------|
| GET    | `/api/v1/products`           | Public          | Paginated list (`page`, `pageSize`, `search`, `category`) |
| GET    | `/api/v1/products/{id}`      | Public          | Get product by ID (Redis read-through cache) |
| POST   | `/api/v1/products`           | Bearer          | Create product (supports `Idempotency-Key`, publishes Kafka event) |
| PUT    | `/api/v1/products/{id}`      | Bearer          | Update product & refresh cache |
| DELETE | `/api/v1/products/{id}`      | Bearer (`Admin`)| Soft-delete product, evict cache, publish Kafka event |

### External API Integration (`/api/v1/external`)
| Method | Endpoint                       | Auth   | Description |
|--------|--------------------------------|--------|-------------|
| GET    | `/api/v1/external/posts`       | Bearer | Fetch posts from external API with Polly resilience |
| GET    | `/api/v1/external/posts/{id}`  | Bearer | Fetch single post by ID |

### System & Observability
| Method | Endpoint              | Description |
|--------|-----------------------|-------------|
| GET    | `/api/v1/system/info` | Service metadata and active `CorrelationId` |
| GET    | `/health`             | Liveness probe |
| GET    | `/health/ready`       | Readiness probe (PostgreSQL + Redis) |
| GET    | `/metrics`            | OpenTelemetry / Prometheus metrics |

---

## Headers, Correlation & Idempotency

### Correlation ID
Send `X-Correlation-Id: <your-trace-id>` on any request (or omit it to auto-generate one). The middleware:
- Echoes `X-Correlation-Id` in the response header.
- Attaches it to Serilog log entries (`[{CorrelationId}]`), `Activity.Current`, and `ApiResponse.CorrelationId`.
- Propagates it to outbound HTTP calls (`ExternalApiClient`) and Kafka message headers.

### Idempotency
Send `Idempotency-Key: <unique-key>` on `POST`, `PUT`, or `PATCH` requests:
- Successful `2xx` responses are cached for 24 hours keyed by method + path + key.
- Replaying the same key with the **same payload** returns the cached response with header `X-Idempotent-Replayed: true`.
- Reusing the same key with a **different payload** returns `409 Conflict` (`IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_PAYLOAD`).

Example:
```bash
curl -X POST http://localhost:8080/api/v1/products \
  -H "Authorization: Bearer <ACCESS_TOKEN>" \
  -H "Content-Type: application/json" \
  -H "X-Correlation-Id: req-2026-001" \
  -H "Idempotency-Key: create-prod-001" \
  -d '{
    "name": "USB-C Docking Station",
    "sku": "DOCK-USBC-01",
    "description": "12-in-1 Thunderbolt dock",
    "price": 199.99,
    "stock": 30,
    "category": "Hardware"
  }'
```

---

## Error Handling Format

All errors return RFC 7807 `application/problem+json`:

```json
{
  "type": "https://httpstatuses.com/404",
  "title": "RESOURCE_NOT_FOUND",
  "status": 404,
  "detail": "Product with identifier '00000000-0000-0000-0000-000000000000' was not found.",
  "instance": "/api/v1/products/00000000-0000-0000-0000-000000000000",
  "errorCode": "RESOURCE_NOT_FOUND",
  "correlationId": "req-2026-001",
  "timestampUtc": "2026-12-26T12:00:00Z"
}
```

---

## Configuration Flags

| Section    | Key                       | Default | Description |
|------------|---------------------------|---------|-------------|
| `Database` | `AutoMigrate`             | `true`  | Automatically run EF Core migrations and seed on startup |
| `Redis`    | `Enabled`                 | `true`  | Enable Redis; falls back to in-memory distributed cache when `false` |
| `Kafka`    | `Enabled`                 | `false` | Enable Kafka producer and background consumer worker |
| `Quartz`   | `Enabled`                 | `true`  | Enable Quartz.NET scheduled background jobs |
| `Jwt`      | `SecretKey`               | *(set in env)* | Symmetric signing key (minimum 32 characters; override via env in production) |

---

## Running Unit Tests

```bash
dotnet test --verbosity normal
```

To collect code coverage:
```bash
dotnet test --collect:"XPlat Code Coverage"
```
