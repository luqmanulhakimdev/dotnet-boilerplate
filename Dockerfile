# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY DotNetBoilerplate.sln ./
COPY src/DotNetBoilerplate.Domain/DotNetBoilerplate.Domain.csproj src/DotNetBoilerplate.Domain/
COPY src/DotNetBoilerplate.Application/DotNetBoilerplate.Application.csproj src/DotNetBoilerplate.Application/
COPY src/DotNetBoilerplate.Infrastructure/DotNetBoilerplate.Infrastructure.csproj src/DotNetBoilerplate.Infrastructure/
COPY src/DotNetBoilerplate.Api/DotNetBoilerplate.Api.csproj src/DotNetBoilerplate.Api/

RUN dotnet restore src/DotNetBoilerplate.Api/DotNetBoilerplate.Api.csproj

COPY src/ src/
RUN dotnet publish src/DotNetBoilerplate.Api/DotNetBoilerplate.Api.csproj -c Release -o /app/publish --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "DotNetBoilerplate.Api.dll"]
