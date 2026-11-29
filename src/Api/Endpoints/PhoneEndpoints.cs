using ELifeRPG.Bridge.Api.Extensions;
using ELifeRPG.BackendApiClient;
using ApiModels = ELifeRPG.BackendApiClient.Models;

namespace ELifeRPG.Bridge.Api.Endpoints;

/// <summary>
/// The handset itself: provisioning, power, PIN, preferences, apps, the store, and the two
/// enforcement actions.
///
/// These are the only phone routes that name an acting character. Possession is proven once, when
/// the phone is switched on — the Central API's guard chain then requires a powered-on phone for
/// every app operation, so contacts and messages (see <see cref="PhoneContactEndpoints"/> and
/// <see cref="PhoneMessageEndpoints"/>) address a phone by id alone.
/// </summary>
public static class PhoneEndpoints
{
    public static WebApplication MapPhoneEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("").WithTags("Phone");

        group.MapPost("phones", async (
                ProvisionPhoneRequest request,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones.PostAsync(
                        new ApiModels.ProvisionPhoneRequestDto { CharacterId = request.CharacterId, Pin = request.Pin },
                        cancellationToken: cancellationToken),
                    phone => phone is null
                        ? Results.Problem("Central API returned an empty provisioning response.")
                        : Results.Ok(new ProvisionedPhone(phone.PhoneId!.Value, phone.Number!)));
            })
            .Produces<ProvisionedPhone>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithName("ProvisionPhone")
            .WithDescription("Provisions a phone with a fresh number, registered to a character. Ships powered off, with its system apps installed — Bank and Map come from the store. The PIN is optional: 4-8 digits, never readable back, and a phone provisioned without one is open to whoever holds it. Every new phone starts with setupCompleted false, so the mod can offer first-launch setup.");

        group.MapGet("characters/{characterId:guid}/phones", async (
                Guid characterId,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Characters[characterId].Phones.GetAsync(cancellationToken: cancellationToken),
                    phones => Results.Ok(phones?.Select(PhoneSummary.Create).ToList() ?? []));
            })
            .Produces<IEnumerable<PhoneSummary>>()
            .WithName("ListCharacterPhones")
            .WithDescription("Lists the phones registered to a character. A character may hold several, each with its own number.");

        group.MapGet("phones/{phoneId:guid}", async (
                Guid phoneId,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].GetAsync(cancellationToken: cancellationToken),
                    phone => phone is null
                        ? Results.Problem("Central API returned an empty phone response.")
                        : Results.Ok(PhoneSummary.Create(phone)));
            })
            .Produces<PhoneSummary>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetPhone")
            .WithDescription("Gets a phone: its number, status, power state, blocklist, installed apps and preferences — everything needed to rebuild it after a restart. hasPin and setupCompleted tell a restored phone whether to start on the lock screen, the setup screen, or neither. Never the PIN itself.");

        group.MapPost("phones/{phoneId:guid}/power", async (
                Guid phoneId,
                SetPhonePowerRequest request,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].Power.PostAsync(
                        new ApiModels.SetPhonePowerRequestDto
                        {
                            CharacterId = request.CharacterId,
                            IsPoweredOn = request.IsPoweredOn,
                            Pin = request.Pin,
                        },
                        cancellationToken: cancellationToken),
                    power => power is null
                        ? Results.Problem("Central API returned an empty power response.")
                        : Results.Ok(new PhonePowerState(power.IsPoweredOn ?? false)));
            })
            .Produces<PhonePowerState>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("SetPhonePower")
            .WithDescription("Powers a phone on or off, and is where possession is checked: the owner acts freely, anyone else must send the PIN. Powering on delivers anything queued for the number. Repeating a call is not an error.");

        group.MapPost("phones/{phoneId:guid}/pin", async (
                Guid phoneId,
                ChangePhonePinRequest request,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].Pin.PostAsync(
                        new ApiModels.ChangePinRequestDto
                        {
                            CharacterId = request.CharacterId,
                            NewPin = request.NewPin,
                            Pin = request.Pin,
                        },
                        cancellationToken: cancellationToken),
                    _ => Results.Ok());
            })
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status410Gone)
            .WithName("ChangePhonePin")
            .WithDescription("Sets a new PIN and marks the phone as set up. The owner needs no current PIN — this is what first-launch setup and \"Forgot PIN?\" use. Anyone else must send the current PIN (or none, on a phone without one), so whoever picks a phone up and knows the code can lock the previous owner out until they reset it.");

        // POST rather than the Central API's DELETE: Reforger's REST client sends only GET and POST,
        // and this is the surface the mod calls. The actor travels in the body accordingly.
        group.MapPost("phones/{phoneId:guid}/pin/remove", async (
                Guid phoneId,
                PhoneActorRequest request,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].Pin.DeleteAsync(
                        configuration =>
                        {
                            configuration.QueryParameters.CharacterId = request.CharacterId;
                            configuration.QueryParameters.Pin = request.Pin;
                        },
                        cancellationToken),
                    _ => Results.Ok());
            })
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status410Gone)
            .WithName("RemovePhonePin")
            .WithDescription("Removes the PIN, leaving the phone open to whoever holds it, and marks it as set up — also how an owner chooses \"no PIN\" on first launch. Same gate as changing the PIN. Idempotent.");

        group.MapPost("phones/{phoneId:guid}/unlock", async (
                Guid phoneId,
                UnlockPhoneRequest request,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].Unlock.PostAsync(
                        new ApiModels.UnlockPhoneRequestDto { CharacterId = request.CharacterId, Pin = request.Pin },
                        cancellationToken: cancellationToken),
                    _ => Results.Ok());
            })
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status410Gone)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithName("UnlockPhone")
            .WithDescription("Checks a PIN typed on the lock screen, so the gameserver keeps no copy of it. 200 if the phone opens: always for its owner, always when it has no PIN, otherwise only with the right PIN (403). After 5 wrong PINs the phone refuses every non-owner attempt for 30 seconds with 429; retryAfter in the problem body (and the Retry-After header) says how many seconds. The owner is never counted or refused.");

        group.MapGet("phones/{phoneId:guid}/preferences", async (
                Guid phoneId,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].Preferences.GetAsync(cancellationToken: cancellationToken),
                    preferences => Results.Ok(PhonePreferences.Create(preferences)));
            })
            .Produces<PhonePreferences>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetPhonePreferences")
            .WithDescription("Gets a phone's home screen layout, wallpaper and Do Not Disturb. Empty values mean the mod's defaults, which is what a new phone starts with.");

        // POST rather than the Central API's PATCH: Reforger's REST client can not send PATCH, and
        // this is the surface the mod calls. Still a partial update — see UpdatePhonePreferencesRequest.
        group.MapPost("phones/{phoneId:guid}/preferences", async (
                Guid phoneId,
                UpdatePhonePreferencesRequest request,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].Preferences.PatchAsync(
                        request.ToCentralApi(),
                        cancellationToken: cancellationToken),
                    preferences => Results.Ok(PhonePreferences.Create(preferences)));
            })
            .Produces<PhonePreferences>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status410Gone)
            .WithName("UpdatePhonePreferences")
            .WithDescription("Changes only the preferences it is sent, and returns all of them. homeLayout (at most 1024 characters) and layoutVersion travel together; wallpaper is at most 64. Takes the owner, or the PIN from whoever else is holding the phone, and works with the phone off.");

        group.MapGet("phones/{phoneId:guid}/apps", async (
                Guid phoneId,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].Apps.GetAsync(cancellationToken: cancellationToken),
                    apps => Results.Ok(apps?.Select(PhoneApp.Create).ToList() ?? []));
            })
            .Produces<IEnumerable<PhoneApp>>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ListPhoneApps")
            .WithDescription("Lists the apps installed on a phone, and which of them are system apps that can not be removed.");

        group.MapGet("phones/{phoneId:guid}/app-store/apps", async (
                Guid phoneId,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].AppStore.Apps.GetAsync(cancellationToken: cancellationToken),
                    apps => Results.Ok(apps?.Select(StoreApp.Create).ToList() ?? []));
            })
            .Produces<IEnumerable<StoreApp>>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status410Gone)
            .WithName("ListStoreApps")
            .WithDescription("Lists what the store offers and whether this phone already has each one. The phone's own system apps are not offered — they can be neither installed nor removed from here. Browsing happens on the handset, so this runs the app guard chain: a powered-off phone is 409.");

        group.MapPut("phones/{phoneId:guid}/apps/{appKey}", async (
                Guid phoneId,
                string appKey,
                PhoneActorRequest request,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].Apps[appKey].PutAsync(
                        new ApiModels.PhoneActorRequestDto { CharacterId = request.CharacterId, Pin = request.Pin },
                        cancellationToken: cancellationToken),
                    _ => Results.Ok());
            })
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status410Gone)
            .WithName("InstallPhoneApp")
            .WithDescription("Installs an app. Every phone can run every app, system apps included — installing one is how a phone provisioned before that app existed receives it. Idempotent.");

        group.MapDelete("phones/{phoneId:guid}/apps/{appKey}", async (
                Guid phoneId,
                string appKey,
                Guid characterId,
                string? pin,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].Apps[appKey].DeleteAsync(
                        configuration =>
                        {
                            configuration.QueryParameters.CharacterId = characterId;
                            configuration.QueryParameters.Pin = pin;
                        },
                        cancellationToken),
                    _ => Results.Ok());
            })
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("UninstallPhoneApp")
            .WithDescription("Uninstalls a store app. Idempotent, and nothing stored is lost — contacts and threads belong to the phone, so reinstalling brings them back. A system app is refused with 409: it is the phone's own software.");

        group.MapPost("phones/{phoneId:guid}/suspend", async (
                Guid phoneId,
                SuspendPhoneRequest request,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].Suspend.PostAsync(
                        new ApiModels.SuspendPhoneRequestDto { Reason = request.Reason },
                        cancellationToken: cancellationToken),
                    _ => Results.Ok());
            })
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status410Gone)
            .WithName("SuspendPhone")
            .WithDescription("Locks a number from outside its owner's control: it can neither send nor receive, and messages to it are dropped rather than queued. Takes no acting character and no PIN — the point of an enforcement action is that the holder does not consent. Nothing stored is lost.");

        group.MapPost("phones/{phoneId:guid}/restore", async (
                Guid phoneId,
                EliferpgApiClient apiClient,
                CancellationToken cancellationToken) =>
            {
                return await ApiCallExtensions.ExecuteAsync(
                    () => apiClient.Api.Phones[phoneId].Restore.PostAsync(cancellationToken: cancellationToken),
                    _ => Results.Ok());
            })
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("RestorePhone")
            .WithDescription("Lifts a suspension, handing the number back whole with its blocklist intact. A deactivated phone stays retired.");

        return app;
    }
}

