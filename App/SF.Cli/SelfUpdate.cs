#region Usings
using SF.App.Services.Updates;
using System;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
#endregion

namespace SF.Cli;

/// <summary>
/// sharpfactory self-update [--check]: installs the newest release of the command line over this one, with the app's
/// update code: the release's SHA256SUMS.txt must be signed with The Sharp Factory's key and the download must match
/// it, and the files are swapped so that a failure leaves this copy as it was. A light copy (one that needs .NET
/// installed) installs the light download, a full copy the full one, so the copy stays what it was.
/// </summary>
internal static class SelfUpdate
{
    public static int Run(string[] args)
    {
        var parsed = CommandArgs.Parse(args, 0, 0, new[] { "--check", Output.JsonFlag }, Array.Empty<string>());
        if(parsed.Error != null)
            return Program.ArgumentError(parsed.Error);

        var install = CliInstall.Find(Environment.ProcessPath, CliInstall.CurrentRuntime(), IsLightBuild());
        using(var http = new HttpClient())
        {
            return RunAsync(parsed, http, UpdateChecker.GetFeedUri(), UpdateSignature.ReleaseKey, install, CurrentVersion()).GetAwaiter().GetResult();
        }
    }

    /// <summary>
    /// The command, with what it depends on given (the tests serve a release of their own, signed with their key).
    /// </summary>
    internal static async Task<int> RunAsync(CommandArgs parsed, HttpClient http, Uri feed, string trustedKey, CliInstall install, Version current)
    {
        if(install.Problem != null)
        {
            Console.Error.WriteLine(install.Problem);
            return 1;
        }

        var check = parsed.Has("--check");
        using(var output = Output.Create(parsed))
        {
            output.Progress.WriteLine($"Looking for a newer version than sharpfactory {current}");
            var result = await new UpdateChecker(http, feed, current, install.PackageName).CheckAsync(CancellationToken.None);
            if(result.Status == UpdateCheckStatus.Failed)
            {
                Console.Error.WriteLine($"ERROR: {result.Problem}");
                return 1;
            }

            var latest = result.Release.Version;
            if(result.Status == UpdateCheckStatus.UpToDate)
            {
                output.Text.WriteLine($"sharpfactory {current} is the newest version.");
                WriteJson(output, current, latest, install, false, false);
                return 0;
            }

            if(check)
            {
                output.Text.WriteLine($"sharpfactory {latest} is out (this is {current}): sharpfactory self-update installs it.");
                WriteJson(output, current, latest, install, true, false);
                //as update --check: 1 says there is something to do
                return 1;
            }

            if(!result.Release.CanInstall)
            {
                Console.Error.WriteLine($"ERROR: release {latest} has no {install.PackageName} or no signed checksums, so it cannot be installed from here. Download it from {result.Release.PageUri}");
                return 1;
            }

            var location = new InstallLocation { Folder = install.Folder, Executable = install.Executable };
            var installer = new UpdateInstaller(http, result.Release, location, current, new ConsoleUpdateProgress(output.Progress), null) { TrustedKey = trustedKey };
            try
            {
                await installer.RunAsync();
            }
            catch(UpdateException ex)
            {
                Console.Error.WriteLine($"ERROR: {ex.Message}");
                return 1;
            }

            output.Text.WriteLine($"Updated sharpfactory {current} to {latest} ({install.PackageName}).");
            WriteJson(output, current, latest, install, true, true);
            return 0;
        }
    }

    /// <summary>
    /// Deletes what an update left next to the program ("*.sf-old", the download folder) once the program it replaced
    /// is no longer running: on the first run after an update. Only looks when this program's own "*.sf-old" is there.
    /// </summary>
    public static void CleanUpAfterUpdate(string processPath)
    {
        if(string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath + UpdateInstaller.OldSuffix))
            return;

        UpdateInstaller.TryCleanUp(Path.GetDirectoryName(processPath));
    }

    /// <summary>
    /// False for a self-contained publish (the full download), true for any other build (the light download).
    /// </summary>
    public static bool IsLightBuild()
    {
        foreach(var attribute in typeof(SelfUpdate).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if(string.Equals(attribute.Key, "SelfContained", StringComparison.Ordinal))
                return !string.Equals(attribute.Value, "true", StringComparison.OrdinalIgnoreCase);
        }

        return true;
    }

    /// <summary>
    /// This build's four-part version.
    /// </summary>
    public static Version CurrentVersion()
    {
        var version = typeof(SelfUpdate).Assembly.GetName().Version;
        return new Version(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0));
    }

    private static void WriteJson(Output output, Version current, Version latest, CliInstall install, bool available, bool updated)
    {
        if(output.Json == null)
            return;

        var writer = output.Json.Writer;
        writer.WriteString("current", current.ToString());
        writer.WriteString("latest", latest.ToString());
        writer.WriteString("package", install.PackageName);
        writer.WriteBoolean("light", install.IsLight);
        writer.WriteBoolean("updateAvailable", available);
        writer.WriteBoolean("updated", updated);
        output.End();
    }
}

