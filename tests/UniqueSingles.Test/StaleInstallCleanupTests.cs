using NzbDrone.Core.Plugins;
using Xunit;

namespace UniqueSingles.Test;

public sealed class StaleInstallCleanupTests : IDisposable
{
    private static readonly Version Running = new(1, 1, 0, 20);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "uniquesingles-plugins-test-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<string, Version> _versions = new(StringComparer.OrdinalIgnoreCase);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private string Install(string owner, Version version)
    {
        var folder = Path.Combine(_root, owner, StaleInstallCleanup.PluginFolderName);
        Directory.CreateDirectory(folder);
        var dll = Path.Combine(folder, StaleInstallCleanup.AssemblyFileName);
        File.WriteAllText(dll, "");
        _versions[dll] = version;
        return folder;
    }

    private List<string> Find() =>
        StaleInstallCleanup.FindStaleCopies(_root, UniqueSinglesPlugin.RepositoryOwner, Running, path => _versions.TryGetValue(path, out var v) ? v : null);

    [Fact]
    public void Finds_an_older_fork_build_under_the_previous_owner()
    {
        Install(UniqueSinglesPlugin.RepositoryOwner, Running);
        var old = Install("previous-owner", new Version(1, 1, 0, 13));

        Assert.Equal(new[] { old }, Find());
    }

    [Fact]
    public void Leaves_jtstothards_original_plugin_alone()
    {
        Install(UniqueSinglesPlugin.RepositoryOwner, Running);
        Install("jtstothard", new Version(1, 0, 2, 194));

        Assert.Empty(Find());
    }

    [Fact]
    public void Leaves_a_newer_build_under_another_owner_alone()
    {
        Install(UniqueSinglesPlugin.RepositoryOwner, Running);
        Install("someone-else", new Version(1, 1, 0, 200));

        Assert.Empty(Find());
    }

    [Fact]
    public void Does_nothing_when_the_running_copy_is_not_installed_under_its_own_owner()
    {
        // a local build, or a copy installed from somewhere unexpected, must not delete the only working install
        Install("previous-owner", new Version(1, 1, 0, 13));

        Assert.Empty(Find());
    }

    [Fact]
    public void Never_returns_the_running_copys_own_folder()
    {
        Install(UniqueSinglesPlugin.RepositoryOwner, Running);

        Assert.Empty(Find());
    }

    [Fact]
    public void Ignores_other_plugins_and_owner_folders_without_this_plugin()
    {
        Install(UniqueSinglesPlugin.RepositoryOwner, Running);
        Directory.CreateDirectory(Path.Combine(_root, "previous-owner", "Lidarr.Plugin.Deezer"));
        Directory.CreateDirectory(Path.Combine(_root, "empty-owner"));

        Assert.Empty(Find());
    }

    [Fact]
    public void Skips_a_copy_whose_version_cannot_be_read()
    {
        Install(UniqueSinglesPlugin.RepositoryOwner, Running);
        var unreadable = Install("previous-owner", new Version(1, 1, 0, 13));
        _versions.Remove(Path.Combine(unreadable, StaleInstallCleanup.AssemblyFileName));

        Assert.Empty(Find());
    }

    [Fact]
    public void Returns_nothing_when_the_plugin_folder_does_not_exist()
    {
        Assert.Empty(StaleInstallCleanup.FindStaleCopies(Path.Combine(_root, "missing"), UniqueSinglesPlugin.RepositoryOwner, Running));
        Assert.Empty(StaleInstallCleanup.FindForkCopiesToRetire(Path.Combine(_root, "missing"), ForkRetirement.OriginalOwner));
    }

    private List<string> Retire() =>
        StaleInstallCleanup.FindForkCopiesToRetire(_root, ForkRetirement.OriginalOwner, path => _versions.TryGetValue(path, out var v) ? v : null);

    [Fact]
    public void Retires_every_fork_copy_once_the_original_is_installed()
    {
        var current = Install(UniqueSinglesPlugin.RepositoryOwner, Running);
        var previous = Install("previous-owner", new Version(1, 1, 0, 13));
        Install(ForkRetirement.OriginalOwner, new Version(1, 0, 2, 194));

        Assert.Equal(new[] { current, previous }.OrderBy(p => p), Retire().OrderBy(p => p));
    }

    [Fact]
    public void Keeps_the_fork_while_the_original_is_not_installed()
    {
        Install(UniqueSinglesPlugin.RepositoryOwner, Running);
        Install("previous-owner", new Version(1, 1, 0, 13));

        Assert.Empty(Retire());
    }

    [Fact]
    public void Never_retires_the_original_or_other_1_0_builds()
    {
        Install(ForkRetirement.OriginalOwner, new Version(1, 0, 2, 194));
        Install("someone-else", new Version(1, 0, 2, 100));

        Assert.Empty(Retire());
    }

    [Fact]
    public void Skips_a_fork_copy_whose_version_cannot_be_read()
    {
        Install(ForkRetirement.OriginalOwner, new Version(1, 0, 2, 194));
        var unreadable = Install(UniqueSinglesPlugin.RepositoryOwner, Running);
        _versions.Remove(Path.Combine(unreadable, StaleInstallCleanup.AssemblyFileName));

        Assert.Empty(Retire());
    }

    [Fact]
    public void Health_check_warns_and_points_to_the_original()
    {
        var check = new ForkRetirement().Check();

        Assert.Equal(NzbDrone.Core.HealthCheck.HealthCheckResult.Warning, check.Type);
        Assert.Equal(typeof(ForkRetirement), check.Source);
        Assert.Contains(ForkRetirement.OriginalUrl, check.Message);
        Assert.Equal(ForkRetirement.InstructionsUrl, check.WikiUrl.FullUri);
    }
}
