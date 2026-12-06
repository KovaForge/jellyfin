FROM mcr.microsoft.com/dotnet/sdk:10.0 AS server-build

WORKDIR /src
COPY . .

RUN dotnet publish Jellyfin.Server/Jellyfin.Server.csproj \
    --configuration Release \
    --self-contained \
    --runtime linux-x64 \
    -p:DebugSymbols=false \
    -p:DebugType=none \
    --output /out

FROM docker.io/jellyfin/jellyfin:12.4

ARG GIT_COMMIT=unknown
LABEL org.opencontainers.image.source="https://github.com/KovaForge/jellyfin" \
      org.opencontainers.image.revision="${GIT_COMMIT}" \
      org.opencontainers.image.title="KovaForge Jellyfin Server"

RUN mv /jellyfin/jellyfin-web /tmp/jellyfin-web \
    && rm -rf /jellyfin/* \
    && mv /tmp/jellyfin-web /jellyfin/jellyfin-web

COPY --from=server-build /out/ /jellyfin/

RUN chmod +x /jellyfin/jellyfin

ENTRYPOINT ["/jellyfin/jellyfin", "--package-name", "kovaforge"]
