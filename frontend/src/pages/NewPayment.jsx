import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { ArrowLeft } from 'lucide-react';
import { api } from '../api.js';
import { BILL_TYPES } from '../components/billTypes.jsx';
import { parseAmount } from '../components/format.js';

export default function NewPayment() {
  const navigate = useNavigate();
  const [billType, setBillType] = useState('electricity');
  const [amount, setAmount] = useState('');
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);
  const [idempotencyKey, setIdempotencyKey] = useState(() => crypto.randomUUID());

  const submit = async (e) => {
    e.preventDefault();
    const value = parseAmount(amount);
    if (value === null) return setError('Enter an amount greater than zero.');
    setError('');
    setLoading(true);
    try {
      const payment = await api.createPayment({ billType, amount: value }, idempotencyKey);
      navigate(`/payments/${payment.id}`, { replace: true });
    } catch (err) {
      setError(err.message);
      setLoading(false);
    }
  };

  return (
    <div className="mx-auto max-w-lg">
      <Link to="/" className="mb-3 inline-flex items-center gap-1 text-sm text-brand">
        <ArrowLeft size={16} /> Back
      </Link>
      <h1 className="mb-5 text-2xl font-semibold tracking-tight">New payment</h1>

      <form onSubmit={submit} className="card space-y-5 p-6">
        <div>
          <p className="mb-2 text-xs text-muted">Bill type</p>
          <div className="grid grid-cols-3 gap-2">
            {BILL_TYPES.map(({ value, label, Icon }) => (
              <button
                type="button"
                key={value}
                onClick={() => {
                  if (billType !== value) setIdempotencyKey(crypto.randomUUID());
                  setBillType(value);
                }}
                className={`flex flex-col items-center gap-1 rounded-xl border p-3.5 text-xs font-medium transition ${
                  billType === value ? 'border-brand bg-brand-soft text-brand ring-1 ring-brand' : 'border-line text-muted hover:border-brand/40'
                }`}
              >
                <Icon size={20} />
                {label}
              </button>
            ))}
          </div>
        </div>

        <div>
          <label className="mb-1 block text-xs text-muted">Amount</label>
          <input
            className="input"
            inputMode="decimal"
            placeholder="250"
            value={amount}
            onChange={(e) => {
              if (amount !== e.target.value) setIdempotencyKey(crypto.randomUUID());
              setAmount(e.target.value);
            }}
          />
        </div>

        {error && <p className="text-sm text-[#991B1B]">{error}</p>}
        <button className="btn-primary w-full" disabled={loading}>
          {loading ? 'Creating…' : 'Create payment'}
        </button>
      </form>
    </div>
  );
}
