# Utility Payment API

Backend-only utility bill payment API built with **ASP.NET Core 10**, **PostgreSQL**, and **Npgsql**. The application uses parameterized SQL directly; it does not use Entity Framework or another ORM.

## Features

- JWT authentication and user-scoped authorization.
- BCrypt password hashing.
- Payment creation, listing, retrieval, and pending-payment updates.
- Payment processing lifecycle with a persisted intermediate state.
- PostgreSQL transactions and row-level locking with `SELECT ... FOR UPDATE`.
- Background recovery using `FOR UPDATE SKIP LOCKED`.
- Payment status history.
- Swagger/OpenAPI.

## Requirements

- .NET 10 SDK
- PostgreSQL 14+
- Git

## Setup

1. Create a PostgreSQL database named `utility_payment`.
2. Run the schema:

   ```bash
   psql -d utility_payment -f database/schema.sql
   ```

3. Configure environment variables (or user secrets). Copy `.env.example` as a reference. ASP.NET Core does not load `.env` files automatically.

   PowerShell example:

   ```powershell
   $env:ConnectionStrings__Default="Host=localhost;Port=5432;Database=utility_payment;Username=postgres;Password=YOUR_PASSWORD"
   $env:Jwt__Secret="replace_with_a_long_random_secret_at_least_32_characters"
   ```

4. Run the API:

   ```bash
   dotnet restore UtilityPayment.Api/UtilityPayment.Api.csproj
   dotnet run --project UtilityPayment.Api
   ```

The API listens on the URL printed by ASP.NET Core. Swagger is available at `/swagger`, and health check at `/health`.

## Endpoints

### Authentication

| Method | Endpoint | Description |
|---|---|---|
| POST | `/auth/register` | Create an account |
| POST | `/auth/login` | Receive a JWT |

### Payments (JWT required)

| Method | Endpoint | Description |
|---|---|---|
| POST | `/payments` | Create a utility payment |
| GET | `/payments` | List the current user's payments |
| GET | `/payments/{id}` | Get one payment |
| PATCH | `/payments/{id}` | Update a pending payment |
| POST | `/payments/{id}/process` | Process a pending payment |

Bill types: `electricity`, `water`, `gas`. Amounts use C# `decimal` and PostgreSQL `NUMERIC(12,2)`; values must be greater than zero.

## Example requests

Register:

```http
POST /auth/register
Content-Type: application/json

{ "name": "Ahmed", "email": "ahmed@example.com", "password": "strong-password" }
```

Create payment:

```http
POST /payments
Authorization: Bearer YOUR_TOKEN
Content-Type: application/json

{ "billType": "electricity", "amount": 250.00 }
```

## Payment consistency notes

Processing first commits a `processing` status and a known simulated outcome. Finalization is a separate transaction. If the process stops between those transactions, the recovery worker can safely finish the payment. Recovery claims rows with `FOR UPDATE SKIP LOCKED`, preventing concurrent workers from claiming the same row.

This demo simulates a provider result. A real external payment provider requires idempotency keys and careful handling of unknown outcomes; do not hold a database row lock while making a network request.

## Project structure

```text
UtilityPayment.Api/
  Auth/
  Data/
  Payments/
  Workers/
  Program.cs
database/
  schema.sql
```

## Security

- Never commit real credentials or JWT secrets.
- Use HTTPS and secret management in production.
- Add rate limiting, refresh-token strategy, migrations, and automated tests before production use.

## License

Add a license before distributing this project.
