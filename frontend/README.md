# Utility Payments Web

React frontend for [utility-payment-api](https://github.com/ahmed-sahlol/utility-payment-api).

## Run

1. Start the API (`npm start` in the backend, default http://localhost:3000).
2. Add CORS to the backend `app.js`:
   `const cors = require('cors'); app.use(cors({ origin: 'http://localhost:5173' }));`
3. Here:
   ```
   cp .env.example .env
   npm install
   npm run dev
   ```

## Structure

- `src/api.js` — the only place that talks to the server (token header, 401 handling, response normalizing)
- `src/AuthContext.jsx` — user + token state, `login` / `logout`
- `src/ProtectedRoute.jsx` — redirects to /login when there is no token
- `src/pages/` — Login, Register, Payments, NewPayment, PaymentDetails
