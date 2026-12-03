using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using AoymYtdl;

Console.OutputEncoding = Encoding.UTF8;

if (args is ["--live", var video, var folder])
{
    Check(ToolPaths.TryFind(out var installed, out var missing), $"Missing tools: {missing}");
    var request = new DownloadRequest(DownloadRequest.ParseVideoUrl(video)!, folder, MediaFormat.Mp4, 360, 128);
    var report = new Reporter(update => Console.WriteLine(update.Log ?? $"{update.Message} {update.Percent}"));
    Check(request.Url is not null, "Test video URL");
    Console.WriteLine(await Downloader.DownloadAsync(request, installed!, report, CancellationToken.None));
    Console.WriteLine(await Downloader.DownloadAsync(request with { Format = MediaFormat.Mp3, Bitrate = 192 },
        installed!, report, CancellationToken.None));
    return 0;
}

if (args.FirstOrDefault() == "--ignore-config")
{
    var workFolder = args[Array.IndexOf(args, "--paths") + 1];
    if (args[^1].EndsWith("AAAAAAAAAAA", StringComparison.Ordinal))
    {
        File.WriteAllText(Path.Combine(workFolder, "incomplete.part"), "partial");
        Console.Error.WriteLine("Expected downloader error.");
        return 1;
    }

    var extension = args.Contains("--extract-audio") ? "mp3" : "mp4";
    var target = Path.Combine(workFolder, $"試験 [BaW_jenozKc].{extension}");
    File.WriteAllText(target, "fixture");
    Console.Error.WriteLine("aoym-progress: 25.0%");
    if (args[^1].EndsWith("BBBBBBBBBBB", StringComparison.Ordinal))
        await Task.Delay(TimeSpan.FromSeconds(30));
    Console.Error.WriteLine("aoym-processing");
    Console.WriteLine($"aoym-output:{JsonSerializer.Serialize(target)}");
    return 0;
}

if (args.FirstOrDefault() == "-hide_banner")
{
    Check(args.Contains("128k") && args.Contains("aac") && args.Contains("copy"), "FFmpeg AAC arguments");
    File.WriteAllText(args[^1], "converted");
    return 0;
}

const string watch = "https://www.youtube.com/watch?v=BaW_jenozKc";
foreach (var input in new[]
{
    watch + "&list=PLsample", "https://youtu.be/BaW_jenozKc?t=10",
    "https://www.youtube.com/shorts/BaW_jenozKc", "https://m.youtube.com/live/BaW_jenozKc"
})
    Check(DownloadRequest.ParseVideoUrl(input)?.AbsoluteUri == watch, input);

foreach (var input in new[]
{
    "", "https://youtube.com.example.net/watch?v=BaW_jenozKc", "https://youtube.com/playlist?list=PLsample",
    "https://youtube.com/watch?v=BaW_jenozKc%0D", "https://person@youtu.be/BaW_jenozKc"
})
    Check(DownloadRequest.ParseVideoUrl(input) is null, $"Rejected URL: {input}");

var exe = Environment.ProcessPath!;
var tools = new ToolPaths(exe, exe, exe);
var temp = Directory.CreateTempSubdirectory("aoym-ytdl-test-");
try
{
    var movie = new DownloadRequest(new Uri(watch), temp.FullName, MediaFormat.Mp4, 720, 128);
    var song = movie with { Format = MediaFormat.Mp3, Bitrate = 192 };
    var updates = new ConcurrentQueue<DownloadUpdate>();
    var report = new Reporter(updates.Enqueue);
    Check(Downloader.BuildArguments(movie, tools, temp.FullName).Contains("bv*[height<=720]+ba/b[height<=720]"),
        "MP4 resolution cap");
    Check(Downloader.BuildArguments(song, tools, temp.FullName).Contains("192K"), "MP3 bitrate");

    var result = await Downloader.DownloadAsync(movie, tools, report, CancellationToken.None);
    Check(Path.GetFileName(result) == "試験 [BaW_jenozKc].mp4" && File.ReadAllText(result) == "converted",
        "MP4 staging and AAC conversion");
    var duplicate = await Downloader.DownloadAsync(movie with { Bitrate = 0 }, tools, report, CancellationToken.None);
    Check(Path.GetFileName(duplicate) == "試験 [BaW_jenozKc] (2).mp4" && File.ReadAllText(result) == "converted",
        "Duplicate output preserved");
    var audio = await Downloader.DownloadAsync(song, tools, report, CancellationToken.None);
    Check(Path.GetExtension(audio) == ".mp3" && File.ReadAllText(audio) == "fixture", "MP3 output");
    Check(updates.Any(update => update.Percent == 25) && updates.Any(update => update.Message == "結合・変換中"),
        "Progress and conversion messages");

    var failed = movie with { Url = new Uri("https://www.youtube.com/watch?v=AAAAAAAAAAA") };
    await ExpectException<IOException>(() => Downloader.DownloadAsync(failed, tools, report, CancellationToken.None));
    Check(updates.Any(update => update.Log == "Expected downloader error."), "Error output");

    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var cancelAfterStart = new Reporter(update =>
    {
        if (update.Percent == 25)
            cancellation.Cancel();
    });
    var slow = movie with { Url = new Uri("https://www.youtube.com/watch?v=BBBBBBBBBBB") };
    await ExpectException<OperationCanceledException>(() => Downloader.DownloadAsync(slow, tools, cancelAfterStart, cancellation.Token));
    Check(!temp.EnumerateDirectories().Any() && temp.EnumerateFiles().Count() == 3, "Temporary output cleanup");
}
finally
{
    temp.Delete(recursive: true);
}

Console.WriteLine("All download tests passed.");
return 0;

static void Check(bool condition, string description)
{
    if (!condition)
        throw new InvalidOperationException(description);
}

static async Task ExpectException<T>(Func<Task> run) where T : Exception
{
    try
    {
        await run();
    }
    catch (T)
    {
        return;
    }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

file sealed class Reporter(Action<DownloadUpdate> report) : IProgress<DownloadUpdate>
{
    public void Report(DownloadUpdate update) => report(update);
}
