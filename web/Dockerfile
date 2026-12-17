# syntax=docker/dockerfile:1.20
FROM node:22-alpine AS release-info
WORKDIR /src
# Identical to the other release-info stage. Hash the inputs once without storing
# a second copy of the full website in the builder's layers.
RUN --mount=type=bind,source=api,target=/src/api \
    --mount=type=bind,source=web,target=/src/web \
    --mount=type=bind,source=shared,target=/src/shared \
    --mount=type=bind,source=editor,target=/src/editor \
    --mount=type=bind,source=image-tools,target=/src/image-tools \
    --mount=type=bind,source=extensions,target=/src/extensions \
    --mount=type=bind,source=collaboration,target=/src/collaboration \
    --mount=type=bind,source=eval-api,target=/src/eval-api \
    --mount=type=bind,source=release-news,target=/src/release-news \
    node release-news/fingerprint.mjs /src /release.json
# Version the stylesheet before Blazor generates the HTML, compressed files and offline manifest.
RUN --mount=type=bind,source=web/version-styles.mjs,target=/src/version-styles.mjs \
    --mount=type=bind,source=web/wwwroot/index.html,target=/src/index.html \
    node version-styles.mjs index.html /release.json /index.html

FROM node:22-alpine AS editor-build
WORKDIR /src/editor
COPY editor/package.json editor/package-lock.json editor/.npmrc ./
RUN npm ci
COPY editor/ ./
RUN npm run build

FROM node:22-alpine AS image-tools-build
WORKDIR /src/image-tools
COPY image-tools/package.json image-tools/package-lock.json ./
RUN npm ci
COPY image-tools/ ./
COPY extensions/lup/crop.mjs extensions/lup/crop.css /src/extensions/lup/
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY shared/Mercantec.Tech.Contracts.csproj shared/
COPY web/Mercantec.Tech.Web.csproj web/
RUN dotnet restore web/Mercantec.Tech.Web.csproj
COPY shared/ shared/
# Character media is served directly by nginx and already excluded from precaching.
COPY --exclude=wwwroot/images/characters web/ web/
COPY --from=release-info /index.html web/wwwroot/index.html
COPY api/Arena/ArenaSimulation.cs api/Arena/
COPY --from=editor-build /src/web/wwwroot/notion-editor/ web/wwwroot/notion-editor/
COPY --from=image-tools-build /src/web/wwwroot/image-tools/ web/wwwroot/image-tools/
WORKDIR /src/web
# Static assets can inherit owner-only modes from the source checkout.
# The nginx worker must be able to traverse and read the published web root.
RUN dotnet publish -c Release -o /app/publish \
    && chmod -R a+rX /app/publish/wwwroot

FROM nginx:1.27-alpine AS final
COPY --link --chmod=u=rwX,go=rX web/wwwroot/images/characters/ /usr/share/nginx/html/images/characters/
COPY web/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/publish/wwwroot /usr/share/nginx/html
COPY --from=editor-build /src/editor/bin/eval/ /usr/share/nginx/html/assets/eval/
COPY --from=editor-build /src/editor/bin/eval-teacher/ /usr/share/nginx/html/assets/eval-teacher/
COPY --from=release-info /release.json /usr/share/nginx/html/release.json
EXPOSE 3000
CMD ["nginx", "-g", "daemon off;"]
