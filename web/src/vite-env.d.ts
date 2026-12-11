/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** API origin for production builds; empty = same origin. */
  readonly VITE_API_BASE_URL?: string;
  /** "true" to serve the API from MSW mocks in the browser (npm run dev:mock). */
  readonly VITE_USE_MOCKS?: string;
  /** "true" builds the static live demo: API calls are answered in the browser. */
  readonly VITE_DEMO?: string;
  /** Sub-path the app is served from, e.g. /loan-tracker/ on GitHub Pages. */
  readonly VITE_BASE?: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}
