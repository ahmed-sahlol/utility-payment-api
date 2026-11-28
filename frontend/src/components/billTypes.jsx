import { Droplet, Flame, Zap } from 'lucide-react';

export const BILL_TYPES = [
  { value: 'electricity', label: 'Electricity', Icon: Zap },
  { value: 'water', label: 'Water', Icon: Droplet },
  { value: 'gas', label: 'Gas', Icon: Flame },
];

export const billMeta = (value) => BILL_TYPES.find((b) => b.value === value) ?? BILL_TYPES[0];

export function BillIcon({ type, size = 18 }) {
  const { Icon } = billMeta(type);
  return (
    <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-brand-soft text-brand">
      <Icon size={size} />
    </span>
  );
}
