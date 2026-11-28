export const money = (n) =>
  Number(n).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

export const shortDate = (iso) =>
  iso ? new Date(iso).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' }) : '';

export const parseAmount = (text) => {
  const n = Number(String(text).trim());
  return Number.isFinite(n) && n > 0 ? n : null;
};
