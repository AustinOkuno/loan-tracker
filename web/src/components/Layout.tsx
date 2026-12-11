import { CodeXml, FileUp, LayoutDashboard, ListChecks, Menu, ShieldCheck, X } from 'lucide-react';
import { IS_DEMO } from '../api/client';
import { useEffect, useState } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router';

const NAV = [
  { to: '/', label: 'Dashboard', icon: LayoutDashboard, end: true },
  { to: '/loans', label: 'Loans', icon: ListChecks, end: false },
  { to: '/imports', label: 'Imports', icon: FileUp, end: false },
] as const;

const REPO_URL = 'https://github.com/AustinOkuno/loan-tracker';

/** Shown on the static live demo so visitors know what they are looking at and where the code is. */
function DemoBanner() {
  return (
    <div
      data-testid="demo-banner"
      className="mb-6 flex flex-col gap-2 rounded-xl border border-sky-200 bg-sky-50 px-4 py-3 text-sm text-sky-950 sm:flex-row sm:items-center sm:justify-between"
    >
      <p>
        <span className="font-semibold">Live demo.</span> Generated portfolio of fictional loans,
        answered in your browser. Try importing a sample lender file on the Imports page. The real
        system is a .NET 10 API on PostgreSQL.
      </p>
      <a
        href={REPO_URL}
        className="inline-flex shrink-0 items-center gap-1.5 rounded-md bg-sky-900 px-3 py-1.5 font-medium text-white hover:bg-sky-800"
      >
        <CodeXml className="size-4" aria-hidden />
        View source
      </a>
    </div>
  );
}

function Brand() {
  return (
    <div className="flex items-center gap-2.5">
      <span className="grid size-8 place-items-center rounded-lg bg-white/10" aria-hidden>
        <ShieldCheck className="size-5 text-sky-200" />
      </span>
      <span className="text-[15px] leading-tight font-semibold text-white">
        Loan Insurance Tracker
      </span>
    </div>
  );
}

function NavItems({ onNavigate }: { onNavigate?: () => void }) {
  return (
    <ul className="space-y-1">
      {NAV.map(({ to, label, icon: Icon, end }) => (
        <li key={to}>
          <NavLink
            to={to}
            end={end}
            onClick={onNavigate}
            className={({ isActive }) =>
              `flex items-center gap-3 rounded-lg px-3 py-2 text-sm font-medium transition-colors ${
                isActive
                  ? 'bg-white/12 text-white'
                  : 'text-slate-300 hover:bg-white/6 hover:text-white'
              }`
            }
          >
            <Icon className="size-4" aria-hidden />
            {label}
          </NavLink>
        </li>
      ))}
    </ul>
  );
}

export function Layout() {
  const [open, setOpen] = useState(false);
  const location = useLocation();
  const mocked = import.meta.env.VITE_USE_MOCKS === 'true' && !IS_DEMO;

  useEffect(() => {
    // Close the mobile drawer whenever the route changes.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    setOpen(false);
  }, [location.pathname]);

  return (
    <div className="min-h-screen lg:flex">
      <a
        href="#main"
        className="sr-only z-50 rounded bg-white px-3 py-2 focus:not-sr-only focus:fixed focus:top-2 focus:left-2"
      >
        Skip to content
      </a>

      {/* Desktop sidebar */}
      <aside className="bg-navy-900 hidden w-60 shrink-0 lg:flex lg:flex-col">
        <div className="sticky top-0 flex h-screen flex-col px-4 py-5">
          <Brand />
          <nav aria-label="Main" className="mt-8 flex-1">
            <NavItems />
          </nav>
          <p className="px-3 text-xs leading-relaxed text-slate-400">
            Collateral insurance tracking for lender-placed insurance servicing.
            {mocked && (
              <span className="mt-2 block font-medium text-amber-200">
                Demo mode: mock API data
              </span>
            )}
          </p>
        </div>
      </aside>

      {/* Mobile top bar + drawer */}
      <header className="bg-navy-900 sticky top-0 z-30 flex items-center justify-between px-4 py-3 lg:hidden">
        <Brand />
        <button
          type="button"
          className="rounded-md p-2 text-slate-200 hover:bg-white/10"
          aria-label={open ? 'Close menu' : 'Open menu'}
          aria-expanded={open}
          aria-controls="mobile-nav"
          onClick={() => {
            setOpen((v) => !v);
          }}
        >
          {open ? <X className="size-5" /> : <Menu className="size-5" />}
        </button>
      </header>
      {open && (
        <nav
          id="mobile-nav"
          aria-label="Main"
          className="bg-navy-900 sticky top-14 z-20 px-4 pb-4 shadow-lg lg:hidden"
        >
          <NavItems
            onNavigate={() => {
              setOpen(false);
            }}
          />
        </nav>
      )}

      <main id="main" className="min-w-0 flex-1 px-4 py-6 sm:px-6 lg:px-8 lg:py-8">
        <div className="mx-auto max-w-7xl">
          {IS_DEMO && <DemoBanner />}
          <Outlet />
        </div>
      </main>
    </div>
  );
}
