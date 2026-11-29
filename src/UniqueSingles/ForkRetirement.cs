using NzbDrone.Common.Http;
using NzbDrone.Core.HealthCheck;

namespace NzbDrone.Core.Plugins;

/// <summary>
/// This fork no longer publishes releases: its changes are in the original plugin, or on their way there. While the
/// fork is loaded, System > Status shows a warning that points to the original. Once the original is installed,
/// <see cref="StaleInstallCleanup"/> removes the fork on the next start.
/// </summary>
public class ForkRetirement : IProvideHealthCheck
{
    public const string OriginalOwner = "jtstothard";
    public const string OriginalUrl = "https://github.com/jtstothard/lidarr-plugin-uniquesingles";
    public const string InstructionsUrl = UniqueSinglesPlugin.RepositoryUrl + "#this-fork-is-retired";

    internal const string Message = "The Unique Singles fork you have installed is retired and gets no more updates. In System > Plugins, install Unique Singles from " + OriginalUrl + ", then restart Lidarr twice. Your settings are kept.";

    public bool CheckOnStartup => true;

    public bool CheckOnSchedule => true;

    public NzbDrone.Core.HealthCheck.HealthCheck Check()
    {
        // Set the fields directly: the constructor that takes a message needs a HealthCheckReason, and newer Lidarr
        // builds require one that plugins can't add.
        return new NzbDrone.Core.HealthCheck.HealthCheck
        {
            Source = GetType(),
            Type = HealthCheckResult.Warning,
            Message = Message,
            WikiUrl = new HttpUri(InstructionsUrl)
        };
    }
}
