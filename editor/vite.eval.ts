import { defineConfig } from 'vite';
import { fileURLToPath } from 'node:url';

const webRoot = fileURLToPath(new URL('../web/wwwroot/', import.meta.url));

// The public form has its own document and dependency graph. Loading it must
// never boot Blazor, the notebook editor or LUP's account/session code.
export default defineConfig(({ command }) => ({
  root: fileURLToPath(new URL('./src/eval/', import.meta.url)),
  base: command === 'build' ? '/assets/eval/' : '/',
  publicDir: command === 'serve' ? webRoot : false,
  server: {
    proxy: { '/api/eval': process.env.EVAL_DEV_API || 'http://localhost:8080' },
  },
  build: {
    target: 'es2022',
    outDir: fileURLToPath(new URL('./bin/eval/', import.meta.url)),
    emptyOutDir: true,
    assetsDir: '',
  },
}));
