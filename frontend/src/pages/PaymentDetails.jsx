import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { ArrowLeft, CheckCircle2, Pencil, XCircle } from 'lucide-react';
import { api } from '../api.js';
import StatusBadge from '../components/StatusBadge.jsx';
import { BILL_TYPES, billMeta } from '../components/billTypes.jsx';
import { money, parseAmount, shortDate } from '../components/format.js';

export default function PaymentDetails() {
  const { id } = useParams();
  const [payment, setPayment] = useState(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState(null);
  const [editing, setEditing] = useState(false);
  const [form, setForm] = useState({ billType: 'electricity', amount: '' });
  const [formError, setFormError] = useState('');

  useEffect(() => {
    api.getPayment(id).then(setPayment).catch((e) => setError(e.message));
  }, [id]);

  const refresh = () => api.getPayment(id).then(setPayment).catch(() => {});

  const startEdit = () => {
    setForm({ billType: payment.billType, amount: String(payment.amount) });
    setFormError('');
    setEditing(true);
  };

  const saveEdit = async (e) => {
    e.preventDefault();
    const amount = parseAmount(form.amount);
    if (amount === null) return setFormError('Enter an amount greater than zero.');
    setBusy(true);
    try {
      setPayment(await api.updatePayment(id, { billType: form.billType, amount }));
      setEditing(false);
    } catch (err) {
      setFormError(err.message);
      if (err.status === 409) {
        setEditing(false);
        refresh();
      }
    } finally {
      setBusy(false);
    }
  };

  const pay = async () => {
    setBusy(true);
    setResult(null);
    setPayment({ ...payment, status: 'processing' });
    try {
      const updated = await api.processPayment(id);
      setPayment(updated);
      setResult(updated.status);
    } catch (err) {
      setResult('error:' + err.message);
      refresh();
    } finally {
      setBusy(false);
    }
  };

  if (error) return <p className="text-sm text-[#991B1B]">{error}</p>;
  if (!payment) return <p className="text-sm text-muted">Loading…</p>;

  const isPending = payment.status === 'pending';

  return (
    <div className="mx-auto max-w-lg">
      <Link to="/" className="mb-3 inline-flex items-center gap-1 text-sm text-brand">
        <ArrowLeft size={16} /> Back
      </Link>

      <div className="card space-y-5 p-6">
        <div className="flex items-center justify-between">
          <h1 className="text-xl font-semibold tracking-tight">{billMeta(payment.billType).label}</h1>
          <StatusBadge status={payment.status} />
        </div>
        <p className="text-4xl font-semibold tracking-tight">{money(payment.amount)}</p>

        <dl className="divide-y divide-line border-t border-line text-sm">
          <div className="flex justify-between py-2">
            <dt className="text-muted">Payment ID</dt>
            <dd className="font-mono text-xs">{payment.id.slice(0, 8)}…{payment.id.slice(-4)}</dd>
          </div>
          <div className="flex justify-between py-2">
            <dt className="text-muted">Created</dt>
            <dd>{shortDate(payment.createdAt)}</dd>
          </div>
        </dl>

        {result === 'successful' && (
          <p className="flex items-center gap-2 rounded-lg bg-[#DCFCE7] p-3 text-sm text-[#166534]">
            <CheckCircle2 size={18} /> Payment completed
          </p>
        )}
        {result === 'failed' && (
          <p className="flex items-center gap-2 rounded-lg bg-[#FEE2E2] p-3 text-sm text-[#991B1B]">
            <XCircle size={18} /> Payment failed. Create a new payment to try again.
          </p>
        )}
        {result?.startsWith('error:') && (
          <p className="text-sm text-[#991B1B]">{result.slice(6)}</p>
        )}

        {isPending && !editing && (
          <div className="flex gap-2">
            <button className="btn-primary flex-1" onClick={pay} disabled={busy}>
              Pay now
            </button>
            <button className="btn-secondary" onClick={startEdit} disabled={busy}>
              <Pencil size={16} /> Edit
            </button>
          </div>
        )}
        {payment.status === 'processing' && <p className="text-sm text-muted">Processing…</p>}
        {payment.status === 'failed' && !result && (
          <Link to="/payments/new" className="btn-secondary w-full">
            Create a new payment
          </Link>
        )}
      </div>

      {editing && (
        <form onSubmit={saveEdit} className="card mt-4 space-y-4 p-6">
          <p className="text-sm font-medium">Edit payment</p>
          <div className="grid grid-cols-3 gap-2">
            {BILL_TYPES.map(({ value, label, Icon }) => (
              <button
                type="button"
                key={value}
                onClick={() => setForm({ ...form, billType: value })}
                className={`flex flex-col items-center gap-1 rounded-xl border p-3.5 text-xs font-medium transition ${
                  form.billType === value ? 'border-brand bg-brand-soft text-brand ring-1 ring-brand' : 'border-line text-muted hover:border-brand/40'
                }`}
              >
                <Icon size={18} />
                {label}
              </button>
            ))}
          </div>
          <input
            className="input"
            inputMode="decimal"
            value={form.amount}
            onChange={(e) => setForm({ ...form, amount: e.target.value })}
          />
          {formError && <p className="text-sm text-[#991B1B]">{formError}</p>}
          <div className="flex gap-2">
            <button className="btn-primary flex-1" disabled={busy}>
              {busy ? 'Saving…' : 'Save changes'}
            </button>
            <button type="button" className="btn-secondary" onClick={() => setEditing(false)}>
              Cancel
            </button>
          </div>
        </form>
      )}
    </div>
  );
}
