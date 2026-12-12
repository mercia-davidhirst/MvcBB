using MvcBB.Shared.Models.Settings;

namespace MvcBB.App.Extensions;

/// <summary>
/// Who may use Search: signed-in members always, guests (visitors who are not
/// signed in) only while "Let guests use Search" is on in Admin &gt; Settings.
/// </summary>
public static class SearchAccess
{
    public static bool IsAvailable(bool signedIn, DisplaySettings settings) =>
        signedIn || settings.GuestSearchEnabled;
}
