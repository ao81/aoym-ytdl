using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AoymYtdl;

internal enum MediaFormat { Mp4, Mp3 }

internal readonly record struct DownloadRequest(Uri Url, string Folder, MediaFormat Format, int Height, int Bitrate)
{
    internal static Uri? ParseVideoUrl(string input)
    {
        if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out var url)
            || url.Scheme is not ("http" or "https") || !url.IsDefaultPort || url.UserInfo.Length != 0)
            return null;

        var path = url.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? id = null;
        if (url.Host == "youtu.be" && path.Length == 1)
        {
            id = path[0];
        }
        else if (url.Host is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "music.youtube.com")
        {
            if (path is ["watch"])
            {
                foreach (var parameter in url.Query.TrimStart('?').Split('&'))
                {
                    if (!parameter.StartsWith("v=", StringComparison.Ordinal))
                        continue;
                    id = Uri.UnescapeDataString(parameter[2..]);
                    break;
                }
            }
            else if (path is [("shorts" or "live" or "embed" or "v"), var videoId])
            {
                id = videoId;
            }
        }

        return id is not null && Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{11}\z", RegexOptions.CultureInvariant)
            ? new Uri($"https://www.youtube.com/watch?v={id}")
            : null;
    }
}

internal readonly record struct DownloadUpdate(string? Message = null, int? Percent = null, string? Log = null);

internal static class Downloader
{
    private const string ProgressPrefix = "aoym-progress:";
    private const string ProcessingMarker = "aoym-processing";
    private const string OutputPrefix = "aoym-output:";

    internal static async Task<string> DownloadAsync(DownloadRequest request, ToolPaths tools,
        IProgress<DownloadUpdate> updates, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var destination = Path.GetFullPath(request.Folder);
        var work = Directory.CreateDirectory(Path.Combine(destination, $".aoym-ytdl-{Guid.NewGuid():N}"));
        try
        {
            string? outputFile = null;
            await RunAsync(tools.YtDlp, BuildArguments(request, tools, work.FullName), line =>
            {
                if (line.StartsWith(OutputPrefix, StringComparison.Ordinal))
                {
                    try
                    {
                        outputFile = JsonSerializer.Deserialize<string>(line[OutputPrefix.Length..]);
                    }
                    catch (JsonException)
                    {
                        updates.Report(new DownloadUpdate(Log: "保存されたファイルのパスを読み取れませんでした。"));
                    }
                }
                else if (line.StartsWith(ProgressPrefix, StringComparison.Ordinal))
                {
                    var value = line[ProgressPrefix.Length..].Trim().TrimEnd('%');
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent)
                        && double.IsFinite(percent))
                        updates.Report(new DownloadUpdate("ダウンロード中", (int)Math.Clamp(percent, 0, 100)));
                }
                else if (line == ProcessingMarker)
                {
                    updates.Report(new DownloadUpdate("結合・変換中"));
                }
                else
                {
                    updates.Report(new DownloadUpdate(Log: line));
                }
            }, cancellationToken).ConfigureAwait(false);

            var extension = request.Format == MediaFormat.Mp3 ? ".mp3" : ".mp4";
            var outputPath = outputFile is null ? "" : Path.GetFullPath(outputFile, work.FullName);
            if (!string.Equals(Path.GetDirectoryName(outputPath), work.FullName, StringComparison.OrdinalIgnoreCase)
                || !Path.GetExtension(outputPath).Equals(extension, StringComparison.OrdinalIgnoreCase)
                || !File.Exists(outputPath))
                throw new IOException($"作成された {extension} ファイルが見つかりませんでした。");

            var stagingFile = outputPath;
            if (request.Format == MediaFormat.Mp4 && request.Bitrate > 0)
            {
                updates.Report(new DownloadUpdate("AAC 音声に変換中"));
                var bitrate = request.Bitrate.ToString(CultureInfo.InvariantCulture) + "k";
                stagingFile = Path.Combine(work.FullName, "converted.mp4");
                await RunAsync(tools.Ffmpeg,
                    ["-hide_banner", "-nostdin", "-loglevel", "error", "-i", outputPath,
                        "-map", "0:v:0", "-map", "0:a:0", "-c:v", "copy", "-c:a", "aac", "-b:a", bitrate,
                        "-movflags", "+faststart", "-n", stagingFile],
                    line => updates.Report(new DownloadUpdate(Log: line)), cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return MoveWithoutOverwrite(stagingFile, destination, Path.GetFileName(outputPath));
        }
        finally
        {
            try
            {
                work.Delete(recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                updates.Report(new DownloadUpdate(Log: $"一時ファイルを削除できませんでした。{e.Message}"));
            }
        }
    }

    internal static List<string> BuildArguments(DownloadRequest request, ToolPaths tools, string workFolder)
    {
        var arguments = new List<string>
        {
            "--ignore-config", "--no-plugin-dirs", "--no-playlist", "--no-colors", "--encoding", "utf-8",
            "--ffmpeg-location", Path.GetDirectoryName(tools.Ffmpeg)!, "--js-runtimes", $"deno:{tools.Deno}",
            "--socket-timeout", "20", "--retries", "3", "--fragment-retries", "3",
            "--newline", "--progress", "--progress-delta", "0.25",
            "--progress-template", $"download:{ProgressPrefix}%(progress._percent_str)s",
            "--progress-template", $"postprocess:{ProcessingMarker}",
            "--print", $"after_move:{OutputPrefix}%(filepath)j",
            "--windows-filenames", "--paths", workFolder, "--output", "%(title).120B [%(id)s].%(ext)s"
        };

        if (request.Format == MediaFormat.Mp3)
        {
            arguments.AddRange(["--format", "bestaudio/best", "--extract-audio", "--audio-format", "mp3",
                "--audio-quality", request.Bitrate.ToString(CultureInfo.InvariantCulture) + "K"]);
        }
        else
        {
            var cap = request.Height > 0 ? FormattableString.Invariant($"[height<={request.Height}]") : "";
            arguments.AddRange(["--format", $"bv*{cap}+ba/b{cap}", "--format-sort", "res,fps,vcodec:h264,acodec:aac",
                "--merge-output-format", "mp4", "--remux-video", "mp4"]);
        }

        arguments.AddRange(["--", request.Url.AbsoluteUri]);
        return arguments;
    }

    private static async Task RunAsync(string executable, IEnumerable<string> arguments,
        Action<string> output, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            }
        };
        foreach (var argument in arguments)
            process.StartInfo.ArgumentList.Add(argument);

        void ReadLine(object sender, DataReceivedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                output(e.Data);
        }

        process.OutputDataReceived += ReadLine;
        process.ErrorDataReceived += ReadLine;
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
            }
            await process.WaitForExitAsync().ConfigureAwait(false);
            throw;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
            throw new IOException($"{Path.GetFileName(executable)} が終了コード {process.ExitCode} を返しました。動作ログを確認してください。");
    }

    private static string MoveWithoutOverwrite(string stagingFile, string folder, string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var suffix = 1; ; suffix++)
        {
            var target = Path.Combine(folder, suffix == 1 ? fileName : $"{name} ({suffix}){extension}");
            try
            {
                File.Move(stagingFile, target);
                return target;
            }
            catch (IOException) when (File.Exists(target) || Directory.Exists(target))
            {
            }
        }
    }
}
