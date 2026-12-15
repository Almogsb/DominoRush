# Build the release server and run it from a slim ASP.NET Core runtime image.
# The game is Windows-first (the spec runner uses Edge); this image is for the server and browser clients.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
# The public image is built by its own SDK; the repository pin is for the verified Windows release.
RUN rm -f global.json && dotnet restore src/DominoRush.Server/DominoRush.Server.csproj && dotnet publish src/DominoRush.Server/DominoRush.Server.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
# The config directory is repository data, not build output; the server reads it as --config.
COPY --from=build /src/config ./config
RUN rm -rf /app/config/dev /app/wwwroot/dev \
    && useradd --create-home --uid 10001 dominorush \
    && mkdir -p /app/data \
    && chown -R dominorush:dominorush /app/data
USER dominorush
# Container/platform settings (HOST-05). The listen address, proxy and authentication come from the deployment:
# LocalPrototype is loopback-only, so a published container must run InternalShared behind its TLS proxy.
ENV DOMINORUSH_DATA=/app/data \
    DOMINORUSH_CONFIG=/app/config \
    DOMINORUSH_WEBROOT=/app/wwwroot \
    ASPNETCORE_URLS=http://0.0.0.0:5080
EXPOSE 5080
VOLUME ["/app/data"]
ENTRYPOINT ["dotnet", "DominoRush.Server.dll"]
