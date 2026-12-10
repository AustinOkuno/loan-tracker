import { Link } from 'react-router';
import { EmptyState } from '../components/States';

export function NotFoundPage() {
  return (
    <EmptyState title="Page not found">
      <p>
        That page does not exist.{' '}
        <Link to="/" className="text-accent font-medium underline-offset-2 hover:underline">
          Back to the dashboard
        </Link>
      </p>
    </EmptyState>
  );
}
