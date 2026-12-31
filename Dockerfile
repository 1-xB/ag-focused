FROM node:22-alpine AS web-build
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api-build
WORKDIR /src
COPY src/AgFocused.Api/AgFocused.Api.csproj src/AgFocused.Api/
RUN dotnet restore src/AgFocused.Api/AgFocused.Api.csproj
COPY src/AgFocused.Api/ src/AgFocused.Api/
RUN dotnet publish src/AgFocused.Api/AgFocused.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0
RUN addgroup -S agfocused \
    && adduser -S -G agfocused -u 10001 agfocused \
    && mkdir -p /data /keys \
    && chown -R agfocused:agfocused /data /keys
COPY --from=api-build --chown=agfocused:agfocused /app/publish/ ./
COPY --from=web-build --chown=agfocused:agfocused /src/web/dist/ ./wwwroot/
USER agfocused
EXPOSE 8080
ENTRYPOINT ["dotnet", "AgFocused.Api.dll"]
