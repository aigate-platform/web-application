FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/Gateway.Api/Gateway.Api.csproj src/Gateway.Api/
COPY src/Gateway.DataAccess/Gateway.DataAccess.csproj src/Gateway.DataAccess/
RUN dotnet restore src/Gateway.Api/Gateway.Api.csproj
COPY src/ src/
RUN dotnet publish src/Gateway.Api/Gateway.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/ ./
USER $APP_UID
EXPOSE 8080 9101
ENTRYPOINT ["dotnet", "Gateway.Api.dll"]
