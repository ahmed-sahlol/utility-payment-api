# Utility Payment System

A full-stack application for paying electricity, water and gas bills, built around one question: **what happens when a payment request is retried, repeated or interrupted?**

Clients retry on bad networks, users double-click, two requests arrive at the same moment, and servers crash half-way through a payment. This project handles each of those cases explicitly, and proves it with integration tests that run against a real PostgreSQL database.

- **Backend:** ASP.NET Core 10 Minimal API, PostgreSQL (Npgsql, parameterized SQL), JWT authentication
- **Frontend:** React 18 + Vite + Tailwind CSS
- **Quality:** 9 xUnit integration tests on real PostgreSQL (Testcontainers) and a GitHub Actions pipeline

---

## The problems this project solves

| Problem | How it is handled | Proven by test |
|---|---|---|
| A client retries a request and the user is charged twice | `Idempotency-Key` header plus a SHA-256 hash of the request. A retry returns the original payment instead of creating a new one. | `SameKeyAndPayload_ReturnsTheOriginalPayment` |
| A key is reused for a different request | The stored hash does not match, so the API answers `409 Conflict`. | `SameKeyWithDifferentPayload_ReturnsConflict` |
| Several identical requests arrive at the same time | The key is reserved inside a transaction with a primary key on `(user_id, idempotency_key)`, so only one request creates the payment. | `ConcurrentRequestsWithSameKey_CreateOnlyOnePayment` (4 concurrent requests create exactly 1 payment) |
| A payment is processed twice by concurrent calls | The payment row is locked with `FOR UPDATE` and its status is checked inside the transaction. | `ConcurrentProcessingRequests_TransitionPaymentOnlyOnce` (8 concurrent calls, exactly 1 transition) |
| The server crashes between "processing" and "finished" | A background worker finds stale `processing` payments and finalizes them. | `Recovery_FinalizesOnlyStaleProcessingPayments` |
| Two recovery workers run at once | `FOR UPDATE SKIP LOCKED` lets each worker take different rows, so nothing is lost or duplicated. | `ConcurrentRecoveryWorkers_DoNotLoseOrDuplicatePayments` (30 payments recovered exactly once) |
| One user reads or changes another user's payments | Every query is scoped by the authenticated user's ID. | covered by the user-scoped service methods |

---

## How a payment flows

```
POST /payments  (Idempotency-Key: <1-128 chars>)
   │
   ├─ validate bill type (electricity | water | gas) and amount (> 0, fits NUMERIC(12,2))
   ├─ hash the request (SHA-256) and reserve (user_id, key) in a transaction
   │     ├─ key already used, same hash      → return the original payment (200)
   │     ├─ key already used, different hash → 409 Conflict
   │     └─ new key                          → create payment as "pending" + history row (201)
   ▼
POST /payments/{id}/process
   │
   ├─ Transaction 1: lock the row (FOR UPDATE) → status "processing", outcome recorded, history row
   └─ Transaction 2: finalize to "successful" or "failed", append history row
        (if the server dies between the two, the recovery worker finishes the job)
```

**Recovery worker:** runs every 30 seconds and finalizes payments that have been in `processing` for more than a minute, 25 at a time, using `FOR UPDATE SKIP LOCKED`.

**Payment processor:** the processor is simulated (about 90% successful, 10% failed). The project demonstrates the reliability pattern around a payment provider, not a real integration.

---

## Features

- Registration and login (BCrypt password hashing, email normalization, password of at least 8 characters)
- JWT-protected, user-scoped payment operations
- Create, view, edit (while pending) and process payments
- Full payment status history (`pending → processing → successful | failed`)
- Swagger / OpenAPI documentation and a health endpoint
- React client with protected routes, payment list, creation form and payment details screens

---

## Tech stack

