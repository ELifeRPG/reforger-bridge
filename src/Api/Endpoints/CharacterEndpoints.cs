using ELifeRPG.Bridge.Api.Extensions;
using ELifeRPG.Bridge.Api.Services;
using ELifeRPG.BackendApiClient;
using ApiModels = ELifeRPG.BackendApiClient.Models;

namespace ELifeRPG.Bridge.Api.Endpoints;

public static class CharacterEndpoints
{
    public static WebApplication MapCharacterEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("").WithTags("Character");

        group.MapPost("characters", async (
                CreateCharacterRequest request,
                EliferpgApiClient apiClient,
                PlayerSessionTracker sessions,
                CancellationToken cancellationToken) =>
            {
                var resolution = sessions.ResolveAccountId(request.GameIdentityId);
                if (resolution.Error is not null)
                {
                    return resolution.Error;
                }

                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Characters.PostAsync(
                        request.ToCentral(resolution.AccountId!.Value),
                        cancellationToken: cancellationToken),
                    character => character is null
                        ? Results.Problem("Central API returned an empty character response.")
                        : Results.Ok(CharacterSummary.Create(character)));
            })
            .Produces<CharacterSummary>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("CreateCharacter")
            .WithDescription("Creates a new character for the connected player. Name and appearance are set once and cannot be changed later. An invalid name or appearance is a 400 problem titled \"Invalid name\" or \"Invalid appearance\", with the reason in detail.");

        group.MapGet("characters", async (
                Guid gameIdentityId,
                EliferpgApiClient apiClient,
                PlayerSessionTracker sessions,
                CancellationToken cancellationToken) =>
            {
                var resolution = sessions.ResolveAccountId(gameIdentityId);
                if (resolution.Error is not null)
                {
                    return resolution.Error;
                }

                var characters = await apiClient.Api.Accounts[resolution.AccountId!.Value].Characters.GetAsync(cancellationToken: cancellationToken);
                return Results.Ok(characters?.Select(CharacterSummary.Create).ToList() ?? []);
            })
            .Produces<IEnumerable<CharacterSummary>>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ListCharacters")
            .WithDescription("Lists the connected player's characters.");

        return app;
    }
}

/// <summary>
/// Name and appearance are passed to Core as sent, and Core owns the rules (first name 2–30 and last
/// name 3–30 characters, no leading or trailing whitespace; appearance ids 1–64 characters). A missing
/// or null object is sent on as empty strings, so Core answers with its "Invalid name" or
/// "Invalid appearance" problem instead of a bodiless 400.
/// </summary>
public sealed record CreateCharacterRequest(Guid GameIdentityId, CharacterName Name, CharacterAppearance Appearance)
{
    public ApiModels.CreateCharacterRequestDto ToCentral(Guid accountId) => new()
    {
        AccountId = accountId,
        Name = new ApiModels.CharacterNameDto
        {
            First = Name?.First ?? string.Empty,
            Last = Name?.Last ?? string.Empty,
        },
        Appearance = new ApiModels.CharacterAppearanceDto
        {
            SkinTone = Appearance?.SkinTone ?? string.Empty,
            Head = Appearance?.Head ?? string.Empty,
        },
    };
}

public sealed record CharacterName(string First, string Last);

/// <summary>
/// Stable ids the mod defines and maps to prefabs; Core stores them unchanged. Characters created
/// before appearance was stored carry <c>default</c> for both, which the mod must map to the skin and
/// head every character spawned with before (skin 0 / head 0).
/// </summary>
public sealed record CharacterAppearance(string SkinTone, string Head);

/// <summary>
/// What the character-select screen needs, and nothing else. Core's CharacterDto also carries
/// SessionActive/SessionStartedAt/SessionEndedAt; the mod has no use for them, and it does not need
/// them to recover from a session left open by a crash — Core's StartSession is deliberately tolerant
/// of being called again on an already-active character (see PlayerSessionTracker).
/// </summary>
public sealed record CharacterSummary(Guid CharacterId, CharacterName Name, CharacterAppearance Appearance)
{
    public static CharacterSummary Create(ApiModels.CharacterDto source) => new(
        source.CharacterId!.Value,
        new CharacterName(source.Name!.First!, source.Name.Last!),
        new CharacterAppearance(source.Appearance!.SkinTone!, source.Appearance.Head!));
}
