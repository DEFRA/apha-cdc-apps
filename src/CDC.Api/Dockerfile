# syntax=docker/dockerfile:1

# ---- Build stage ----
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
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
# No Chromium here: the API's PlaywrightPdfRenderer is not registered in Program.cs.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS final
WORKDIR /app
# Must match the ECS task definition's containerPort (and ALB target group
# port, if fronted by one) - coordinate any change here with infra.
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0

# FortiGate egress performs TLS inspection on outbound calls to CIDM/Entra ID - without trusting its
# inspection CA, the OIDC handler's metadata/JWKS fetch fails with PartialChain. The certificates are PEM
# files named *.crt (written by the install-fortigate-ca action); update-ca-certificates ignores other names.
COPY --chmod=0644 ["build/certs/fortigate-root-ca.crt", "build/certs/fortigate-ca.crt", "/usr/local/share/ca-certificates/"]
RUN update-ca-certificates

USER $APP_UID
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "CDC.Api.dll"]
