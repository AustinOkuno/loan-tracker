# syntax=docker/dockerfile:1
# Demo seeder for docker compose (`docker compose --profile seed up`). Build context: the repo root.
# Generates one file per lender with DataGen and drops it into the API's inbox folder, exactly like a
# lender pushing a file over SFTP; the API's inbox watcher imports it.

# ---- build ----------------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/LoanTracker.Domain/LoanTracker.Domain.csproj src/LoanTracker.Domain/
COPY src/LoanTracker.Ingestion/LoanTracker.Ingestion.csproj src/LoanTracker.Ingestion/
COPY tools/LoanTracker.DataGen/LoanTracker.DataGen.csproj tools/LoanTracker.DataGen/
RUN dotnet restore tools/LoanTracker.DataGen/LoanTracker.DataGen.csproj

COPY config/ config/
COPY src/LoanTracker.Domain/ src/LoanTracker.Domain/
COPY src/LoanTracker.Ingestion/ src/LoanTracker.Ingestion/
COPY tools/LoanTracker.DataGen/ tools/LoanTracker.DataGen/
RUN dotnet publish tools/LoanTracker.DataGen/LoanTracker.DataGen.csproj -c Release --no-restore -o /app /p:UseAppHost=false

# ---- runtime --------------------------------------------------------------------------------------
# aspnet (not runtime) so the layers are shared with the API image.
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
COPY --chmod=755 tools/LoanTracker.DataGen/seed-inbox.sh /usr/local/bin/seed-inbox
USER $APP_UID
ENTRYPOINT ["seed-inbox"]