/// <summary><paramref name="Pin"/> may be omitted or empty for a phone with no PIN.</summary>
public sealed record ProvisionPhoneRequest(Guid CharacterId, string? Pin = null);

public sealed record ProvisionedPhone(Guid PhoneId, string Number);

public sealed record SetPhonePowerRequest(Guid CharacterId, bool IsPoweredOn, string? Pin = null);

public sealed record PhonePowerState(bool IsPoweredOn);

public sealed record ChangePhonePinRequest(Guid CharacterId, string NewPin, string? Pin = null);

/// <summary>The character at the lock screen and the PIN they typed. The owner may send anything.</summary>
public sealed record UnlockPhoneRequest(Guid CharacterId, string? Pin = null);

/// <summary>The acting character for a platform command, plus the PIN when they are not the owner.</summary>
public sealed record PhoneActorRequest(Guid CharacterId, string? Pin = null);

public sealed record SuspendPhoneRequest(string Reason);

/// <summary>
/// Omitted (null) fields are left unchanged; <c>""</c> clears one back to the mod's default.
/// <paramref name="LayoutVersion"/> and <paramref name="HomeLayout"/> must be sent together — the
/// Central API refuses one without the other with 400.
/// </summary>
public sealed record UpdatePhonePreferencesRequest(
    Guid CharacterId,
    string? Pin = null,
    int? LayoutVersion = null,
    string? HomeLayout = null,
    string? Wallpaper = null,
    bool? DoNotDisturb = null)
{
    // Kiota skips null properties when it serialises, so an omitted field stays omitted on the way
    // to the Central API rather than arriving as an explicit null.
    public ApiModels.UpdatePhonePreferencesRequestDto ToCentralApi() => new()
    {
        CharacterId = CharacterId,
        Pin = Pin,
        LayoutVersion = LayoutVersion?.ToUntypedNode(),
        HomeLayout = HomeLayout,
        Wallpaper = Wallpaper,
        DoNotDisturb = DoNotDisturb,
    };
}

