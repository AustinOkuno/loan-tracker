import type { RouteObject } from 'react-router';
import { Layout } from './components/Layout';
import { RouteErrorBoundary } from './pages/RouteErrorBoundary';
import { DashboardPage } from './pages/DashboardPage';
import { ImportDetailPage } from './pages/ImportDetailPage';
import { ImportsPage } from './pages/ImportsPage';
import { LoanDetailPage } from './pages/LoanDetailPage';
import { LoansPage } from './pages/LoansPage';
import { NotFoundPage } from './pages/NotFoundPage';

export const routes: RouteObject[] = [
  {
    element: <Layout />,
    errorElement: <RouteErrorBoundary />,
    children: [
      { index: true, element: <DashboardPage /> },
      { path: 'loans', element: <LoansPage /> },
      { path: 'loans/:id', element: <LoanDetailPage /> },
      { path: 'imports', element: <ImportsPage /> },
      { path: 'imports/:id', element: <ImportDetailPage /> },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
];
