# syntax=docker/dockerfile:1
# Build context: the repository root (docker build -f src/LoanTracker.Api/Dockerfile .).

# ---- build ----------------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, from project files only, so the package layer is cached until a dependency changes.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/LoanTracker.Domain/LoanTracker.Domain.csproj src/LoanTracker.Domain/
COPY src/LoanTracker.Ingestion/LoanTracker.Ingestion.csproj src/LoanTracker.Ingestion/
COPY src/LoanTracker.Infrastructure/LoanTracker.Infrastructure.csproj src/LoanTracker.Infrastructure/
COPY src/LoanTracker.Api/LoanTracker.Api.csproj src/LoanTracker.Api/
RUN dotnet restore src/LoanTracker.Api/LoanTracker.Api.csproj

# Lender profiles (config/lenders/*.json) are linked into LoanTracker.Ingestion and copied next to the
# assembly on build and publish, so they end up in /app/lenders.
COPY config/ config/
COPY src/ src/
RUN dotnet publish src/LoanTracker.Api/LoanTracker.Api.csproj -c Release --no-restore -o /app /p:UseAppHost=false

# ---- runtime --------------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    Inbox__Path=/data/inbox

# The inbox exists (owned by the app user) even when nothing is mounted over it.
RUN mkdir -p /data/inbox && chown "$APP_UID" /data/inbox

COPY --from=build /app .

# Non-root: the built-in "app" user of the .NET images (UID 1654).
USER $APP_UID
EXPOSE 8080

# The runtime image has no curl/wget; bash's /dev/tcp is enough for an HTTP/1.0 probe of /health.
HEALTHCHECK --interval=10s --timeout=3s --start-period=20s --retries=5 \
    CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health HTTP/1.0\\r\\n\\r\\n' >&3 && head -n1 <&3 | grep -q ' 200 '"]

ENTRYPOINT ["dotnet", "LoanTracker.Api.dll"]
