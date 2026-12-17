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

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY shared/Mercantec.Tech.Contracts.csproj shared/
COPY api/Mercantec.Tech.Api.csproj api/
RUN dotnet restore api/Mercantec.Tech.Api.csproj
COPY shared/ shared/
COPY api/ api/
COPY web/Courses/CourseTemplateCatalog.cs web/Courses/
COPY web/Public/PublicCatalog.cs web/Public/PublicGlobalSearch.cs web/Public/
COPY web/Games/GamesCatalog.cs web/Games/
COPY web/Demo/DemoCatalog.cs web/Demo/
COPY web/Demo/LearningContent.cs web/Demo/
COPY web/Characters/CharacterCatalog.cs web/Characters/
COPY web/Characters/CharacterHomes.cs web/Characters/
COPY web/Characters/CharacterPosters.cs web/Characters/
COPY web/Characters/CharacterCollaborations.cs web/Characters/
COPY web/Characters/VatsonEmojiCatalog.cs web/Characters/
COPY web/Characters/WhaleMaterials.cs web/Characters/
COPY web/Characters/DuckTeachingMaterials.cs web/Characters/
COPY web/Characters/DuckMotionMaterials.cs web/Characters/
COPY web/Characters/BeeTeachingMaterials.cs web/Characters/
COPY web/Characters/BeeMotionMaterials.cs web/Characters/
COPY web/Characters/BatTeachingMaterials.cs web/Characters/
COPY web/Characters/BatMotionMaterials.cs web/Characters/
COPY web/Characters/BilboTeachingMaterials.cs web/Characters/
COPY web/Characters/BilboMotionMaterials.cs web/Characters/
COPY web/Characters/GitmejsenMaterials.cs web/Characters/
COPY web/Characters/KarlaMaterials.cs web/Characters/
COPY web/Characters/IbenMaterials.cs web/Characters/
# Keep preview workers independent of the full website and the release fingerprint.
# Match the cover-art EmbeddedResource items in Mercantec.Tech.Api.csproj.
COPY --parents web/wwwroot/images/characters/**/reactions/*.webp web/wwwroot/images/valgfag/*.webp /src/
WORKDIR /src/api
RUN --mount=type=bind,source=extensions/lup/assets,target=/src/extensions/lup/assets \
    dotnet publish --no-restore -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
ENV DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false
EXPOSE 8080
ENTRYPOINT ["dotnet", "Mercantec.Tech.Api.dll"]

# Only the dedicated conversion service includes document/video tooling.
FROM base AS preview-tools
USER root
RUN --mount=type=cache,id=lup-apt-archives,target=/var/cache/apt,sharing=locked \
    --mount=type=cache,id=lup-apt-lists,target=/var/lib/apt/lists,sharing=locked \
    set -eu; \
    if [ -f /etc/apt/apt.conf.d/docker-clean ]; then mv /etc/apt/apt.conf.d/docker-clean /tmp/docker-clean; fi; \
    apt-get -o Acquire::Retries=3 update; \
    apt-get -o Acquire::Retries=3 install -y --no-install-recommends \
      libreoffice-writer libreoffice-calc libreoffice-impress ffmpeg poppler-utils fonts-liberation fonts-dejavu-core; \
    if [ -f /tmp/docker-clean ]; then mv /tmp/docker-clean /etc/apt/apt.conf.d/docker-clean; fi
RUN mkdir -p /spool && chown $APP_UID /spool

FROM preview-tools AS preview-worker
COPY --from=build /app/publish .
USER $APP_UID
ENV PreviewConverter__Only=true

FROM base AS final
COPY --from=build /app/publish .

FROM final AS storage-worker
RUN mkdir -p /spool && chown $APP_UID /spool
USER $APP_UID
ENV PreviewWorker__Enabled=true
ENV PreviewWorker__Only=true

FROM mcr.microsoft.com/playwright:v1.64.1-noble AS slide-exports
WORKDIR /build
COPY api/SlideExports/package*.json ./
RUN npm ci --omit=dev --ignore-scripts
COPY api/SlideExports/ ./
COPY api/Slides/ /slides/
USER pwuser
RUN --network=none --mount=type=cache,id=lup-slide-exports,target=/cache,uid=1001,sharing=locked \
    SLIDE_EXPORT_CACHE=/cache SLIDE_EXPORT_WORKERS=2 node build.mjs /slides /tmp/exports

FROM final AS runtime
RUN install -d -m 0700 /var/lib/lup-keys
COPY --from=release-info /release.json /app/release.json
COPY --link --from=slide-exports /tmp/exports/ /app/slide-downloads/
