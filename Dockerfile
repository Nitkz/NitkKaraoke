# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore dependencies first for better layer caching
COPY source/NitkKaraoke/NitkKaraoke.csproj source/NitkKaraoke/
COPY source/NitkKaraoke.Client/NitkKaraoke.Client.csproj source/NitkKaraoke.Client/
COPY source/NitkKaraoke.Shared/NitkKaraoke.Shared.csproj source/NitkKaraoke.Shared/
RUN dotnet restore source/NitkKaraoke/NitkKaraoke.csproj

# Copy full source and publish
COPY source/ source/
RUN dotnet publish source/NitkKaraoke/NitkKaraoke.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Install curl for container health checks and prepare writable App_Data for non-root user
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /app/App_Data \
    && chown -R $APP_UID:$APP_UID /app

ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0

EXPOSE 8080

USER $APP_UID

COPY --from=build --chown=$APP_UID:$APP_UID /app/publish .

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
    CMD curl -fsS http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "NitkKaraoke.dll"]
