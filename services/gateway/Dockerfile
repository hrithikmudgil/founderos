# gateway (.NET 10). Build context: services/ (the project references ../_shared).
#   docker build -f services/gateway/Dockerfile services
# docker compose --profile apps builds it the same way (docker-compose.yml).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, from the project files only, so the NuGet layer is cached until a .csproj changes.
COPY _shared/Directory.Build.props _shared/
COPY _shared/src/Founderos.Common/Founderos.Common.csproj _shared/src/Founderos.Common/
COPY gateway/Directory.Build.props gateway/
COPY gateway/src/Founderos.Gateway/Founderos.Gateway.csproj gateway/src/Founderos.Gateway/
RUN dotnet restore gateway/src/Founderos.Gateway/Founderos.Gateway.csproj

COPY _shared/src/ _shared/src/
COPY gateway/src/ gateway/src/
RUN dotnet publish gateway/src/Founderos.Gateway/Founderos.Gateway.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# Alpine runtime: small, and busybox wget serves the health check. No ICU, so globalization is invariant.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=true
COPY --from=build /app ./
# The image's non-root user (uid 1654).
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=5s --timeout=3s --start-period=20s --retries=12 \
  CMD wget -q -O /dev/null http://127.0.0.1:8080/readyz || exit 1
ENTRYPOINT ["dotnet", "Founderos.Gateway.dll"]
