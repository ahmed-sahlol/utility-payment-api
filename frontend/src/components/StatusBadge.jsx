const STYLES = {
  pending: 'bg-[#FEF3C7] text-[#92400E]',
  processing: 'bg-[#DBEAFE] text-[#1E40AF]',
  successful: 'bg-[#DCFCE7] text-[#166534]',
  failed: 'bg-[#FEE2E2] text-[#991B1B]',
};

export default function StatusBadge({ status }) {
  return (
    <span
      className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-1 text-xs font-medium capitalize ${
        STYLES[status] ?? 'bg-brand-soft text-muted'
      }`}
    >
      <span className="h-1.5 w-1.5 rounded-full bg-current" />
      {status}
    </span>
  );
}