| Technology | Version | Role |
|---|---|---|
| ASP.NET Core Minimal API | .NET 10 | HTTP API, routing, authorization |
| Npgsql | 10.0.0 | PostgreSQL access with parameterized SQL |
| PostgreSQL | 14+ | Storage, transactions, row-level locking |
| Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.0 | JWT validation |
| BCrypt.Net-Next | 4.0.3 | Password hashing |
| Swashbuckle.AspNetCore | 6.6.2 | Swagger / OpenAPI |
| xUnit | 2.9.3 | Test framework |
| Testcontainers.PostgreSql | 4.3.0 | Disposable real PostgreSQL for tests |
| React / React Router | 18.3 / 6.28 | Web client |
| Vite | 5.4 | Dev server and build |
| Tailwind CSS | 3.4 | Styling |
| lucide-react | 0.462 | Icons |
| GitHub Actions | — | CI |

---

## Data model

Four tables (`database/schema.sql`):

- `users`: unique email, BCrypt hash.
- `payments`: bill type, `NUMERIC(12,2)` amount with a `> 0` check, status and processing result with `CHECK` constraints, and an index that makes recovery lookups cheap (`WHERE status = 'processing'`).
- `payment_status_history`: one row per status change.
- `payment_idempotency`: `(user_id, idempotency_key)` primary key, request hash, and a unique link to the payment.

---

## API routes

| Method | Route | Authentication | Description |
|---|---|---|---|
| POST | `/auth/register` | No | Create an account |
| POST | `/auth/login` | No | Sign in and receive a JWT |
| GET | `/health` | No | API health |
| POST | `/payments` | JWT + `Idempotency-Key` | Create a payment safely across client retries |
| GET | `/payments` | JWT | List the current user's payments |
| GET | `/payments/{id}` | JWT | Get a payment |
| GET | `/payments/{id}/history` | JWT | Get payment status history |
| PATCH | `/payments/{id}` | JWT | Update a pending payment |
| POST | `/payments/{id}/process` | JWT | Process a pending payment |

Supported bill types: `electricity`, `water`, `gas`.

---

## Getting started

Requirements: .NET 10 SDK, PostgreSQL 14+, Node.js 18+.

**Database**

```bash
psql -d utility_payment -f database/schema.sql
```

**API** (PowerShell)

```powershell
$env:ConnectionStrings__Default="Host=localhost;Port=5432;Database=utility_payment;Username=postgres;Password=YOUR_PASSWORD"
$env:Jwt__Secret="replace-with-a-random-secret-at-least-32-characters"
$env:ASPNETCORE_URLS="http://localhost:5000"

dotnet restore UtilityPayment.Api/UtilityPayment.Api.csproj
dotnet run --project UtilityPayment.Api
```

The API listens on `http://localhost:5000`. Swagger is at `/swagger` and the health check at `/health`.

**Frontend**

```bash
cd frontend
npm install
npm run dev
```

Vite serves the app at `http://localhost:5173`. Set `VITE_API_URL` in `frontend/.env` if the API uses a different address.

---

## Tests and CI

```bash
dotnet test UtilityPayment.Tests/UtilityPayment.Tests.csproj
```

The tests start a real PostgreSQL container with Testcontainers, so **Docker must be running**. They test the behaviour above (idempotent replay, conflict on a changed payload, concurrent creates, concurrent processing, recovery, concurrent recovery workers) plus input validation and the maximum amount that fits `NUMERIC(12,2)`.

The GitHub Actions workflow runs on every push and pull request to `master`: restore, build the API, run the PostgreSQL integration tests, then install and build the frontend.

---

## Repository structure

```text
UtilityPayment.Api/        ASP.NET Core API (Auth, Payments, Workers, Data)
UtilityPayment.Tests/      xUnit integration tests with Testcontainers
database/schema.sql        PostgreSQL schema
frontend/                  React + Vite client
.github/workflows/         CI pipeline
```

---

## Limitations and next steps

- The payment processor is simulated. A production integration would use the provider's own idempotency keys, signed callbacks, and reconciliation for uncertain outcomes.
- Idempotency records are kept indefinitely; a retention job for old keys would be the next addition.
- The API does not rate limit requests yet.