/// <summary>
/// The phone's own settings, shared by everyone looking at it. Opaque to the Bridge and the Central
/// API alike: <paramref name="HomeLayout"/> and <paramref name="Wallpaper"/> are the mod's formats,
/// stored as-is, and <paramref name="LayoutVersion"/> is what lets the mod migrate its layout later.
/// </summary>
public sealed record PhonePreferences(int LayoutVersion, string HomeLayout, string Wallpaper, bool DoNotDisturb)
{
    /// <summary>
    /// Every field defaults to the empty "use the mod's defaults" value, so a missing object — or a
    /// Central API from before preferences existed — reads as a phone nobody has customised.
    /// </summary>
    public static PhonePreferences Create(ApiModels.PhonePreferencesDto? source) => new(
        // LayoutVersion crosses as an UntypedNode, not an int — see UntypedNodeExtensions.
        source?.LayoutVersion?.ToInt32() ?? 0,
        source?.HomeLayout ?? string.Empty,
        source?.Wallpaper ?? string.Empty,
        source?.DoNotDisturb ?? false);
}

/// <summary>
/// <paramref name="IsSystemApp"/> is what tells the mod which rows it may offer to remove, without a
/// second call to the store to work it out by omission.
/// </summary>
public sealed record PhoneApp(string Key, string DisplayName, bool IsSystemApp)
{
    public static PhoneApp Create(ApiModels.PhoneAppDto source) =>
        new(source.Key!, source.DisplayName!, source.IsSystemApp ?? false);
}

