import { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { CheckCircle2, Plus, XCircle } from 'lucide-react';
import { api } from '../api.js';
import StatusBadge from '../components/StatusBadge.jsx';
import { BillIcon, billMeta } from '../components/billTypes.jsx';
import { money, shortDate } from '../components/format.js';

const FILTERS = ['all', 'pending', 'successful', 'failed'];
const COLS = 'grid-cols-[1fr_auto] md:grid-cols-[2fr_1fr_1fr_1fr]';

export default function Payments() {
  const [payments, setPayments] = useState(null);
  const [error, setError] = useState('');
  const [filter, setFilter] = useState('all');

  useEffect(() => {
    api.getPayments().then(setPayments).catch((e) => setError(e.message));
  }, []);

  const stats = useMemo(() => {
    const list = payments ?? [];
    const pending = list.filter((p) => p.status === 'pending');
    return {
      pendingTotal: pending.reduce((s, p) => s + p.amount, 0),
      pendingCount: pending.length,
      successful: list.filter((p) => p.status === 'successful').length,
      failed: list.filter((p) => p.status === 'failed').length,
    };
  }, [payments]);

  const visible = (payments ?? []).filter((p) => filter === 'all' || p.status === filter);

  return (
    <div className="space-y-6">
      <div className="flex items-end justify-between gap-4">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight">Payments</h1>
          <p className="mt-1 text-sm text-muted">Manage and track your utility bills</p>
        </div>
        <Link to="/payments/new" className="btn-primary">
          <Plus size={18} /> New payment
        </Link>
      </div>

      <div className="grid gap-4 sm:grid-cols-3">
        <div className="relative overflow-hidden rounded-2xl bg-gradient-to-br from-brand to-brand-dark p-5 text-white shadow-pop">
          <div className="absolute -right-8 -top-8 h-28 w-28 rounded-full bg-white/10" />
          <p className="relative text-sm text-white/80">Total pending</p>
          <p className="relative mt-2 text-3xl font-semibold tracking-tight">
            {money(stats.pendingTotal)}
          </p>
          <p className="relative mt-1 text-xs text-white/70">
            {stats.pendingCount} {stats.pendingCount === 1 ? 'bill' : 'bills'} waiting
          </p>
        </div>
        <div className="card flex items-center gap-4 p-5">
          <span className="flex h-11 w-11 items-center justify-center rounded-xl bg-[#DCFCE7] text-[#166534]">
            <CheckCircle2 size={22} />
          </span>
          <div>
            <p className="text-sm text-muted">Successful</p>
            <p className="text-2xl font-semibold tracking-tight">{stats.successful}</p>
          </div>
        </div>
        <div className="card flex items-center gap-4 p-5">
          <span className="flex h-11 w-11 items-center justify-center rounded-xl bg-[#FEE2E2] text-[#991B1B]">
            <XCircle size={22} />
          </span>
          <div>
            <p className="text-sm text-muted">Failed</p>
            <p className="text-2xl font-semibold tracking-tight">{stats.failed}</p>
          </div>
        </div>
      </div>

      <div className="inline-flex rounded-xl border border-line bg-white p-1">
        {FILTERS.map((f) => (
          <button
            key={f}
            onClick={() => setFilter(f)}
            className={`rounded-lg px-3.5 py-1.5 text-sm capitalize transition ${
              filter === f ? 'bg-brand text-white shadow-sm' : 'text-muted hover:text-ink'
            }`}
          >
            {f}
          </button>
        ))}
      </div>

      {error && <p className="text-sm text-[#991B1B]">{error}</p>}
      {!payments && !error && <p className="text-sm text-muted">Loading…</p>}

      {payments && visible.length === 0 && (
        <div className="card px-6 py-14 text-center">
          <p className="font-medium">
            {payments.length === 0 ? 'No payments yet' : 'No payments match this filter'}
          </p>
          <p className="mt-1 text-sm text-muted">
            {payments.length === 0
              ? 'Create your first bill payment and it will show up here.'
              : 'Try a different filter.'}
          </p>
        </div>
      )}

      {visible.length > 0 && (
        <div className="card overflow-hidden">
          <div
            className={`hidden ${COLS} border-b border-line bg-page px-5 py-2.5 text-xs font-medium uppercase tracking-wide text-muted md:grid`}
          >
            <span>Bill</span>
            <span>Date</span>
            <span>Status</span>
            <span className="text-right">Amount</span>
          </div>
          <ul className="divide-y divide-line">
            {visible.map((p) => (
              <li key={p.id}>
                <Link
                  to={`/payments/${p.id}`}
                  className={`grid ${COLS} items-center gap-3 px-5 py-4 transition hover:bg-page`}
                >
                  <div className="flex items-center gap-3">
                    <BillIcon type={p.billType} />
                    <div>
                      <p className="text-sm font-medium">{billMeta(p.billType).label}</p>
                      <p className="text-xs text-muted md:hidden">{shortDate(p.createdAt)}</p>
                    </div>
                  </div>
                  <p className="hidden text-sm text-muted md:block">{shortDate(p.createdAt)}</p>
                  <div className="hidden md:block">
                    <StatusBadge status={p.status} />
                  </div>
                  <div className="text-right">
                    <p className="text-sm font-semibold">{money(p.amount)}</p>
                    <div className="mt-1 md:hidden">
                      <StatusBadge status={p.status} />
                    </div>
                  </div>
                </Link>
              </li>
            ))}
          </ul>
        </div>
      )}
    </div>
  );
}
