FROM mcr.microsoft.com/playwright:v1.64.1-noble
USER root
RUN git --version
WORKDIR /app
COPY release-news/package.json release-news/package-lock.json ./
RUN npm ci --omit=dev --ignore-scripts
COPY release-news/ ./
# The gallery fixture only needs catalog.json and the cover of each published deck.
RUN --mount=type=bind,source=api/Slides,target=/input node <<'JS'
const fs = require('node:fs');
fs.mkdirSync('/api/Slides', { recursive: true });
fs.copyFileSync('/input/catalog.json', '/api/Slides/catalog.json');
for (const { slug, cover } of require('/input/catalog.json')) {
  if (!/^[a-z0-9-]+$/.test(slug) || !/^previews\/[a-z0-9-]+\.webp$/.test(cover))
    throw new Error('Invalid slide cover');
  fs.mkdirSync(`/api/Slides/${slug}/previews`, { recursive: true });
  fs.copyFileSync(`/input/${slug}/${cover}`, `/api/Slides/${slug}/${cover}`);
}
JS
COPY web/wwwroot/js/logo-stack-engine.js ./arcade-stack-engine.mjs
COPY web/wwwroot/js/birthday-cake-engine.js ./birthday-cake-engine.mjs
USER pwuser
ENV NODE_ENV=production
ENV HOME=/tmp/lup-release-news
ENV XDG_CACHE_HOME=/tmp/lup-release-news/cache
ENV XDG_CONFIG_HOME=/tmp/lup-release-news/config
ENV XDG_RUNTIME_DIR=/tmp/lup-release-news/runtime
CMD ["node", "runner.mjs"]
