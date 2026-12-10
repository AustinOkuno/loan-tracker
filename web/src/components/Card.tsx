import type { ReactNode } from 'react';

interface CardProps {
  title?: ReactNode;
  description?: ReactNode;
  actions?: ReactNode;
  children: ReactNode;
  className?: string;
  bodyClassName?: string;
  'data-testid'?: string;
}

export function Card({
  title,
  description,
  actions,
  children,
  className = '',
  bodyClassName = 'p-5',
  ...rest
}: CardProps) {
  return (
    <section
      className={`border-line rounded-xl border bg-white shadow-[0_1px_2px_rgba(16,24,40,0.04)] ${className}`}
      data-testid={rest['data-testid']}
    >
      {(title ?? actions) !== undefined && (
        <header className="border-line flex flex-wrap items-start justify-between gap-3 border-b px-5 py-4">
          <div className="min-w-0">
            {title !== undefined && <h2 className="text-ink text-base font-semibold">{title}</h2>}
            {description !== undefined && (
              <p className="text-ink-muted mt-0.5 text-sm">{description}</p>
            )}
          </div>
          {actions !== undefined && (
            <div className="flex shrink-0 items-center gap-2">{actions}</div>
          )}
        </header>
      )}
      <div className={bodyClassName}>{children}</div>
    </section>
  );
}
