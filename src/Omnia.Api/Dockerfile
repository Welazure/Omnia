FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Packages.props ./
COPY src/Omnia.Shared/Omnia.Shared.csproj src/Omnia.Shared/
COPY src/Omnia.Api/Omnia.Api.csproj src/Omnia.Api/
RUN dotnet restore src/Omnia.Api/Omnia.Api.csproj

COPY src/Omnia.Shared/ src/Omnia.Shared/
COPY src/Omnia.Api/ src/Omnia.Api/
RUN dotnet publish src/Omnia.Api/Omnia.Api.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# curl is used by the compose readiness probe; the runtime image does not ship it.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app ./

ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0
EXPOSE 8080

# The aspnet image defines APP_UID (1654); never run the API as root.
USER $APP_UID

ENTRYPOINT ["dotnet", "Omnia.Api.dll"]
