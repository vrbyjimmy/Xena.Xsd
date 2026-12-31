// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests;

/// <summary>A folder of a test of its own under the temporary folder (JUnit's TemporaryFolder), removed after the test run.</summary>
public sealed class TemporaryFolder
{
    private static readonly string RunRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xena-xsd-tests-" + Guid.NewGuid().ToString("N"));

    private string? root;

    /// <summary>Gets the folder, made on first use.</summary>
    public string Root => this.root ??= Directory.CreateDirectory(System.IO.Path.Combine(RunRoot, Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>Makes an empty file in the folder.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>Its path.</returns>
    public string NewFile(string name)
    {
        var path = System.IO.Path.Combine(this.Root, name);
        File.WriteAllBytes(path, []);
        return path;
    }

    /// <summary>Makes a folder in the folder.</summary>
    /// <param name="names">The names of the folder and its parents, outermost first.</param>
    /// <returns>Its path.</returns>
    public string NewFolder(params string[] names) => Directory.CreateDirectory(System.IO.Path.Combine([this.Root, .. names])).FullName;

    /// <summary>Removes every folder of the test run.</summary>
    internal static void DeleteAll()
    {
        if (Directory.Exists(RunRoot))
            Directory.Delete(RunRoot, true);
    }
}
