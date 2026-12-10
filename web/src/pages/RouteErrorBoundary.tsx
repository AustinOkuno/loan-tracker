import { isRouteErrorResponse, Link, useRouteError } from 'react-router';

export function RouteErrorBoundary() {
  const error = useRouteError();
  const message = isRouteErrorResponse(error)
    ? `${error.status} ${error.statusText}`
    : error instanceof Error
      ? error.message
      : 'Unknown error';
  return (
    <div role="alert" className="mx-auto max-w-lg px-6 py-20 text-center">
      <h1 className="text-xl font-semibold">Something went wrong</h1>
      <p className="text-ink-muted mt-2 text-sm">{message}</p>
      <Link to="/" className="text-accent mt-6 inline-block text-sm font-medium hover:underline">
        Back to the dashboard
      </Link>
    </div>
  );
}
