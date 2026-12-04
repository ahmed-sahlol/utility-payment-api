# Utility Payment System

A full-stack application for managing electricity, water, and gas bill payments.

## Technology

- **Frontend:** React 18, Vite, Tailwind CSS
- **Backend:** ASP.NET Core 10 Minimal API
- **Database:** PostgreSQL
- **Data access:** Npgsql with parameterized SQL
- **Authentication:** JWT and BCrypt

## Features

- User registration and login
- Authenticated, user-scoped payment operations
- Create, view, edit, and process utility payments
- Payment status history
- PostgreSQL transactions and row-level locking
- Recovery of interrupted payment processing
- Swagger API documentation and health endpoint

## Requirements

- .NET 10 SDK
- PostgreSQL 14 or later
- Node.js 18 or later and npm

## Database

Create a database named `utility_payment` and apply the schema:

```bash
psql -d utility_payment -f database/schema.sql
```

## Run the API

Set the required environment variables in PowerShell:

```powershell
$env:ConnectionStrings__Default="Host=localhost;Port=5432;Database=utility_payment;Username=postgres;Password=YOUR_PASSWORD"
$env:Jwt__Secret="replace-with-a-random-secret-at-least-32-characters"
$env:ASPNETCORE_URLS="http://localhost:5000"

dotnet restore UtilityPayment.Api/UtilityPayment.Api.csproj
dotnet run --project UtilityPayment.Api
```

The API listens on `http://localhost:5000`. Swagger is available at `/swagger`, and the health endpoint is `/health`.

## Run the frontend

Open another terminal:

```bash
cd frontend
npm install
npm run dev
```

Vite serves the application at `http://localhost:5173`. Set `VITE_API_URL` in `frontend/.env` if the API uses a different address.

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

Supported bill types are `electricity`, `water`, and `gas`.

## Payment processing

The current processor simulates an external payment result. Processing first locks the payment row and records a `processing` state and its outcome in one transaction. A second transaction finalizes the status and appends the corresponding history entry. The background worker checks for interrupted processing records and recovers them using `FOR UPDATE SKIP LOCKED`.

This application does not connect to a real payment provider. A production integration should use provider idempotency keys, signed callbacks, and explicit reconciliation for uncertain outcomes.

## Repository structure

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
