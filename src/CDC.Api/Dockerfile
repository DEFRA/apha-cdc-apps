# syntax=docker/dockerfile:1

# ---- Build stage ----
# Same Alpine release as the Defra parent image below, so the published output is built against the OS it runs on.
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine3.24 AS build
WORKDIR /src

COPY ["Directory.Build.props", "./"]
COPY ["src/CDC.Api/CDC.Api.csproj", "src/CDC.Api/"]
COPY ["src/CDC.Common/CDC.Common.csproj", "src/CDC.Common/"]

RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet restore "src/CDC.Api/CDC.Api.csproj"

COPY . .
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish "src/CDC.Api/CDC.Api.csproj" -c Release -o /app/publish \
    --no-restore /p:UseAppHost=false

# ---- Runtime stage ----
# Defra's .NET parent image (https://github.com/DEFRA/defra-docker-dotnetcore): Alpine, non-root `dotnet` user,
# and Defra's internal CA certificates. The version is written out here, not in an ARG, so Dependabot can bump it.
# No Chromium here: the API's PlaywrightPdfRenderer is not registered in Program.cs.
FROM defradigital/dotnetcore:2.1.11-dotnet10.0 AS final
ENV TZ="Europe/London"
# Must match the ECS task definition's containerPort (and ALB target group
# port, if fronted by one) - coordinate any change here with infra.
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false

USER root

# Microsoft.Data.SqlClient needs ICU, which the Alpine image leaves out (it defaults to invariant globalization).
# tzdata provides the time zone data behind TZ.
# apk upgrade picks up OS security fixes (e.g. busybox) that the parent image has not been rebuilt with yet (the Trivy scan fails the build on fixable High findings).
RUN apk upgrade --no-cache \
    && apk add --no-cache icu-libs tzdata

# FortiGate egress performs TLS inspection on outbound calls to CIDM/Entra ID - without trusting its
# inspection CA, the OIDC handler's metadata/JWKS fetch fails with PartialChain. The parent image only
# trusts Defra's internal CA and Zscaler, not this one. The certificates are PEM files named *.crt (written
# by the install-fortigate-ca action); update-ca-certificates ignores other names.
COPY --chmod=0644 ["build/certs/fortigate-root-ca.crt", "build/certs/fortigate-ca.crt", "/usr/local/share/ca-certificates/"]
RUN update-ca-certificates

# Root-owned and read-only, so a compromised process cannot change its own application files.
WORKDIR /app
COPY --from=build --chown=root:root /app/publish ./
RUN chmod -R a-w /app

USER dotnet
ENTRYPOINT ["dotnet", "CDC.Api.dll"]
