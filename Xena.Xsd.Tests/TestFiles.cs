// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests;

/// <summary>The file helpers the tests use, as java.nio.file has them.</summary>
[TestClass]
public static class TestFiles
{
    /// <summary>Removes the temporary folders of the run.</summary>
    [AssemblyCleanup]
    public static void Cleanup() => TemporaryFolder.DeleteAll();

    extension(string path)
    {
        /// <summary>The path of a name in a folder (Path.resolve).</summary>
        public string Resolve(string other) => System.IO.Path.Combine(path, other);

        /// <summary>Splits at the matches of a Java expression (String.split).</summary>
        public string[] JavaSplit(string regex) => Pattern.Compile(regex).Split(path);

        /// <summary>The file: URI of a path.</summary>
        public Uri ToUri() => new(System.IO.Path.GetFullPath(path));
    }

    /// <summary>Removes a file if it exists.</summary>
    /// <returns>Whether it existed.</returns>
    public static bool DeleteIfExists(string path)
    {
        if (!File.Exists(path))
            return false;
        File.Delete(path);
        return true;
    }

    /// <summary>Makes a new temporary folder.</summary>
    /// <returns>Its path.</returns>
    public static string CreateTempDirectory(string prefix) => Directory.CreateTempSubdirectory(prefix).FullName;
}
