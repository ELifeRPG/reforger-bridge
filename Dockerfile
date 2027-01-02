# syntax=docker/dockerfile:1@sha256:572cebbc2b15e6f84c077742952674889cb63cd5e9b80abdffcbe587b6f19183
FROM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:7de6e0973ac8baa9af23acc32c63d6de85604c5ca4371b5af729264520033bd8 AS build
WORKDIR /src
COPY . .
RUN --mount=type=secret,id=nuget_token,env=NUGET_TOKEN \
    cp NuGet.config /tmp/NuGet.config \
    && dotnet nuget update source eliferpg-github --username docker --password "$NUGET_TOKEN" \
       --store-password-in-clear-text --configfile /tmp/NuGet.config \
    && dotnet restore src/Api/Api.csproj --configfile /tmp/NuGet.config \
    && rm /tmp/NuGet.config
RUN dotnet publish src/Api/Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0.1@sha256:738441050f40a233b98e3e19a14faac545a34d7346794d6b8e6aa24b64ccdd9e
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "ELifeRPG.Bridge.Api.dll"]
