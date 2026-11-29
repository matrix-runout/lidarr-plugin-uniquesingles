using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NLog;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Plugins;

/// <summary>
/// Lidarr installs a plugin into plugins/&lt;owner&gt;/&lt;repo&gt;, taking the owner from the release URL, and loads every
/// plugin folder it finds. When this fork's repository moved to a new owner, the next update landed in a new folder
/// and left the previous install in place, so Lidarr loaded two copies. On startup, this removes copies of this fork
/// that sit under a different owner. Only this fork's builds (1.1 and later) no newer than the running copy are
/// removed, so jtstothard's original plugin (1.0.x) and unrelated plugins are never touched.
/// </summary>
public class StaleInstallCleanup : IHandle<ApplicationStartedEvent>
{
    internal const string PluginFolderName = "lidarr-plugin-uniquesingles";
    internal const string AssemblyFileName = "Lidarr.Plugin.UniqueSingles.dll";

    // this fork's releases start at 1.1; jtstothard's original plugin is 1.0.x
    private static readonly Version FirstForkVersion = new(1, 1);

    private readonly IAppFolderInfo _appFolderInfo;
    private readonly Logger _logger;

    public StaleInstallCleanup(IAppFolderInfo appFolderInfo, Logger logger)
    {
        _appFolderInfo = appFolderInfo;
        _logger = logger;
    }

    public void Handle(ApplicationStartedEvent message)
    {
        try
        {
            var pluginRoot = _appFolderInfo.GetPluginPath();

            // The fork is retired. Once the original plugin is installed, remove every copy of the fork so only the
            // original loads after the next restart.
            var forkCopies = FindForkCopiesToRetire(pluginRoot, ForkRetirement.OriginalOwner);
            if (forkCopies.Count > 0)
            {
                foreach (var folder in forkCopies)
                {
                    Delete(folder);
                    _logger.Warn("Removed the retired Unique Singles fork at {0} because the original plugin from {1} is installed. Restart Lidarr to finish the switch. Your Unique Singles settings are kept.", folder, ForkRetirement.OriginalUrl);
                }

                return;
            }

            var ownVersion = typeof(StaleInstallCleanup).Assembly.GetName().Version;

            foreach (var folder in FindStaleCopies(pluginRoot, UniqueSinglesPlugin.RepositoryOwner, ownVersion))
            {
                Delete(folder);
                _logger.Warn("Removed an older copy of the Unique Singles plugin at {0}. It was left behind when the plugin's GitHub repository moved. Restart Lidarr to finish removing it.", folder);
            }
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Couldn't check for other copies of the Unique Singles plugin. If System > Plugins lists Unique Singles twice, uninstall both and install from {0}.", ForkRetirement.OriginalUrl);
        }
    }

    private static void Delete(string folder)
    {
        Directory.Delete(folder, true);

        var ownerFolder = Path.GetDirectoryName(folder);
        if (ownerFolder != null && Directory.Exists(ownerFolder) && Directory.GetFileSystemEntries(ownerFolder).Length == 0)
        {
            Directory.Delete(ownerFolder);
        }
    }

    /// <summary>
    /// When the original plugin is installed under plugins/&lt;originalOwner&gt;/lidarr-plugin-uniquesingles, returns the
    /// folders under every other owner that hold a build of this fork (1.1 and later), including the running copy.
    /// Returns nothing while the original isn't installed, so the fork never removes the only working copy.
    /// </summary>
    internal static List<string> FindForkCopiesToRetire(string? pluginRoot, string originalOwner, Func<string, Version?>? readVersion = null)
    {
        readVersion ??= ReadVersion;

        var copies = new List<string>();

        if (string.IsNullOrWhiteSpace(pluginRoot) || !Directory.Exists(pluginRoot))
        {
            return copies;
        }

        if (!File.Exists(Path.Combine(pluginRoot, originalOwner, PluginFolderName, AssemblyFileName)))
        {
            return copies;
        }

        foreach (var ownerFolder in Directory.GetDirectories(pluginRoot))
        {
            if (string.Equals(Path.GetFileName(ownerFolder), originalOwner, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var candidate = Path.Combine(ownerFolder, PluginFolderName);
            var assemblyPath = Path.Combine(candidate, AssemblyFileName);
            var version = File.Exists(assemblyPath) ? readVersion(assemblyPath) : null;

            if (version != null && version >= FirstForkVersion)
            {
                copies.Add(candidate);
            }
        }

        return copies;
    }

    /// <summary>
    /// Returns plugins/&lt;other owner&gt;/lidarr-plugin-uniquesingles folders that hold an older or equal build of this
    /// fork. The running copy's own folder is skipped, and so is the whole check unless the running copy is installed
    /// where expected.
    /// </summary>
    internal static List<string> FindStaleCopies(string? pluginRoot, string ownOwner, Version? ownVersion, Func<string, Version?>? readVersion = null)
    {
        readVersion ??= ReadVersion;

        var stale = new List<string>();

        if (string.IsNullOrWhiteSpace(pluginRoot) || !Directory.Exists(pluginRoot) || ownVersion == null)
        {
            return stale;
        }

        if (!File.Exists(Path.Combine(pluginRoot, ownOwner, PluginFolderName, AssemblyFileName)))
        {
            return stale;
        }

        foreach (var ownerFolder in Directory.GetDirectories(pluginRoot))
        {
            if (string.Equals(Path.GetFileName(ownerFolder), ownOwner, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var candidate = Path.Combine(ownerFolder, PluginFolderName);
            var assemblyPath = Path.Combine(candidate, AssemblyFileName);
            var version = File.Exists(assemblyPath) ? readVersion(assemblyPath) : null;

            if (version != null && version >= FirstForkVersion && version.Major == ownVersion.Major && version <= ownVersion)
            {
                stale.Add(candidate);
            }
        }

        return stale;
    }

    private static Version? ReadVersion(string assemblyPath)
    {
        try
        {
            // reads the version from the file's metadata without loading the assembly
            return AssemblyName.GetAssemblyName(assemblyPath).Version;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
