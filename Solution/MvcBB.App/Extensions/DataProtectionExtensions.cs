using Microsoft.AspNetCore.DataProtection;

namespace MvcBB.App.Extensions
{
    /// <summary>
    /// Keeps the keys that encrypt the sign-in cookie (and antiforgery tokens
    /// and TempData) on disk, so they survive the App restarting.
    ///
    /// ASP.NET Core's own choice of key store depends on the account the App
    /// runs as. Under IIS without a loaded user profile, which is common on
    /// shared hosting, it can only hold the keys in memory: every app pool
    /// recycle, idle shutdown or deploy then makes new ones, nobody's cookie
    /// can be read any more, and everyone is signed out, "Remember me" or not.
    /// </summary>
    public static class DataProtectionExtensions
    {
        /// <summary>Where the keys go. Relative paths are from the App's folder.</summary>
        public const string KeysPathSetting = "DataProtection:KeysPath";

        public const string DefaultKeysPath = "App_Data/DataProtection-Keys";

        // Part of how the keys are applied: changing it signs everyone out.
        private const string ApplicationName = "MvcBB.App";

        /// <summary>
        /// Returns null once the keys are set to persist. If the folder can't
        /// be written to, leaves ASP.NET Core's defaults in place (so signing
        /// in still works) and returns a warning to log.
        /// </summary>
        public static string? AddPersistentDataProtection(this IServiceCollection services, IConfiguration configuration, string contentRootPath)
        {
            var configured = configuration[KeysPathSetting];
            var path = Path.Combine(contentRootPath,
                string.IsNullOrWhiteSpace(configured) ? DefaultKeysPath : configured.Trim());

            DirectoryInfo folder;
            try
            {
                folder = Directory.CreateDirectory(Path.GetFullPath(path));
                // Creating an existing folder succeeds even when it's read-only,
                // so try a real write.
                var probe = Path.Combine(folder.FullName, Path.GetRandomFileName());
                using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
                {
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return $"Can't write to the key folder '{path}' ({ex.Message}). Members may be signed out whenever the App restarts. " +
                    $"Give the App's account write access to it, or set {KeysPathSetting} to a folder it can write to.";
            }

            var builder = services.AddDataProtection()
                .SetApplicationName(ApplicationName)
                .PersistKeysToFileSystem(folder);

            // Encrypt the key files where the platform can do it without any
            // setup. Machine scope, because the account may have no profile.
            if (OperatingSystem.IsWindows())
            {
                builder.ProtectKeysWithDpapi(protectToLocalMachine: true);
            }

            return null;
        }
    }
}
