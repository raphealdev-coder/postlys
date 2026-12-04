# Multi-stage build for Postlys (ASP.NET Core, .NET 10). Produces a small runtime image
# suitable for AWS App Runner / ECS / Lightsail. Listens on :8080.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY MailFlows.csproj ./
RUN dotnet restore
COPY . ./
RUN dotnet publish MailFlows.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app ./
# App Runner health-checks "/" and routes to this port.
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
# Set ConnectionStrings__Default (or DATABASE_URL) to a Postgres connection string in the platform's
# environment/secrets; with no DB var it falls back to a local SQLite file (fine only for a quick demo).
ENTRYPOINT ["dotnet", "MailFlows.dll"]
