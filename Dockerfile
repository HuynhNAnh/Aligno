# Stage 1: Build & Publish (.NET 10 SDK)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Aligno.csproj", "./"]
RUN dotnet restore "Aligno.csproj"

COPY . .
RUN dotnet publish "Aligno.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Stage 2: Runtime (.NET 10 ASP.NET Core)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Install libgomp1 (required by ML.NET FastTree on Linux) and prepare writable App_Data directories
RUN apt-get update && apt-get install -y --no-install-recommends libgomp1 \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /app/App_Data/uploads /app/App_Data/ml-models \
    && chown -R $APP_UID:$APP_UID /app/App_Data

COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_HTTP_PORTS=10000
EXPOSE 10000

USER $APP_UID
ENTRYPOINT ["dotnet", "Aligno.dll"]
