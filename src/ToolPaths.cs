namespace AoymYtdl;

internal sealed record ToolPaths(string YtDlp, string Ffmpeg, string Deno)
{
    internal static bool TryFind(out ToolPaths? tools, out string missing)
    {
        var directories = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, "tools"),
            AppContext.BaseDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "WinGet", "Links")
        };

        foreach (var target in new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User,
                     EnvironmentVariableTarget.Machine })
        {
            var path = Environment.GetEnvironmentVariable("PATH", target) ?? "";
            directories.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries
                | StringSplitOptions.TrimEntries));
        }

        var ytDlp = Find("yt-dlp.exe");
        var ffmpeg = Find("ffmpeg.exe", "ffprobe.exe");
        var deno = Find("deno.exe");
        var missingTools = new List<string>();
        if (ytDlp is null)
            missingTools.Add("yt-dlp");
        if (ffmpeg is null)
            missingTools.Add("FFmpeg（ffmpeg / ffprobe）");
        if (deno is null)
            missingTools.Add("Deno");

        missing = string.Join("、", missingTools);
        tools = ytDlp is not null && ffmpeg is not null && deno is not null
            ? new ToolPaths(ytDlp, ffmpeg, deno)
            : null;
        return tools is not null;

        string? Find(string executable, string? companion = null)
        {
            foreach (var entry in directories)
            {
                var directory = Environment.ExpandEnvironmentVariables(entry.Trim('"'));
                if (!Path.IsPathFullyQualified(directory))
                    continue;

                var candidate = Path.Combine(directory, executable);
                if (File.Exists(candidate) && (companion is null || File.Exists(Path.Combine(directory, companion))))
                    return candidate;
            }
            return null;
        }
    }
}
