# Utility Payment System

Full-stack utility bill payment application.

| Layer | Technology |
|---|---|
| Frontend | React 18, Vite, Tailwind CSS |
| Backend | ASP.NET Core 10 Minimal API |
| Database | PostgreSQL |
| Data access | Npgsql + parameterized SQL (no ORM) |
| Authentication | JWT + BCrypt |

## Features

- React dashboard, registration, login, payment listing, details, and pending-payment editing.
- JWT authentication and user-scoped payment access.
- Utility payment creation and simulated processing.
- PostgreSQL `NUMERIC(12,2)` / C# `decimal` for money.
- Parameterized SQL, transactions, and `SELECT ... FOR UPDATE`.
- Persisted payment state transitions and status history.
- Background recovery using `FOR UPDATE SKIP LOCKED`.
- Swagger/OpenAPI and health endpoint.

## Prerequisites

- .NET 10 SDK
- PostgreSQL 14+
- Node.js 18+ and npm

## Database setup

Create a database named `utility_payment`, then run:

```bash
psql -d utility_payment -f database/schema.sql
```

## Start the backend

Set configuration in PowerShell (ASP.NET Core does not automatically load `.env`):

```powershell
$env:ConnectionStrings__Default="Host=localhost;Port=5432;Database=utility_payment;Username=postgres;Password=YOUR_PASSWORD"
$env:Jwt__Secret="use-a-long-random-secret-at-least-32-characters"
dotnet restore UtilityPayment.Api/UtilityPayment.Api.csproj
dotnet run --project UtilityPayment.Api
```

The API defaults to `http://localhost:5000`. Swagger is at `/swagger`; health check is `/health`.

## Start the frontend

In another terminal:

```bash
cd frontend
copy .env.example .env
npm install
npm run dev
```

Vite defaults to `http://localhost:5173`; `VITE_API_URL` points to the API. The backend CORS policy allows this origin by default.

## API

### Public

| Method | Route | Purpose |
|---|---|---|
| POST | `/auth/register` | Register a user |
| POST | `/auth/login` | Login and receive a JWT |
| GET | `/health` | Health check |

### JWT required

| Method | Route | Purpose |
|---|---|---|
| POST | `/payments` | Create a payment |
| GET | `/payments` | List current user's payments |
| GET | `/payments/{id}` | Get one owned payment |
| PATCH | `/payments/{id}` | Edit a pending payment |
| POST | `/payments/{id}/process` | Process a pending payment |

Bill types: `electricity`, `water`, `gas`.

## Payment consistency

Processing locks the pending payment row, records a simulated provider result, and commits the `processing` state. A separate transaction finalizes the payment and appends history. If the process stops between those transactions, the background worker recovers stale processing rows using `FOR UPDATE SKIP LOCKED`.

This is a learning/demo provider simulation, not a real money movement integration. A real provider integration needs idempotency keys and explicit handling of unknown provider outcomes. Do not hold a database row lock while making a network request.

## Project layout

```text
UtilityPayment.Api/
  Auth/
  Data/
  Payments/
  Workers/
  Program.cs
database/
  schema.sql
frontend/
  src/
  package.json
```

## Current status

The React source has been restored from the earlier frontend commit and its API base URL is configured for the .NET service. The migration still requires local `dotnet build`, PostgreSQL integration testing, and a frontend smoke test before production use. No real payment provider is connected.
