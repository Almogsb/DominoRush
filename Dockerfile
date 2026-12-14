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
ENV ASPNETCORE_URLS=http://0.0.0.0:5080
EXPOSE 5080
VOLUME ["/app/data"]
ENTRYPOINT ["dotnet", "DominoRush.Server.dll", "--port", "5080", "--data", "/app/data"]

