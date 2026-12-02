namespace YoNoid.RomTools.Tests;

/// <summary>Finds the user's own ROM (git-ignored) so ROM-dependent tests can run, or report that it is missing.</summary>
public static class RomFixture
{
    public const string RelativePath = "Mesen/Yo! Noid (USA).nes";

    public static string? FindRomPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, RelativePath);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    /// <summary>The ROM's path, or the test is reported as skipped (never as passed) when it is missing.</summary>
    public static string RequireRomPath()
    {
        string? path = FindRomPath();
        Skip.If(path == null, $"{RelativePath} is missing");
        return path!;
    }
}
