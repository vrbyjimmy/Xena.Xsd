// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Formats.Tar;
using System.IO.Compression;

namespace Xena.Xsd.Tests.Conformance;

/// <summary>
/// The W3C XML Schema test suite (github.com/w3c/xsdtests) at a fixed commit: downloaded once into the cache folder (the variable
/// <c>QT3_CACHE</c>, as the CI sets it, else the local application data), or read from the folder <c>XSDTESTS_DIR</c> names.
/// </summary>
internal static class XsdTestSuite
{
    /// <summary>The commit of the suite the results and the accepted failures are of.</summary>
    public const string Commit = "7bc3365c652a322f3d762021b3879eb92dae7e30";

    private static readonly SemaphoreSlim DownloadLock = new(1, 1);

    /// <summary>Gets the folder of the suite (with its <c>suite.xml</c>), downloading it when it is not there yet.</summary>
    /// <returns>The folder.</returns>
    public static async Task<string> GetDirectoryAsync()
    {
        if (Environment.GetEnvironmentVariable("XSDTESTS_DIR") is { Length: > 0 } own)
            return own;
        var cache = Environment.GetEnvironmentVariable("QT3_CACHE") is { Length: > 0 } value
            ? value
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "xena");
        var dir = Path.Combine(cache, "xsdtests-" + Commit);
        await DownloadLock.WaitAsync();
        try
        {
            if (!File.Exists(Path.Combine(dir, "suite.xml")))
                await DownloadAsync(dir);
        }
        finally
        {
            DownloadLock.Release();
        }
        return dir;
    }

    private static async Task DownloadAsync(string dir)
    {
        var parent = Path.GetDirectoryName(dir)!;
        Directory.CreateDirectory(parent);
        var temp = Path.Combine(parent, "xsdtests-download-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
            using (var response = await client.GetAsync("https://codeload.github.com/w3c/xsdtests/tar.gz/" + Commit, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                await using var gzip = new GZipStream(await response.Content.ReadAsStreamAsync(), CompressionMode.Decompress);
                Directory.CreateDirectory(temp);
                await TarFile.ExtractToDirectoryAsync(gzip, temp, overwriteFiles: false);
            }

            // The archive holds one folder, xsdtests-<commit>
            var root = Directory.GetDirectories(temp).Single();
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
            Directory.Move(root, dir);
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
    }
}
