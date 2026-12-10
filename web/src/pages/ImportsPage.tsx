import { useSearchParams } from 'react-router';
import { useImports } from '../api/queries';
import { Card } from '../components/Card';
import { ImportsTable } from '../components/ImportsTable';
import { PageHeader } from '../components/PageHeader';
import { Pagination } from '../components/Pagination';
import { EmptyState, ErrorState, LoadingState } from '../components/States';
import { UploadForm } from '../components/UploadForm';

const PAGE_SIZE = 10;

export function ImportsPage() {
  const [params, setParams] = useSearchParams();
  const page = Math.max(1, Number(params.get('page')) || 1);
  const history = useImports(page, PAGE_SIZE);

  return (
    <>
      <PageHeader
        title="Imports"
        description="Upload lender portfolio files and review import quality."
      />
      <div className="grid gap-6 xl:grid-cols-[minmax(0,5fr)_minmax(0,7fr)] xl:items-start">
        <Card title="Upload a lender file">
          <UploadForm />
        </Card>
        <Card
          title="Import history"
          description="Newest first"
          bodyClassName=""
          data-testid="import-history"
        >
          {history.isPending ? (
            <LoadingState label="Loading import history…" />
          ) : history.isError ? (
            <ErrorState
              error={history.error}
              title="Could not load import history"
              onRetry={() => void history.refetch()}
            />
          ) : history.data.items.length === 0 ? (
            <EmptyState title="No imports yet">Upload a lender file to see it here.</EmptyState>
          ) : (
            <>
              <div className={history.isPlaceholderData ? 'opacity-60' : ''}>
                <ImportsTable batches={history.data.items} />
              </div>
              <div className="border-line border-t">
                <Pagination
                  page={history.data.page}
                  pageSize={history.data.pageSize}
                  totalCount={history.data.totalCount}
                  label="imports"
                  onPageChange={(p) => {
                    setParams(p > 1 ? { page: String(p) } : {});
                  }}
                />
              </div>
            </>
          )}
        </Card>
      </div>
    </>
  );
}
