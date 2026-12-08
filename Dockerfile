FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY RoughCut.slnx ./
COPY src/RoughCut.Web/RoughCut.Web.csproj src/RoughCut.Web/
RUN dotnet restore src/RoughCut.Web/RoughCut.Web.csproj

COPY src/RoughCut.Web/ src/RoughCut.Web/
RUN dotnet publish src/RoughCut.Web/RoughCut.Web.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Install FFmpeg + ffprobe (Debian base image ffmpeg package, >= 6.0) for Setup checks and signed-in MP4 probing.
# See license/dependency inventory in docs/adr/ADR-0002-opt-in-cloud-hosting.md.
RUN apt-get update \
    && apt-get install -y --no-install-recommends ffmpeg \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./

# Create writable private storage outside wwwroot for non-root app user.
RUN mkdir -p /tmp/cutlist-data \
    && chown -R $APP_UID:$APP_UID /tmp/cutlist-data

ENV ASPNETCORE_ENVIRONMENT=Production \
    Network__LoopbackOnly=false \
    AllowedHosts=* \
    Storage__AutoMigrate=true \
    Storage__Root=/tmp/cutlist-data \
    Storage__ReserveBytes=104857600 \
    LocalTools__FfmpegPath=/usr/bin/ffmpeg \
    LocalTools__FfprobePath=/usr/bin/ffprobe

USER $APP_UID
EXPOSE 8080

# Honor Render's injected $PORT (default 10000) and Azure's default 8080.
ENTRYPOINT ["sh", "-c", "exec dotnet RoughCut.Web.dll --urls http://0.0.0.0:${PORT:-8080}"]
