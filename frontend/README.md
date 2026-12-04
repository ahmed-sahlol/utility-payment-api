# Utility Payments Web

React frontend for the Utility Payment API. The UI source is preserved; its API base URL now targets the ASP.NET Core backend.

## Run

1. Start PostgreSQL and the ASP.NET Core API (default: http://localhost:5000).
2. Copy `.env.example` to `.env` and confirm `VITE_API_URL=http://localhost:5000`.
3. From this directory:

   ```bash
   npm install
   npm run dev
   ```

Vite runs the frontend at http://localhost:5173. The backend CORS policy allows this origin by default.

## Structure

- `src/api.js` — HTTP client, JWT header, 401 handling, and response normalization.
- `src/AuthContext.jsx` — user and token state.
- `src/ProtectedRoute.jsx` — protected routes.
- `src/pages/` — Login, Register, Payments, NewPayment, and PaymentDetails.