/// <summary>
/// Where a release copy of the command line is and which download replaces it.
/// </summary>
internal sealed class CliInstall
{
    public const string ProgramName = "sharpfactory";
    private const string _appName = "TheSharpFactory";

    public string Folder { get; set; }
    public string Executable { get; set; }

    /// <summary>
    /// The release download that replaces this copy: sharpfactory-cli-light-&lt;os&gt; for a light copy,
    /// sharpfactory-cli-&lt;os&gt; for a full one (.zip on Windows, .tar.gz on Linux and macOS).
    /// </summary>
    public string PackageName { get; set; }

    public bool IsLight { get; set; }

    /// <summary>
    /// Why this copy cannot update itself, or null.
    /// </summary>
    public string Problem { get; set; }

    /// <summary>
    /// The program's file name on this system: sharpfactory.exe on Windows, sharpfactory elsewhere.
    /// </summary>
    public static string ProgramFileName
    {
        get
        {
            return OperatingSystem.IsWindows() ? ProgramName + ".exe" : ProgramName;
        }
    }

    /// <summary>
    /// A release copy is the program on its own: not run through dotnet, not a build from the source (sharpfactory.dll
    /// next to it), and not the copy in the app's download, which the app's own update replaces together with the app.
    /// </summary>
    public static CliInstall Find(string processPath, string runtimeIdentifier, bool isLight)
    {
        if(string.IsNullOrWhiteSpace(processPath))
            return new CliInstall { Problem = "The command line could not find where it runs from." };

        var folder = Path.GetDirectoryName(processPath);
        if(!string.Equals(Path.GetFileName(processPath), ProgramFileName, StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(folder, ProgramName + ".dll")))
            return new CliInstall { Problem = "This copy of the command line is not a release download, so it cannot update itself." };

        var appFile = OperatingSystem.IsWindows() ? _appName + ".exe" : _appName;
        if(File.Exists(Path.Combine(folder, appFile)))
            return new CliInstall { Problem = "This command line came with the app: the app's update replaces both (Check for updates in the app)." };

        var packageName = GetPackageName(runtimeIdentifier, isLight);
        if(packageName == null)
            return new CliInstall { Problem = $"There is no download of the command line for {runtimeIdentifier}." };

        return new CliInstall { Folder = folder, Executable = processPath, PackageName = packageName, IsLight = isLight };
    }

    /// <summary>
    /// The release name of this OS and processor ("win-x64", "linux-x64", "osx-arm64", ...), from the OS and the
    /// process's architecture. Not RuntimeInformation.RuntimeIdentifier: a light copy runs on the .NET installed on the
    /// computer, and a .NET built by a Linux distribution names itself after it ("ubuntu.24.04-x64").
    /// </summary>
    public static string CurrentRuntime()
    {
        var os = "other";
        if(OperatingSystem.IsWindows())
            os = "win";
        else if(OperatingSystem.IsMacOS())
            os = "osx";
        else if(OperatingSystem.IsLinux())
            os = "linux";

        var architecture = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        return os + "-" + architecture;
    }

    /// <summary>
    /// The name release.yml gives the command line's download for an OS and processor, or null when there is none.
    /// </summary>
    public static string GetPackageName(string runtimeIdentifier, bool isLight)
    {
        var prefix = isLight ? "sharpfactory-cli-light-" : "sharpfactory-cli-";
        switch(runtimeIdentifier)
        {
            case "win-x64":
            case "win-arm64":
                return prefix + runtimeIdentifier + ".zip";
            case "linux-x64":
            case "osx-x64":
            case "osx-arm64":
                return prefix + runtimeIdentifier + ".tar.gz";
            default:
                return null;
        }
    }
}

/// <summary>
/// The download's progress as lines: every tenth percent, then the swap. Written right away (Progress&lt;T&gt; would
/// post the reports to other threads, out of order).
/// </summary>
internal sealed class ConsoleUpdateProgress : IProgress<UpdateProgress>
{
    private readonly TextWriter _writer;
    private int _lastTenth = -1;

    public ConsoleUpdateProgress(TextWriter writer)
    {
        _writer = writer;
    }

    public void Report(UpdateProgress value)
    {
        if(value.Stage == UpdateStage.Replacing)
        {
            _writer.WriteLine("Replacing the files");
            return;
        }

        if(value.Percent < 0)
        {
            if(_lastTenth == -1)
                _writer.WriteLine("Downloading");

            _lastTenth = 0;
            return;
        }

        var tenth = value.Percent / 10;
        if(tenth == _lastTenth)
            return;

        _lastTenth = tenth;
        _writer.WriteLine($"Downloading {tenth * 10}%");
    }
}
