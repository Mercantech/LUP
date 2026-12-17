import { defineConfig } from 'vite';

// Blazor also loads the host application's styles. Limit all rules, including
// React Flow's own stylesheet, to this control.
export default defineConfig({
  publicDir: false,
  define: { 'process.env.NODE_ENV': JSON.stringify('production') },
  css: {
    postcss: {
      plugins: [{
        postcssPlugin: 'scope-evaluation-teacher',
        Once(root) {
          root.walkRules((rule) => {
            if (rule.parent?.type === 'atrule' && rule.parent.name.endsWith('keyframes')) return;
            rule.selectors = rule.selectors.map((s) => s.startsWith(':root')
              ? s.replace(':root', '.eval-teacher')
              : '.eval-teacher ' + s);
          });
        },
      }],
    },
  },
  build: {
    outDir: 'bin/eval-teacher',
    target: 'es2022',
    lib: {
      entry: 'src/eval-teacher/main.tsx',
      fileName: 'teacher',
      cssFileName: 'teacher',
      formats: ['es'],
    },
  },
});
