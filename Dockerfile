# syntax=docker/dockerfile:1@sha256:572cebbc2b15e6f84c077742952674889cb63cd5e9b80abdffcbe587b6f19183
FROM mcr.microsoft.com/dotnet/sdk:11.0.100@sha256:2794448a07118a6eaf00f29ab5d2bf44928517ce5ff86505a63a69230374f599 AS build
WORKDIR /src
COPY . .
RUN --mount=type=secret,id=nuget_token,env=NUGET_TOKEN \
    cp NuGet.config /tmp/NuGet.config \
    && dotnet nuget update source eliferpg-github --username docker --password "$NUGET_TOKEN" \
       --store-password-in-clear-text --configfile /tmp/NuGet.config \
    && dotnet restore src/Api/Api.csproj --configfile /tmp/NuGet.config \
    && rm /tmp/NuGet.config
RUN dotnet publish src/Api/Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0.0@sha256:ca396ece3f2a2e62c7a03f1d7d710b8bc7e8c9dea5597d091178d9f5bfca13f0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "ELifeRPG.Bridge.Api.dll"]
