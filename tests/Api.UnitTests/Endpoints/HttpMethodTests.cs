using ELifeRPG.BackendApiClient;
using ELifeRPG.Bridge.Api.Endpoints;
using ELifeRPG.Bridge.Api.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Xunit;

namespace ELifeRPG.Bridge.Api.UnitTests.Endpoints;

/// <summary>
/// Reforger's REST client sends only GET and POST, and every route here is called by the mod — so a
/// PUT, PATCH or DELETE route would be unreachable from the game. The Bridge proxies to the Central
/// API's own verbs through Kiota; this guards only its mod-facing surface.
/// </summary>
public sealed class HttpMethodTests
{
    [Fact]
    public void EveryRoute_IsGetOrPost()
    {
        var builder = WebApplication.CreateSlimBuilder();
        // Only so the handlers' service parameters are recognised as services rather than inferred
        // as request bodies; nothing is called.
        builder.Services.AddSingleton(new EliferpgApiClient(new HttpClientRequestAdapter(new AnonymousAuthenticationProvider())));
        builder.Services.AddSingleton<PlayerSessionTracker>();
        builder.Services.AddSingleton<DependencyHealthCache>();
        var app = builder.Build();

        app.MapHealthEndpoints();
        app.MapSessionEndpoints();
        app.MapBankingEndpoints();
        app.MapCharacterEndpoints();
        app.MapCompanyEndpoints();
        app.MapPhoneEndpoints();
        app.MapPhoneContactEndpoints();
        app.MapPhoneMessageEndpoints();
        app.MapPhoneNotificationEndpoints();

        var routes = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(endpoint => (
                Route: endpoint.RoutePattern.RawText,
                Methods: endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []))
            .ToList();

        Assert.NotEmpty(routes);
        Assert.All(routes, route => Assert.True(
            route.Methods.Count > 0 && route.Methods.All(method => method is "GET" or "POST"),
            $"{string.Join("/", route.Methods)} {route.Route}: Reforger can only send GET and POST."));
    }
}
