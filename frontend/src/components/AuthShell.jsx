import { Clock, Receipt, ShieldCheck, Zap } from 'lucide-react';

const POINTS = [
  { Icon: Zap, text: 'Electricity, water and gas in one place' },
  { Icon: Clock, text: 'Track every payment from pending to done' },
  { Icon: ShieldCheck, text: 'Secure sign-in with a private session' },
];

export default function AuthShell({ title, subtitle, children }) {
  return (
    <div className="grid min-h-screen lg:grid-cols-2">
      <div className="relative hidden overflow-hidden bg-gradient-to-br from-brand to-brand-dark p-12 text-white lg:flex lg:flex-col lg:justify-between">
        <div className="absolute -right-24 -top-24 h-72 w-72 rounded-full bg-white/10" />
        <div className="absolute -bottom-32 -left-16 h-80 w-80 rounded-full bg-white/5" />
        <div className="relative flex items-center gap-2.5 font-semibold">
          <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-white/15">
            <Receipt size={18} />
          </span>
          Utility Payments
        </div>
        <div className="relative">
          <h2 className="max-w-sm text-4xl font-semibold leading-tight tracking-tight">
            Pay every bill in one place.
          </h2>
          <ul className="mt-8 space-y-4">
            {POINTS.map(({ Icon, text }) => (
              <li key={text} className="flex items-center gap-3 text-white/90">
                <span className="flex h-9 w-9 items-center justify-center rounded-lg bg-white/15">
                  <Icon size={18} />
                </span>
                {text}
              </li>
            ))}
          </ul>
        </div>
        <p className="relative text-sm text-white/60">Demo project</p>
      </div>

      <div className="flex items-center justify-center px-6 py-12">
        <div className="w-full max-w-sm">
          <span className="mb-6 flex h-11 w-11 items-center justify-center rounded-xl bg-brand text-white shadow-pop lg:hidden">
            <Receipt size={22} />
          </span>
          <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
          <p className="mb-6 mt-1 text-sm text-muted">{subtitle}</p>
          {children}
        </div>
      </div>
    </div>
  );
}
