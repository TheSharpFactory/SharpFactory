#region Usings
using SF.App.Services.Updates;
using SF.Tests;
using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
#endregion

namespace SF.Cli.Tests;

/// <summary>
/// sharpfactory self-update against a release served in the process (FakeRelease), signed with a key of the test's.
/// </summary>
public sealed class SelfUpdateTests
{
    private const string _feed = "https://api.test/releases/latest";
    private const string _downloads = "https://downloads.test/v9.0.0.0/";
    private static readonly Version _current = new Version(1, 2, 3, 6);

    [Fact]
    public void EachCopyGetsTheDownloadOfItsOwnKind()
    {
        Assert.Equal("sharpfactory-cli-light-win-x64.zip", CliInstall.GetPackageName("win-x64", true));
        Assert.Equal("sharpfactory-cli-win-arm64.zip", CliInstall.GetPackageName("win-arm64", false));
        Assert.Equal("sharpfactory-cli-light-linux-x64.tar.gz", CliInstall.GetPackageName("linux-x64", true));
        Assert.Equal("sharpfactory-cli-osx-arm64.tar.gz", CliInstall.GetPackageName("osx-arm64", false));
        Assert.Null(CliInstall.GetPackageName("linux-arm64", true));
    }

    [Fact]
    public void TheBuildKnowsItsKindAndThisComputersDownload()
    {
        //the tests run a build that is not self-contained: it installs the light download (release.yml publishes the
        //full one with --self-contained, which sets SelfContained=true in the assembly's metadata)
        Assert.True(SelfUpdate.IsLightBuild());
        Assert.NotNull(CliInstall.GetPackageName(CliInstall.CurrentRuntime(), true));
        Assert.Equal(4, SelfUpdate.CurrentVersion().ToString().Split('.').Length);
    }

