FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY src/RiceMill.Domain/RiceMill.Domain.csproj src/RiceMill.Domain/
COPY src/RiceMill.Application/RiceMill.Application.csproj src/RiceMill.Application/
COPY src/RiceMill.Infrastructure/RiceMill.Infrastructure.csproj src/RiceMill.Infrastructure/
COPY src/RiceMill.API/RiceMill.API.csproj src/RiceMill.API/
RUN dotnet restore src/RiceMill.API/RiceMill.API.csproj

COPY src/ src/
RUN dotnet publish src/RiceMill.API/RiceMill.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends libfontconfig1 && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
RUN mkdir -p /app/uploads /app/mail-outbox

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
ENTRYPOINT ["dotnet", "RiceMill.API.dll"]
