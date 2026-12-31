FROM mcr.microsoft.com/dotnet/sdk:10.0 AS server-build

WORKDIR /src
COPY . .

RUN dotnet publish Jellyfin.Server/Jellyfin.Server.csproj \
    --configuration Release \
    --self-contained \
    --runtime linux-x64 \
    -p:PublishReadyToRun=true \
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
COPY deploy/profile-switcher.js deploy/watchlist.js /jellyfin/jellyfin-web/

RUN chmod +x /jellyfin/jellyfin \
    && DASHBOARD_CHUNK=$(grep -l 'LabelBuildVersion' /jellyfin/jellyfin-web/index.*.chunk.js) \
    && BUILD_TAG="12.4-kovaforge" \
    && if [ -n "${GIT_COMMIT}" ] && [ "${GIT_COMMIT}" != "unknown" ]; then BUILD_TAG="12.4-kovaforge (${GIT_COMMIT})"; fi \
    && sed -i "s|children:\"12.4\"|children:\"${BUILD_TAG}\"|" "${DASHBOARD_CHUNK}" \
    && grep -q "children:\"${BUILD_TAG}\"" "${DASHBOARD_CHUNK}" \
    && OLD_HASH=$(basename "${DASHBOARD_CHUNK}" | sed -E 's|^index\.([^.]+)\.chunk\.js$|\1|') \
    && NEW_HASH=$(sha256sum "${DASHBOARD_CHUNK}" | cut -c1-20) \
    && [ -n "${OLD_HASH}" ] && [ "${OLD_HASH}" != "${NEW_HASH}" ] \
    && mv "${DASHBOARD_CHUNK}" "/jellyfin/jellyfin-web/index.${NEW_HASH}.chunk.js" \
    && sed -i "s|\"${OLD_HASH}\"|\"${NEW_HASH}\"|g" /jellyfin/jellyfin-web/runtime.bundle.js \
    && grep -q "\"${NEW_HASH}\"" /jellyfin/jellyfin-web/runtime.bundle.js \
    && RUNTIME_HASH=$(sha256sum /jellyfin/jellyfin-web/runtime.bundle.js | cut -c1-20) \
    && sed -i -E "s|src=\"runtime\.bundle\.js\?[^\"]*\"|src=\"runtime.bundle.js?${RUNTIME_HASH}\"|" /jellyfin/jellyfin-web/index.html \
    && grep -q "src=\"runtime.bundle.js?${RUNTIME_HASH}\"" /jellyfin/jellyfin-web/index.html

RUN for SCRIPT in profile-switcher.js watchlist.js; do \
        SCRIPT_HASH=$(sha256sum "/jellyfin/jellyfin-web/${SCRIPT}" | cut -c1-20) \
        && sed -i "s|</body>|<script defer src=\"${SCRIPT}?${SCRIPT_HASH}\"></script></body>|" /jellyfin/jellyfin-web/index.html \
        && grep -q "${SCRIPT}?${SCRIPT_HASH}" /jellyfin/jellyfin-web/index.html \
        || exit 1; \
    done

ENV DOTNET_TieredPGO=1

ENTRYPOINT ["/jellyfin/jellyfin", "--package-name", "kovaforge"]