    [Fact]
    public void OnlyAReleaseCopyOnItsOwnCanUpdateItself()
    {
        using(var folder = new TestFolder())
        {
            var program = CreateProgram(folder.Combine("cli"), "old");
            var install = CliInstall.Find(program, "win-x64", true);
            Assert.Null(install.Problem);
            Assert.Equal(folder.Combine("cli"), install.Folder);
            Assert.Equal("sharpfactory-cli-light-win-x64.zip", install.PackageName);

            //a build from the source has sharpfactory.dll next to the program
            var built = CreateProgram(folder.Combine("built"), "old");
            File.WriteAllText(Path.Combine(folder.Combine("built"), "sharpfactory.dll"), "");
            Assert.Contains("not a release download", CliInstall.Find(built, "win-x64", true).Problem, StringComparison.Ordinal);

            //run through dotnet, or renamed
            Assert.Contains("not a release download", CliInstall.Find(folder.Combine("cli", "dotnet"), "win-x64", true).Problem, StringComparison.Ordinal);

            //the copy in the app's download: the app updates both
            var withApp = CreateProgram(folder.Combine("app"), "old");
            File.WriteAllText(Path.Combine(folder.Combine("app"), OperatingSystem.IsWindows() ? "TheSharpFactory.exe" : "TheSharpFactory"), "app");
            Assert.Contains("came with the app", CliInstall.Find(withApp, "win-x64", false).Problem, StringComparison.Ordinal);

            Assert.Contains("no download", CliInstall.Find(program, "linux-arm64", true).Problem, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheNewestVersionIsLeftAsItIs()
    {
        using(var folder = new TestFolder())
        {
            var release = new FakeRelease(folder, "v1.2.3.6");
            var program = CreateProgram(folder.Combine("cli"), "old");

            var result = Run(release, CliInstall.Find(program, "win-x64", true), TestKey.PublicKey);

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("sharpfactory 1.2.3.6 is the newest version.", result.Output, StringComparison.Ordinal);
            Assert.Equal("old", File.ReadAllText(program));
        }
    }

    [Fact]
    public void CheckSaysANewerVersionIsOutAndInstallsNothing()
    {
        using(var folder = new TestFolder())
        {
            var release = new FakeRelease(folder, "v9.0.0.0");
            release.AddPackage("sharpfactory-cli-light-win-x64.zip", "new light");
            var program = CreateProgram(folder.Combine("cli"), "old");

            var result = Run(release, CliInstall.Find(program, "win-x64", true), TestKey.PublicKey, "--check", "--json");

            Assert.Equal(1, result.ExitCode);
            using(var json = JsonDocument.Parse(result.Output))
            {
                Assert.Equal("1.2.3.6", json.RootElement.GetProperty("current").GetString());
                Assert.Equal("9.0.0.0", json.RootElement.GetProperty("latest").GetString());
                Assert.Equal("sharpfactory-cli-light-win-x64.zip", json.RootElement.GetProperty("package").GetString());
                Assert.True(json.RootElement.GetProperty("light").GetBoolean());
                Assert.True(json.RootElement.GetProperty("updateAvailable").GetBoolean());
                Assert.False(json.RootElement.GetProperty("updated").GetBoolean());
            }

            Assert.Equal("old", File.ReadAllText(program));
            Assert.DoesNotContain(_downloads + "sharpfactory-cli-light-win-x64.zip", release.Requests);
        }
    }

    [Theory]
    [InlineData(true, "win-x64", "new light")]
    [InlineData(false, "win-x64", "new full")]
    [InlineData(true, "linux-x64", "new light")]
    [InlineData(false, "osx-arm64", "new full")]
    public void ALightCopyInstallsTheLightDownloadAndAFullCopyTheFullOne(bool isLight, string runtime, string expected)
    {
        using(var folder = new TestFolder())
        {
            var release = new FakeRelease(folder, "v9.0.0.0");
            release.AddPackage(CliInstall.GetPackageName(runtime, true), "new light");
            release.AddPackage(CliInstall.GetPackageName(runtime, false), "new full");
            var program = CreateProgram(folder.Combine("cli"), "old");
            File.WriteAllText(Path.Combine(folder.Combine("cli"), "notes.txt"), "mine");

            var result = Run(release, CliInstall.Find(program, runtime, isLight), TestKey.PublicKey);

            Assert.True(result.ExitCode == 0, result.Error);
            Assert.Contains($"Updated sharpfactory 1.2.3.6 to 9.0.0.0 ({CliInstall.GetPackageName(runtime, isLight)}).", result.Output, StringComparison.Ordinal);
            Assert.Equal(expected, File.ReadAllText(program));
            Assert.Equal("new license", File.ReadAllText(Path.Combine(folder.Combine("cli"), "LICENSE")));
            Assert.Equal("mine", File.ReadAllText(Path.Combine(folder.Combine("cli"), "notes.txt")));
            //the replaced program waits for the next run to be deleted
            Assert.True(File.Exists(program + UpdateInstaller.OldSuffix));
        }
    }

    [Fact]
    public void ADownloadNotSignedWithTheReleaseKeyInstallsNothing()
    {
        using(var folder = new TestFolder())
        {
            var release = new FakeRelease(folder, "v9.0.0.0");
            release.AddPackage("sharpfactory-cli-light-win-x64.zip", "new light");
            var program = CreateProgram(folder.Combine("cli"), "old");

            using(var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                var result = Run(release, CliInstall.Find(program, "win-x64", true), otherKey.ExportSubjectPublicKeyInfoPem());

                Assert.Equal(1, result.ExitCode);
                Assert.Contains("not signed by The Sharp Factory", result.Error, StringComparison.Ordinal);
            }

            Assert.Equal("old", File.ReadAllText(program));
            Assert.False(File.Exists(program + UpdateInstaller.OldSuffix));
        }
    }

    [Fact]
    public void AReleaseWithoutThisCopysDownloadSaysWhereToGetIt()
    {
        using(var folder = new TestFolder())
        {
            var release = new FakeRelease(folder, "v9.0.0.0");
            release.AddPackage("sharpfactory-cli-win-x64.zip", "new full");
            var program = CreateProgram(folder.Combine("cli"), "old");

            var result = Run(release, CliInstall.Find(program, "win-x64", true), TestKey.PublicKey);

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("has no sharpfactory-cli-light-win-x64.zip", result.Error, StringComparison.Ordinal);
            Assert.Equal("old", File.ReadAllText(program));
        }
    }

    [Fact]
    public void ACopyThatCannotUpdateItselfSaysWhyAndAsksNothing()
    {
        using(var folder = new TestFolder())
        {
            var release = new FakeRelease(folder, "v9.0.0.0");
            var result = Run(release, new CliInstall { Problem = "This copy of the command line is not a release download, so it cannot update itself." }, TestKey.PublicKey);

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("not a release download", result.Error, StringComparison.Ordinal);
            Assert.Empty(release.Requests);
        }
    }

    [Fact]
    public void TheFirstRunAfterAnUpdateDeletesWhatItLeft()
    {
        using(var folder = new TestFolder())
        {
            var program = CreateProgram(folder.Combine("cli"), "new");
            File.WriteAllText(program + UpdateInstaller.OldSuffix, "old");
            File.WriteAllText(Path.Combine(folder.Combine("cli"), "LICENSE" + UpdateInstaller.OldSuffix), "old license");
            File.WriteAllText(Path.Combine(folder.Combine("cli"), "notes.txt"), "mine");

            SelfUpdate.CleanUpAfterUpdate(program);

            Assert.False(File.Exists(program + UpdateInstaller.OldSuffix));
            Assert.False(File.Exists(Path.Combine(folder.Combine("cli"), "LICENSE" + UpdateInstaller.OldSuffix)));
            Assert.Equal("new", File.ReadAllText(program));
            Assert.Equal("mine", File.ReadAllText(Path.Combine(folder.Combine("cli"), "notes.txt")));
        }
    }

    [Fact]
    public void TheReleaseKeyIsBuiltIntoTheCommandLine()
    {
        var key = UpdateSignature.ReleaseKey;
        Assert.Contains("BEGIN PUBLIC KEY", key, StringComparison.Ordinal);
        Assert.Equal(File.ReadAllText(FindAppPackagingKey()).Replace("\r\n", "\n", StringComparison.Ordinal), key.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    private static string FindAppPackagingKey()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while(folder != null && !File.Exists(Path.Combine(folder.FullName, "SF.slnx")))
            folder = folder.Parent;

        Assert.NotNull(folder);
        return Path.Combine(folder.FullName, "App", "SF.App", "Packaging", "update-signing-key.pem");
    }

    private static string CreateProgram(string folder, string content)
    {
        Directory.CreateDirectory(folder);
        var program = Path.Combine(folder, CliInstall.ProgramFileName);
        File.WriteAllText(program, content);
        File.WriteAllText(Path.Combine(folder, "LICENSE"), "old license");
        return program;
    }

    private static CliResult Run(FakeRelease release, CliInstall install, string trustedKey, params string[] options)
    {
        var args = new List<string> { "self-update" };
        args.AddRange(options);
        var parsed = CommandArgs.Parse(args.ToArray(), 0, 0, new[] { "--check", Output.JsonFlag }, Array.Empty<string>());
        var previousOut = Console.Out;
        var previousError = Console.Error;
        var output = new StringWriter();
        var error = new StringWriter();
        try
        {
            Console.SetOut(output);
            Console.SetError(error);
            using(var http = new HttpClient(release))
            {
                var exitCode = SelfUpdate.RunAsync(parsed, http, new Uri(_feed), trustedKey, install, _current).GetAwaiter().GetResult();
                return new CliResult { ExitCode = exitCode, Output = output.ToString(), Error = error.ToString() };
            }
        }
        finally
        {
            Console.SetOut(previousOut);
            Console.SetError(previousError);
        }
    }

    /// <summary>
    /// A GitHub release served in the process: the latest-release JSON at the feed, and the packages, SHA256SUMS.txt and
    /// its signature (by the test key) at their download addresses.
    /// </summary>
    private sealed class FakeRelease : HttpMessageHandler
    {
        private readonly TestFolder _folder;
        private readonly string _tag;
        private readonly Dictionary<string, byte[]> _files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private readonly List<string> _assets = new List<string>();
        private readonly StringBuilder _checksums = new StringBuilder();

        public FakeRelease(TestFolder folder, string tag)
        {
            _folder = folder;
            _tag = tag;
            Publish();
        }

        public List<string> Requests { get; } = new List<string>();

        /// <summary>
        /// A package with the program (its text <paramref name="programText"/>) and a LICENSE.
        /// </summary>
        public void AddPackage(string name, string programText)
        {
            var source = _folder.Combine("package-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, CliInstall.ProgramFileName), programText);
            File.WriteAllText(Path.Combine(source, "LICENSE"), "new license");

            var package = source + ".package";
            if(name.EndsWith(".tar.gz", StringComparison.Ordinal))
            {
                using(var file = File.Create(package))
                {
                    using(var gzip = new GZipStream(file, CompressionLevel.Fastest))
                    {
                        TarFile.CreateFromDirectory(source, gzip, false);
                    }
                }
            }
            else
            {
                ZipFile.CreateFromDirectory(source, package);
            }

            var bytes = File.ReadAllBytes(package);
            _files[_downloads + name] = bytes;
            _assets.Add(name);
            _checksums.Append($"{Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()}  {name}\n");
            Publish();
        }

        private void Publish()
        {
            var checksums = Encoding.UTF8.GetBytes(_checksums.ToString());
            _files[_downloads + "SHA256SUMS.txt"] = checksums;
            _files[_downloads + "SHA256SUMS.txt.sig"] = TestKey.Sign(checksums);

            var assets = new List<string> { "SHA256SUMS.txt", "SHA256SUMS.txt.sig" };
            assets.AddRange(_assets);
            using(var stream = new MemoryStream())
            {
                using(var writer = new Utf8JsonWriter(stream))
                {
                    writer.WriteStartObject();
                    writer.WriteString("tag_name", _tag);
                    writer.WriteString("html_url", "https://github.test/releases/" + _tag);
                    writer.WriteString("body", "Better things.");
                    writer.WriteStartArray("assets");
                    foreach(var asset in assets)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("name", asset);
                        writer.WriteString("browser_download_url", _downloads + asset);
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }

                _files[_feed] = stream.ToArray();
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri.ToString();
            Requests.Add(uri);
            if(!_files.TryGetValue(uri, out var bytes))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        }
    }

    /// <summary>
    /// The test's signing key, in place of The Sharp Factory's.
    /// </summary>
    private static class TestKey
    {
        private static readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        public static string PublicKey
        {
            get
            {
                return _key.ExportSubjectPublicKeyInfoPem();
            }
        }

        public static byte[] Sign(byte[] data)
        {
            return _key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
    }
}
