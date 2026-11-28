# Utility Payment System

A full-stack utility bill payment application built with **Node.js, Express, PostgreSQL, and React**.

The project demonstrates backend engineering concepts such as JWT authentication, authorization, transactional payment
processing, database consistency, concurrency control, and automated recovery of interrupted payments.

## Features

### Authentication & Authorization

- User registration and login.
- Password hashing using bcrypt.
- JWT-based authentication.
- User-specific payment access and ownership protection.
- Protected frontend routes.

### Payment Management

- Create utility payments.
- View payment history and payment details.
- Update pending payments.
- Process payments with simulated success and failure outcomes.
- Track payment status transitions.

### Backend Engineering

- RESTful API using Express.js.
- PostgreSQL integration using parameterized SQL queries.
- Database transactions for consistent payment updates.
- Payment status history.
- Row-level locking with `FOR UPDATE SKIP LOCKED`.
- Automatic recovery of stale processing payments.
- Swagger/OpenAPI documentation.

### Frontend

- React-based dashboard.
- Registration and login pages.
- Payment creation and management.
- Payment details and status visualization.
- Protected routes and API integration.

## Tech Stack

| Layer             | Technologies         |
|-------------------|----------------------|
| Backend           | Node.js, Express.js  |
| Frontend          | React, Vite          |
| Database          | PostgreSQL           |
| Database Client   | node-postgres (`pg`) |
| Authentication    | JWT, bcrypt          |
| Styling           | Tailwind CSS         |
| API Documentation | Swagger / OpenAPI    |
| Testing           | Jest, Supertest      |
| Version Control   | Git, GitHub          |

## Architecture

```text
                 React Frontend
                 (Vite + React)
                       |
                       | HTTP / JSON
                       v
                Express REST API
                       |
             +---------+---------+
             |         |         |
          Routes   Middleware  Controllers
             |         |         |
             +---------+---------+
                       |
                 Service Layer
                       |
                       v
                  PostgreSQL
                       |
             +---------+---------+
             |                   |
          Payments         Status History
```

## Payment Lifecycle

Payments follow this lifecycle:

```text
       pending
          |
          v
      processing
          |
       +--+--+
       |     |
       v     v
  successful failed
```

The payment processing workflow includes:

1. A pending payment is selected for processing.
2. The payment status changes to `processing`.
3. The simulated processing result is stored.
4. The final payment status is recorded.
5. Status transitions are saved in the payment history table.

### Automatic Payment Recovery

The backend includes a background recovery job to handle interrupted payment processing.

- Runs when the server starts and every 60 seconds afterward.
- Finds payments that have remained in `processing` for more than five minutes.
- Recovers payments with a saved, valid processing result.
- Uses PostgreSQL transactions and `FOR UPDATE SKIP LOCKED` to coordinate concurrent recovery workers.
- Leaves payments with unknown outcomes unchanged rather than guessing their final status.

This demonstrates how a backend can recover from interrupted operations while preserving data consistency.

## API Endpoints

All payment endpoints require JWT authentication.

### Authentication

| Method | Endpoint         | Description                    |
|--------|------------------|--------------------------------|
| POST   | `/auth/register` | Register a new user            |
| POST   | `/auth/login`    | Authenticate and receive a JWT |

### Payments

| Method | Endpoint                | Description                           |
|--------|-------------------------|---------------------------------------|
| POST   | `/payments`             | Create a payment                      |
| GET    | `/payments`             | Get the authenticated user's payments |
| GET    | `/payments/:id`         | Get payment details                   |
| PATCH  | `/payments/:id`         | Update a pending payment              |
| POST   | `/payments/:id/process` | Process a payment                     |

### Other

| Method | Endpoint    | Description               |
|--------|-------------|---------------------------|
| GET    | `/health`   | API health check          |
| GET    | `/api-docs` | Swagger API documentation |

## Getting Started

### Prerequisites

- Node.js
- npm
- PostgreSQL

### 1. Clone the repository

```bash
git clone https://github.com/ahmed-sahlol/utility-payment-api.git
cd utility-payment-api
```

### 2. Install backend dependencies

```bash
npm install
```

### 3. Configure backend environment variables

Create a `.env` file in the root directory:

```env
PORT=3000

DB_HOST=localhost
DB_PORT=5432
DB_NAME=utility-payment-api
DB_USER=your_database_user
DB_PASSWORD=your_database_password

JWT_SECRET=your_long_random_secret
TEST_DB_NAME=utility_payment_test

CLIENT_URL=http://localhost:5173
```

Use your own PostgreSQL credentials and a strong, private JWT secret.

Make sure the required database schema is created before starting the application.

### 4. Start the backend

```bash
npm start
```

The API will run at:

`http://localhost:3000`

### 5. Set up the frontend

Open another terminal:

```bash
cd frontend
npm install
```

Create `frontend/.env`:

```env
VITE_API_URL=http://localhost:3000
```

Start the development server:

```bash
npm run dev
```

The frontend will be available at:

`http://localhost:5173`

## Running Tests

Run backend automated tests from the project root:

```bash
npm test
```

The test suite uses Jest and Supertest.

The integration tests require a separate PostgreSQL test database configured with the expected schema.

### Production Build

Build the React frontend:

```bash
cd frontend
npm run build
```

Vite generates the production files inside `frontend/dist`.

## Project Structure

```text
utility-payment-api/
│
├── controllers/
│   ├── authController.js
│   └── paymentController.js
│
├── middleware/
│   └── authMiddleware.js
│
├── routes/
│   ├── authRoutes.js
│   └── paymentRoutes.js
│
├── services/
│   ├── authService.js
│   └── paymentService.js
│
├── frontend/
│   ├── src/
│   │   ├── components/
│   │   ├── pages/
│   │   ├── App.jsx
│   │   ├── AuthContext.jsx
│   │   ├── ProtectedRoute.jsx
│   │   └── api.js
│   └── package.json
│
├── app.js
├── server.js
├── db.js
├── package.json
└── README.md
```

## Testing Results

- Backend automated tests: **45 passed**.
- Test suites: **4 passed**.
- Frontend production build: **Successful**.
- Manual testing: Registration, login, payment creation, payment details, payment updates, and payment processing.
- Authorization testing: Verified that users cannot access payments belonging to other users.

## Future Improvements

- Add payment pagination and advanced filtering.
- Introduce database migrations.
- Add rate limiting and further security hardening.
- Expand concurrency and failure-recovery tests.
- Deploy the frontend and backend.
- Add CI/CD automation.

## Author

**Ahmed Mostafa**

GitHub: [@ahmed-sahlol](https://github.com/ahmed-sahlol)

[Project Repository](https://github.com/ahmed-sahlol/utility-payment-api)