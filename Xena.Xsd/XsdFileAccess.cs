// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The file-access rule of a compile (go-xslt's <code>fsaccess.Guard</code>):
/// every schema document the validator reads on its own - the targets of
/// <code>xs:include</code>, <code>xs:import</code>, <code>xs:redefine</code>,
/// <code>xs:override</code> and of an instance's
/// <code>xsi:schemaLocation</code> hints - goes through
/// .readFile(Path). The network is never used: a location with a URI
/// scheme other than <code>file:</code> is unavailable, exactly like a missing
/// file. The schema documents handed to the compiler are trusted and not
/// checked.
/// 
/// .LOCAL_FILES reads any local file; .confinedTo(Path...)
/// reads only files below the given directories (symbolic links resolved before
/// the check).
/// </summary>
public sealed class XsdFileAccess
{
    /// <summary>Any local file may be read; never the network.</summary>
    public static readonly XsdFileAccess LocalFiles = new XsdFileAccess(null);
    /// <summary>Nothing may be read: only the schema documents handed to the compiler count.</summary>
    public static readonly XsdFileAccess None = new XsdFileAccess(new());

    private static readonly System.Text.RegularExpressions.Regex Scheme = new("^([A-Za-z][A-Za-z0-9+.-]*):", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The allowed directories as real paths; <code>null</code> for any.</summary>
    private readonly List<string>? allowedDirs;

    private XsdFileAccess(List<string>? allowedDirs)
    {
        this.allowedDirs = allowedDirs;
    }

    /// <summary>Create a file access confined to the given directories.</summary>
    public static XsdFileAccess ConfinedTo(params string[] dirs)
    {
        var real = new List<string>();
        foreach (var dir in dirs)
        {
            var r = RealPath(dir, true);
            // Not existing: allows nothing
            if (r != null)
                real.Add(r);
        }
        return new XsdFileAccess(real);
    }

    /// <summary>
    /// The real path of an existing file or directory (Java's <code>Path.toRealPath</code>): absolute, with every
    /// symbolic link resolved; <c>null</c> if it does not exist.
    /// </summary>
    internal static string? RealPath(string path, bool directory)
    {
        try
        {
            var full = Path.GetFullPath(path);
            if (directory ? !Directory.Exists(full) : !File.Exists(full))
                return null;
            var root = Path.GetPathRoot(full) ?? "";
            var current = root;
            // The components still to walk; a link's target is walked again, each of its components resolved too
            var pending = new Stack<string>();
            PushComponents(pending, full[root.Length..]);
            var hops = 0;
            while (pending.Count != 0)
            {
                var part = pending.Pop();
                if (part == ".")
                    continue;
                if (part == "..")
                {
                    current = Path.GetDirectoryName(current) ?? root;
                    continue;
                }
                var next = Path.Combine(current, part);
                FileSystemInfo info = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
                if (info.LinkTarget == null)
                {
                    current = next;
                    continue;
                }
                if (++hops > 40)
                    return null;
                var target = info.LinkTarget;
                if (Path.IsPathRooted(target))
                {
                    current = Path.GetPathRoot(target) ?? root;
                    target = target[current.Length..];
                }
                PushComponents(pending, target);
            }
            return current;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static void PushComponents(Stack<string> pending, string path)
    {
        var parts = path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        for (var i = parts.Length - 1; i >= 0; i--)
            pending.Push(parts[i]);
    }

    /// <summary>Check whether the file access is unrestricted.</summary>
    public bool IsUnrestricted => this.allowedDirs == null;

    /// <summary>Check whether a file may be read.</summary>
    public bool IsAllowed(string path)
    {
        if (this.allowedDirs == null)
            return true;
        var real = RealPath(path, false) ?? RealPath(path, true);
        if (real == null)
            return false;
        foreach (var dir in this.allowedDirs)
            if (IsBelow(real, dir))
                return true;
        return false;
    }

    /// <summary>Whether a path is the directory or below it, compared by whole names as Java's <code>Path.startsWith</code>.</summary>
    private static bool IsBelow(string path, string dir)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!path.StartsWith(dir, comparison))
            return false;
        return path.Length == dir.Length || dir.EndsWith(Path.DirectorySeparatorChar) || path[dir.Length] == Path.DirectorySeparatorChar;
    }

    /// <summary>Read a file if it may be read.</summary>
    public byte[]? ReadFile(string path)
    {
        if (!IsAllowed(path) || !File.Exists(path))
            return null;
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Resolve a <code>schemaLocation</code> to a local path.</summary>
    public static string? ResolveLocation(string? baseDir, string location)
    {
        var matcher = Scheme.Match(location);
        // A one-letter scheme is a Windows drive letter
        if (matcher.Success && matcher.Groups[1].Length > 1)
        {
            if (!"file".Equals(matcher.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
                return null;
            try
            {
                return Path.GetFullPath(new Uri(location).LocalPath);
            }
            catch (Exception ex) when (ex is UriFormatException or ArgumentException or NotSupportedException or PathTooLongException)
            {
                return null;
            }
        }
        try
        {
            if (location.IndexOf('\0') >= 0)
                return null;
            if (Path.IsPathFullyQualified(location))
                return Path.GetFullPath(location);
            if (baseDir == null)
                return null;
            return Path.GetFullPath(Path.Combine(baseDir, location));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public override string ToString()
    {
        return this.allowedDirs == null ? "XsdFileAccess[local files]" : "XsdFileAccess[" + string.Join(", ", this.allowedDirs) + "]";
    }
}
