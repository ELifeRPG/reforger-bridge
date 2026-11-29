using ELifeRPG.Bridge.Api.Endpoints;
using Xunit;
using ApiModels = ELifeRPG.BackendApiClient.Models;

namespace ELifeRPG.Bridge.Api.UnitTests.Endpoints;

/// <summary>
/// Core hands these across as strings. The mapping is the one place a Core-side addition breaks the
/// Bridge, so each known value is pinned and the unrecognised case is asserted to degrade rather than
/// throw — <c>unlinked</c> arrived exactly that way and a strict parse would have been a 500.
/// </summary>
public sealed class StatusMappingTests
{
    [Theory]
    [InlineData("active", PlayerSessionStatus.Active)]
    [InlineData("blocked", PlayerSessionStatus.Blocked)]
    [InlineData("not_whitelisted", PlayerSessionStatus.NotWhitelisted)]
    [InlineData("unlinked", PlayerSessionStatus.Unlinked)]
    public void PlayerSessionStatus_MapsEveryValueCoreSends(string sent, PlayerSessionStatus expected)
        => Assert.Equal(expected, PlayerSessionStatuses.FromCentralApi(sent));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Active")]              // Core sends this one lower-cased; casing is not guessed at.
    [InlineData("something_new")]
    public void PlayerSessionStatus_DegradesUnrecognisedValuesToUnknown(string? sent)
        => Assert.Equal(PlayerSessionStatus.Unknown, PlayerSessionStatuses.FromCentralApi(sent));

    [Theory]
    [InlineData("Active", PhoneStatus.Active)]
    [InlineData("Suspended", PhoneStatus.Suspended)]
    [InlineData("Deactivated", PhoneStatus.Deactivated)]
    [InlineData("something_new", PhoneStatus.Unknown)]
    [InlineData(null, PhoneStatus.Unknown)]
    public void PhoneStatus_MapsThroughPhoneSummary(string? sent, PhoneStatus expected)
    {
        var summary = PhoneSummary.Create(new ApiModels.PhoneDto
        {
            Id = Guid.NewGuid(),
            Number = "12345678",
            RegisteredTo = Guid.NewGuid(),
            Status = sent,
            IsPoweredOn = true,
        });

        Assert.Equal(expected, summary.Status);
    }

    [Theory]
    [InlineData("Pending", CompanyApplicationStatus.Pending)]
    [InlineData("InProgress", CompanyApplicationStatus.InProgress)]
    [InlineData("Accepted", CompanyApplicationStatus.Accepted)]
    [InlineData("Denied", CompanyApplicationStatus.Denied)]
    [InlineData("something_new", CompanyApplicationStatus.Unknown)]
    [InlineData(null, CompanyApplicationStatus.Unknown)]
    public void CompanyApplicationStatus_MapsThroughCompanyApplicationSummary(
        string? sent, CompanyApplicationStatus expected)
    {
        var summary = CompanyApplicationSummary.Create(new ApiModels.CompanyApplicationDto
        {
            ApplicationId = Guid.NewGuid(),
            CharacterId = Guid.NewGuid(),
            Message = "let me in",
            Status = sent,
        });

        Assert.Equal(expected, summary.Status);
    }

    [Fact]
    public void CharacterSummary_CarriesOnlyWhatCharacterSelectNeeds()
    {
        var characterId = Guid.NewGuid();

        var summary = CharacterSummary.Create(new ApiModels.CharacterDto
        {
            CharacterId = characterId,
            Name = new ApiModels.CharacterNameDto { First = "Max", Last = "Mustermann" },
            Appearance = new ApiModels.CharacterAppearanceDto { SkinTone = "white", Head = "white_02" },
            // Deliberately populated: Core still sends these, and the Bridge must drop them.
            SessionActive = true,
            SessionStartedAt = DateTimeOffset.UnixEpoch,
            SessionEndedAt = DateTimeOffset.UnixEpoch,
        });

        Assert.Equal(characterId, summary.CharacterId);
        Assert.Equal(new CharacterName("Max", "Mustermann"), summary.Name);
        Assert.Equal(new CharacterAppearance("white", "white_02"), summary.Appearance);

        // Asserted on the type so re-adding a session field fails here rather than quietly widening
        // the mod-facing contract again.
        Assert.DoesNotContain(
            typeof(CharacterSummary).GetProperties(),
            property => property.Name.Contains("Session", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CreateCharacterRequest_PassesNameAndAppearanceToCoreUnchanged()
    {
        var accountId = Guid.NewGuid();
        var request = new CreateCharacterRequest(
            Guid.NewGuid(), new CharacterName("jürgen", "Müller"), new CharacterAppearance("White", "white_02"));

        var central = request.ToCentral(accountId);

        Assert.Equal(accountId, central.AccountId);
        Assert.Equal("jürgen", central.Name!.First);
        Assert.Equal("Müller", central.Name.Last);
        Assert.Equal("White", central.Appearance!.SkinTone);
        Assert.Equal("white_02", central.Appearance.Head);
    }

    [Fact]
    public void CreateCharacterRequest_SendsMissingObjectsAsEmptyStrings_SoCoreValidatesThem()
    {
        // System.Text.Json binds a JSON null into these non-nullable members. Sent on as null, Kiota
        // would omit the properties and Core would answer with a bodiless 400; empty strings reach
        // Core's validation and come back as an "Invalid name" problem the mod can show.
        var request = new CreateCharacterRequest(Guid.NewGuid(), null!, null!);

        var central = request.ToCentral(Guid.NewGuid());

        Assert.Equal(string.Empty, central.Name!.First);
        Assert.Equal(string.Empty, central.Name.Last);
        Assert.Equal(string.Empty, central.Appearance!.SkinTone);
        Assert.Equal(string.Empty, central.Appearance.Head);
    }
}
