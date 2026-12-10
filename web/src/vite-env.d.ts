/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** API origin for production builds; empty = same origin. */
  readonly VITE_API_BASE_URL?: string;
  /** "true" to serve the API from MSW mocks in the browser (npm run dev:mock). */
  readonly VITE_USE_MOCKS?: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}
