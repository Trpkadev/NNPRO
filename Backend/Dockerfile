FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine3.24 AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine3.24 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Backend.csproj", "./"]
RUN dotnet restore "Backend.csproj"
COPY . .
RUN dotnet publish "Backend.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
ENV ASPNETCORE_HTTP_PORTS="8080" \
    ASPNETCORE_HTTPS_PORTS="" \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false

RUN apk add --no-cache curl icu-libs icu-data-full tzdata \
    && mkdir -p /home/app/dp_keys /app/logs \
    && chown -R $APP_UID:$APP_UID /home/app /app/logs

WORKDIR /app
COPY --from=build /app/publish .

USER $APP_UID

USER $APP_UID
ENTRYPOINT ["dotnet", "Backend.dll"]

FROM final AS development
ENV ASPNETCORE_ENVIRONMENT="Development"

FROM final AS production
ENV ASPNETCORE_ENVIRONMENT="Production"