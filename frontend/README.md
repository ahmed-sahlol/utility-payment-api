# Utility Payments Web

React client for the Utility Payment API.

## Requirements

- Node.js 18+
- npm

## Setup

1. Start the ASP.NET Core API at `http://localhost:5000`.
2. Copy `.env.example` to `.env` if you need to change the API address.
3. Install dependencies and start Vite:

```bash
npm install
npm run dev
```

The development server runs at `http://localhost:5173`.

## Application

- `src/api.js` — API requests and JWT handling.
- `src/AuthContext.jsx` — authentication state.
- `src/ProtectedRoute.jsx` — routes that require authentication.
- `src/pages/` — login, registration, payment list, creation, and details.
