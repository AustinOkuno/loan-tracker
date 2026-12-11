/// <reference types="vitest/config" />
import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import { msw } from 'msw/vite';
import { defineConfig, loadEnv } from 'vite';

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '');
  const apiTarget = env.VITE_API_PROXY || 'http://localhost:5080';
  const useMocks = env.VITE_USE_MOCKS === 'true';

  return {
    // GitHub Pages serves the live demo from /<repo>/.
    base: env.VITE_BASE || '/',
    // The MSW plugin only serves /mockServiceWorker.js; it is never part of a normal build.
    plugins: [react(), tailwindcss(), ...(useMocks ? [msw({ mode: 'worker-only' })] : [])],
    build: {
      rolldownOptions: {
        output: {
          // Long-lived vendor chunks: app deploys do not bust the cached chart/React bundles.
          codeSplitting: {
            groups: [
              { name: 'charts', test: /node_modules[\\/](recharts|victory-vendor|d3-|es-toolkit)/ },
              {
                name: 'react',
                test: /node_modules[\\/](react|react-dom|react-router|scheduler)[\\/]/,
              },
              { name: 'vendor', test: /node_modules[\\/]/ },
            ],
          },
        },
      },
    },
    server: {
      port: 5173,
      proxy: {
        '/api': { target: apiTarget, changeOrigin: true },
        '/health': { target: apiTarget, changeOrigin: true },
      },
    },
    preview: {
      proxy: {
        '/api': { target: apiTarget, changeOrigin: true },
        '/health': { target: apiTarget, changeOrigin: true },
      },
    },
    test: {
      globals: true,
      environment: 'jsdom',
      setupFiles: ['./src/test/setup.ts'],
      css: false,
      restoreMocks: true,
    },
  };
});
