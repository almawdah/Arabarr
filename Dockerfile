# syntax=docker/dockerfile:1.7@sha256:a57df69d0ea827fb7266491f2813635de6f17269be881f696fbfdf2d83dda33e
FROM --platform=$BUILDPLATFORM node:24.19.0-bookworm-slim@sha256:a9f5f7c91a432850b2a8a7797adf5eadb6c733ceed61167806cee7ea7fbc29df AS frontend
WORKDIR /src
COPY package.json yarn.lock .yarnrc ./
RUN --mount=type=cache,target=/usr/local/share/.cache/yarn yarn install --frozen-lockfile --non-interactive
COPY frontend/ ./frontend/
COPY Logo/ ./Logo/
COPY index.html tsconfig.json vite.config.ts ./
RUN yarn build
COPY releases/manifest.json ./releases/manifest.json
COPY deploy/docker/prepare-release.mjs ./deploy/docker/prepare-release.mjs
ARG RELEASE_VERSION=0.1.0-preview.10
RUN node deploy/docker/prepare-release.mjs releases/manifest.json /out/package "$RELEASE_VERSION"

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.403@sha256:de4fe90a98845d75910b9769662465c84de1a934665c431279d1382b2bddc02b AS backend
WORKDIR /src
COPY global.json ./
COPY src/ ./src/
COPY Logo/ ./Logo/
COPY --from=frontend /out/package/assembly-version /tmp/assembly-version
# Upstream's legacy ThreadAbortException handler calls obsolete Thread.ResetAbort.
# Keep that compiler warning visible without weakening the other warning checks.
ARG TARGETARCH
RUN --mount=type=cache,target=/root/.nuget/packages \
    case "$TARGETARCH" in \
      amd64) rid=linux-x64 ;; \
      arm64) rid=linux-arm64 ;; \
      *) echo "Unsupported Docker architecture $TARGETARCH" >&2; exit 1 ;; \
    esac \
    && dotnet publish src/NzbDrone.Console/Sonarr.Console.csproj \
      --configuration Release --framework net10.0 --runtime "$rid" --self-contained false \
      -p:RuntimeIdentifiers="$rid" -p:RunAnalyzers=false -p:WarningsNotAsErrors=SYSLIB0006 -p:SolutionDir=/src/src/ \
      -p:AssemblyVersion="$(cat /tmp/assembly-version)" -o /out/console \
    && dotnet publish src/NzbDrone.Mono/Sonarr.Mono.csproj \
      --configuration Release --framework net10.0 --runtime "$rid" --self-contained false \
      -p:RuntimeIdentifiers="$rid" -p:RunAnalyzers=false -p:WarningsNotAsErrors=SYSLIB0006 -p:SolutionDir=/src/src/ \
      -p:AssemblyVersion="$(cat /tmp/assembly-version)" -o /out/mono \
    && mkdir -p /out/app/bin \
    && cp -a /out/console/. /out/app/bin/ \
    && cp -a --update=none /out/mono/. /out/app/bin/ \
    && chmod 755 /out/app/bin/ffprobe \
    && test -f /out/app/bin/Sonarr.Mono.dll \
    && test -f /out/app/bin/Openur.Mono.Unix.dll \
    && test -f /out/app/bin/libMono.Unix.so

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16@sha256:e4f02c02f087efd118ac2d279306df7ef2c686945dd9e42e53a5666564830cd7 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl tzdata \
    && rm -rf /var/lib/apt/lists/* \
    && install -d -m 0755 -o 1000 -g 1000 /config /data
ARG RELEASE_VERSION=0.1.0-preview.10
ARG SOURCE_REVISION=unknown
LABEL org.opencontainers.image.title="Arabarr" \
      org.opencontainers.image.description="Unofficial Sonarr v5 fork with per-series platform episode ordering" \
      org.opencontainers.image.source="https://github.com/almawdah/Arabarr" \
      org.opencontainers.image.version="$RELEASE_VERSION" \
      org.opencontainers.image.revision="$SOURCE_REVISION" \
      org.opencontainers.image.licenses="GPL-3.0-or-later"
WORKDIR /opt/sonarr/bin
COPY --from=backend /out/app/ /opt/sonarr/
COPY --from=frontend /src/_output/UI/ /opt/sonarr/bin/UI/
COPY --from=frontend /out/package/package_info /opt/sonarr/package_info
COPY --from=frontend /out/package/bin/ /opt/sonarr/bin/
COPY LICENSE.md COPYRIGHT.md /opt/sonarr/
COPY --chmod=0755 deploy/docker/entrypoint.sh /usr/local/bin/sonarr-entrypoint
ENV SONARR__SERVER__BINDADDRESS=* \
    SONARR__SERVER__PORT=8989 \
    SONARR__UPDATE__MECHANISM=Docker \
    SONARR__UPDATE__AUTOMATICALLY=false \
    SONARR__AUTH__METHOD=Forms \
    SONARR__AUTH__REQUIRED=Enabled \
    DOTNET_EnableDiagnostics=0
USER 1000:1000
EXPOSE 8989
HEALTHCHECK --interval=30s --timeout=5s --start-period=90s --retries=3 \
    CMD curl --fail --silent --location --max-redirs 3 --output /dev/null http://127.0.0.1:8989/ping || exit 1
STOPSIGNAL SIGTERM
ENTRYPOINT ["/usr/local/bin/sonarr-entrypoint"]