/// <summary>
/// A store entry. No <c>IsSystemApp</c>: the store lists only what it can act on, so the field would
/// be a constant false on every row.
/// </summary>
public sealed record StoreApp(string Key, string DisplayName, bool IsInstalled)
{
    public static StoreApp Create(ApiModels.StoreAppDto source) =>
        new(source.Key!, source.DisplayName!, source.IsInstalled ?? false);
}

/// <summary>
/// Note what is absent: the PIN. The Central API never returns it on any read, and neither does this
/// — a response that echoed it would hand it to anyone who can reach the Bridge.
/// <paramref name="HasPin"/> and <paramref name="SetupCompleted"/> say only whether there is one and
/// whether the owner has chosen yet: no PIN and not set up means show first-launch setup; no PIN and
/// set up means the owner chose none.
/// </summary>
public sealed record PhoneSummary(
    Guid PhoneId,
    string Number,
    Guid RegisteredTo,
    PhoneStatus Status,
    bool IsPoweredOn,
    bool HasPin,
    bool SetupCompleted,
    IReadOnlyList<string> BlockedNumbers,
    IReadOnlyList<string> InstalledApps,
    PhonePreferences Preferences)
{
    public static PhoneSummary Create(ApiModels.PhoneDto source) => new(
        source.Id!.Value,
        source.Number!,
        source.RegisteredTo!.Value,
        FromCentralApi(source.Status),
        source.IsPoweredOn ?? false,
        source.HasPin ?? false,
        source.SetupCompleted ?? false,
        source.BlockedNumbers ?? [],
        source.InstalledApps ?? [],
        PhonePreferences.Create(source.Preferences));

    private static PhoneStatus FromCentralApi(string? status) => status switch
    {
        "Active" => PhoneStatus.Active,
        "Suspended" => PhoneStatus.Suspended,
        "Deactivated" => PhoneStatus.Deactivated,
        _ => PhoneStatus.Unknown,
    };
}

/// <summary>
/// Whether a number is usable. Suspended is reported distinctly from Deactivated so the mod can tell
/// "locked, and it may come back" from "retired for good". Member names match the strings Core emits.
/// </summary>
public enum PhoneStatus
{
    /// <summary>Core sent a status this build does not know. See PlayerSessionStatus.Unknown.</summary>
    Unknown = 0,

    Active,

    Suspended,

    Deactivated,
}
