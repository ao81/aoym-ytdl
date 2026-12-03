using System.ComponentModel;
using System.Diagnostics;

namespace AoymYtdl;

internal sealed class MainForm : Form
{
    private readonly TextBox url = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right, AccessibleName = "YouTube URL" };
    private readonly RadioButton mp4 = new() { Text = "MP&4  動画", AutoSize = true, Checked = true, FlatStyle = FlatStyle.System };
    private readonly RadioButton mp3 = new() { Text = "MP&3  音声", AutoSize = true, FlatStyle = FlatStyle.System };
    private readonly ComboBox resolution = CreateCombo("画質");
    private readonly ComboBox audioQuality = CreateCombo("音質");
    private readonly Label resolutionLabel = RowLabel("画質");
    private readonly TextBox folder = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right, AccessibleName = "保存先" };
    private readonly TextBox log = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
        BackColor = SystemColors.Window, AccessibleName = "動作ログ"
    };
    private readonly Label status = RowLabel("待機中");
    private readonly Label percent = RowLabel("0%");
    private readonly SegmentedProgressBar progressBar = new() { Dock = DockStyle.Fill };
    private readonly Button paste = CreateButton("貼り付け(&P)");
    private readonly Button browse = CreateButton("参照(&B)...");
    private readonly Button openFolder = CreateButton("フォルダーを開く(&O)");
    private readonly Button setup = CreateButton("ツールを導入(&T)");
    private readonly Button start = CreateButton("ダウンロード(&D)");
    private readonly Button cancel = CreateButton("中止(&C)");
    private CancellationTokenSource? job;
    private bool closeAfterJob;
    private int mp4Bitrate;
    private int mp3Bitrate = 192;

    internal MainForm()
    {
        Text = "aoym ytdl";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(600, 476);
        MinimumSize = new Size(566, 459);
        BackColor = SystemColors.Control;
        AcceptButton = start;

        foreach (var height in new[] { 0, 2160, 1440, 1080, 720, 480, 360, 240 })
            resolution.Items.Add(new Quality(height == 0 ? "最高画質" : $"最大 {height}p", height));
        resolution.SelectedIndex = 3;
        UpdateFormat();
        folder.Text = Program.GetDownloadsFolder();
        cancel.Enabled = false;

        Controls.Add(BuildLayout());
        paste.Click += (_, _) =>
        {
            if (Clipboard.ContainsText())
                url.Text = Clipboard.GetText().Trim();
            url.Focus();
            url.SelectAll();
        };
        mp4.CheckedChanged += (_, _) => UpdateFormat();
        audioQuality.SelectionChangeCommitted += (_, _) =>
        {
            var bitrate = ((Quality)audioQuality.SelectedItem!).Value;
            if (mp4.Checked)
                mp4Bitrate = bitrate;
            else
                mp3Bitrate = bitrate;
        };
        browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "保存先を選択" };
            if (Directory.Exists(folder.Text))
                dialog.SelectedPath = folder.Text;
            if (dialog.ShowDialog(this) == DialogResult.OK)
                folder.Text = dialog.SelectedPath;
        };
        openFolder.Click += (_, _) =>
        {
            if (Directory.Exists(folder.Text.Trim()))
                OpenWithWindows(Path.GetFullPath(folder.Text.Trim()));
            else
                ShowInputError("フォルダーが見つかりません。保存先を確認してください。", "保存先を確認", folder);
        };
        setup.Click += (_, _) =>
        {
            var script = Path.Combine(AppContext.BaseDirectory, "setup-tools.cmd");
            OpenWithWindows(File.Exists(script) ? script : "https://github.com/ao81/aoym-ytdl#初回セットアップ");
        };
        start.Click += async (_, _) => await StartDownloadAsync();
        cancel.Click += (_, _) => CancelDownload();
        FormClosing += (_, e) =>
        {
            if (job is null)
                return;
            e.Cancel = true;
            closeAfterJob = true;
            CancelDownload();
        };
        Shown += (_, _) => url.Focus();
    }

    private Control BuildLayout()
    {
        var layout = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 6, Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 10)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var height in new[] { 62, 99, 63 })
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));

        var urlRow = Grid(2, 1);
        urlRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        urlRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        urlRow.Controls.Add(url);
        urlRow.Controls.Add(paste);
        layout.Controls.Add(Group("YouTube URL", urlRow), 0, 0);

        var choices = Grid(4, 2);
        choices.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        choices.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        choices.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 49));
        choices.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        choices.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 55));
        choices.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var radios = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
        mp4.Margin = new Padding(3, 4, 20, 0);
        mp3.Margin = new Padding(0, 4, 0, 0);
        radios.Controls.AddRange([mp4, mp3]);
        choices.Controls.Add(RowLabel("形式"), 0, 0);
        choices.Controls.Add(radios, 1, 0);
        choices.SetColumnSpan(radios, 3);
        choices.Controls.Add(resolutionLabel, 0, 1);
        choices.Controls.Add(resolution, 1, 1);
        choices.Controls.Add(RowLabel("音質"), 2, 1);
        choices.Controls.Add(audioQuality, 3, 1);
        layout.Controls.Add(Group("出力設定", choices), 0, 1);

        var folderRow = Grid(3, 1);
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135));
        folderRow.Controls.Add(folder);
        folderRow.Controls.Add(browse);
        folderRow.Controls.Add(openFolder);
        layout.Controls.Add(Group("保存先", folderRow), 0, 2);
        layout.Controls.Add(Group("動作ログ", log), 0, 3);

        var buttons = Grid(4, 1);
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 123));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 79));
        setup.Margin = new Padding(0, 5, 4, 6);
        start.Margin = new Padding(3, 5, 3, 6);
        cancel.Margin = new Padding(3, 5, 0, 6);
        buttons.Controls.Add(setup, 0, 0);
        buttons.Controls.Add(start, 2, 0);
        buttons.Controls.Add(cancel, 3, 0);
        layout.Controls.Add(buttons, 0, 4);

        var statusRow = Grid(3, 1);
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 164));
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56));
        status.Margin = Padding.Empty;
        status.Padding = new Padding(5, 0, 0, 0);
        status.BorderStyle = BorderStyle.Fixed3D;
        percent.Margin = Padding.Empty;
        percent.TextAlign = ContentAlignment.MiddleCenter;
        percent.BorderStyle = BorderStyle.Fixed3D;
        progressBar.Margin = new Padding(4, 0, 4, 0);
        statusRow.Controls.Add(status);
        statusRow.Controls.Add(progressBar);
        statusRow.Controls.Add(percent);
        layout.Controls.Add(statusRow, 0, 5);
        return layout;
    }

    private async Task StartDownloadAsync()
    {
        if (job is not null)
            return;

        var videoUrl = DownloadRequest.ParseVideoUrl(url.Text);
        if (videoUrl is null)
        {
            ShowInputError("YouTube の動画、Shorts、または配信アーカイブの URL を入力してください。", "URL を確認", url);
            return;
        }

        var destination = folder.Text.Trim();
        if (!Path.IsPathFullyQualified(destination))
        {
            ShowInputError("保存先のフォルダーを選択してください。", "保存先を確認", folder);
            return;
        }

        log.Clear();
        if (!ToolPaths.TryFind(out var tools, out var missing) || tools is null)
        {
            status.Text = "ツールの準備が必要";
            AppendLog($"見つからないツール{Environment.NewLine}{missing}");
            AppendLog("「ツールを導入」を開き、セットアップ完了後にもう一度ダウンロードしてください。");
            setup.Focus();
            return;
        }

        var format = mp4.Checked ? MediaFormat.Mp4 : MediaFormat.Mp3;
        var request = new DownloadRequest(videoUrl, destination, format, ((Quality)resolution.SelectedItem!).Value,
            ((Quality)audioQuality.SelectedItem!).Value);
        using var source = new CancellationTokenSource();
        job = source;
        SetBusy(true);
        SetPercent(0);
        status.Text = "動画情報を取得中";
        var settings = mp4.Checked ? $"MP4 / {resolution.Text} / {audioQuality.Text}" : $"MP3 / {audioQuality.Text}";
        AppendLog(settings);

        var updates = new Progress<DownloadUpdate>(update =>
        {
            if (job != source)
                return;
            if (update.Log is not null)
                AppendLog(update.Log);
            if (source.IsCancellationRequested)
                return;
            if (update.Message is not null)
                status.Text = update.Message;
            if (update.Percent is int value)
                SetPercent(value);
            else if (update.Message is not null)
                percent.Text = "…";
        });

        try
        {
            var savedFile = await Downloader.DownloadAsync(request, tools, updates, source.Token);
            status.Text = "保存完了";
            SetPercent(100);
            AppendLog($"保存しました{Environment.NewLine}{savedFile}");
        }
        catch (OperationCanceledException)
        {
            status.Text = "中止しました";
            SetPercent(0);
            AppendLog("ダウンロードを中止しました。");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or ArgumentException)
        {
            status.Text = "エラー";
            SetPercent(0);
            AppendLog(e.Message);
        }
        finally
        {
            job = null;
            SetBusy(false);
            if (closeAfterJob)
                Close();
        }
    }

    private void CancelDownload()
    {
        if (job is null)
            return;
        status.Text = "中止処理中";
        cancel.Enabled = false;
        job.Cancel();
    }

    private void UpdateFormat()
    {
        resolution.Enabled = resolutionLabel.Enabled = mp4.Checked;
        audioQuality.Items.Clear();
        if (mp4.Checked)
            audioQuality.Items.Add(new Quality("元の音声", 0));
        foreach (var bitrate in new[] { 320, 256, 192, 128, 96 })
            audioQuality.Items.Add(new Quality($"{bitrate} kbps", bitrate));
        var selectedBitrate = mp4.Checked ? mp4Bitrate : mp3Bitrate;
        audioQuality.SelectedItem = audioQuality.Items.Cast<Quality>().First(quality => quality.Value == selectedBitrate);
    }

    private void SetBusy(bool busy)
    {
        url.ReadOnly = folder.ReadOnly = busy;
        paste.Enabled = browse.Enabled = openFolder.Enabled = mp4.Enabled = mp3.Enabled = audioQuality.Enabled
            = setup.Enabled = start.Enabled = !busy;
        resolution.Enabled = !busy && mp4.Checked;
        cancel.Enabled = busy;
    }

    private void SetPercent(int value)
    {
        progressBar.Value = value;
        percent.Text = $"{value}%";
    }

    private void AppendLog(string message)
    {
        log.AppendText(message + Environment.NewLine);
        if (log.TextLength <= 20_000)
            return;
        log.Select(0, log.TextLength - 16_000);
        log.SelectedText = "";
        log.Select(log.TextLength, 0);
        log.ScrollToCaret();
    }

    private void ShowInputError(string message, string statusText, Control field)
    {
        status.Text = statusText;
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        field.Focus();
    }

    private void OpenWithWindows(string target)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception e) when (e is Win32Exception or IOException)
        {
            AppendLog(e.Message);
        }
    }

    private static GroupBox Group(string text, Control content)
    {
        var group = new GroupBox
        {
            Text = text, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 5),
            Padding = new Padding(8, 5, 8, 7)
        };
        group.Controls.Add(content);
        return group;
    }

    private static TableLayoutPanel Grid(int columns, int rows) =>
        new() { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill, Margin = Padding.Empty };

    private static Button CreateButton(string text) =>
        new() { Text = text, Dock = DockStyle.Fill, FlatStyle = FlatStyle.System };

    private static ComboBox CreateCombo(string name) =>
        new() { Anchor = AnchorStyles.Left | AnchorStyles.Right, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = name };

    private static Label RowLabel(string text) =>
        new() { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };

    private sealed record Quality(string Label, int Value)
    {
        public override string ToString() => Label;
    }
}

internal sealed class SegmentedProgressBar : Control
{
    private int value;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int Value
    {
        get => value;
        set
        {
            this.value = value;
            Invalidate();
        }
    }

    internal SegmentedProgressBar()
    {
        DoubleBuffered = true;
        AccessibleName = "ダウンロード進捗";
        AccessibleRole = AccessibleRole.ProgressBar;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        ControlPaint.DrawBorder3D(e.Graphics, ClientRectangle, Border3DStyle.Sunken);
        var inset = Math.Max(3, LogicalToDeviceUnits(3));
        var content = Rectangle.Inflate(ClientRectangle, -inset, -inset);
        if (content.Width <= 0 || content.Height <= 0)
            return;

        var block = LogicalToDeviceUnits(9);
        var gap = LogicalToDeviceUnits(2);
        var end = content.Left + content.Width * value / 100;
        for (var x = content.Left; x < end; x += block + gap)
            e.Graphics.FillRectangle(SystemBrushes.Highlight, x, content.Top, Math.Min(block, end - x), content.Height);
    }
}
