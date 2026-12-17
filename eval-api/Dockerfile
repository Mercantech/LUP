FROM node:22-alpine AS base
WORKDIR /app
RUN apk add --no-cache openssl

FROM base AS build
COPY package.json package-lock.json ./
COPY prisma/ prisma/
RUN npm ci && ./node_modules/.bin/prisma generate
COPY tsconfig*.json ./
COPY src/ src/
COPY test/ test/
COPY docker-entrypoint.cjs ./
RUN npm test && npm prune --omit=dev --ignore-scripts && ./node_modules/.bin/prisma generate

FROM base AS runner
ENV NODE_ENV=production
COPY --from=build /app/package.json ./
COPY --from=build /app/node_modules ./node_modules
COPY --from=build /app/prisma ./prisma
COPY --from=build /app/dist ./dist
COPY docker-entrypoint.cjs ./
USER node
EXPOSE 3001
HEALTHCHECK --interval=10s --timeout=5s --retries=6 --start-period=40s \
  CMD node -e "fetch('http://127.0.0.1:3001/health').then(r=>process.exit(r.ok?0:1)).catch(()=>process.exit(1))"
ENTRYPOINT ["node", "docker-entrypoint.cjs"]
