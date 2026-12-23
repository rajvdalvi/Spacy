using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Spacy.Core;

public sealed class SpacyWindow : Form
{
    private readonly WebView2 _web;
    private readonly string? _snapshotOutDir;
    private bool _snapshotStarted;
    private SpacySettings _settings;
    private CancellationTokenSource? _scanCts;
    private CancellationTokenSource? _trashCts;
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS margins);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    public SpacyWindow(string? snapshotOutDir = null)
    {
        _snapshotOutDir = snapshotOutDir;
        _settings = SettingsStore.Load();

        Text = "Spacy";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        Width = 1380;
        Height = 880;
        MinimumSize = new System.Drawing.Size(960, 620);
        BackColor = System.Drawing.Color.Black;

        try
        {
            var asm = Assembly.GetExecutingAssembly();
            var ico = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("spacy.ico", StringComparison.OrdinalIgnoreCase));
            if (ico != null) { using var s = asm.GetManifestResourceStream(ico); if (s != null) Icon = new System.Drawing.Icon(s); }
        }
        catch (Exception ex)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "spacy-ipc.log"), $"{DateTime.Now:O} {ex}\n"); } catch { }
            SendToJs("ipc_error", new { message = ex.Message });
        }

        _web = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = System.Drawing.Color.Transparent
        };
        Controls.Add(_web);

        if (!string.IsNullOrEmpty(snapshotOutDir))
        {
            ShowInTaskbar = false;
            WindowState = FormWindowState.Normal;
        }
    }

    protected override async void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDwmGlass();

        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Spacy", "WebView2");
        var env = await CoreWebView2Environment.CreateAsync(null, userData);
        await _web.EnsureCoreWebView2Async(env);

        var core = _web.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.AddWebResourceRequestedFilter("https://spacy.app/*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += OnWebResourceRequested;
        core.WebMessageReceived += OnWebMessageReceived;
        core.NavigationCompleted += OnNavigationCompleted;
        core.Navigate("https://spacy.app/index.html");
    }

    private void ApplyDwmGlass()
    {
        try
        {
            int dark = _settings.ThemeMode == "light" ? 0 : 1;
            int corner = 2; // DWMWCP_ROUND
            int backdrop = 2; // Mica — authentic iOS Liquid Glass backdrop in Light & Dark modes
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            DwmSetWindowAttribute(Handle, 33, ref corner, sizeof(int));
            DwmSetWindowAttribute(Handle, 38, ref backdrop, sizeof(int));
            var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(Handle, ref m);
        }
        catch (Exception ex)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "spacy-ipc.log"), $"{DateTime.Now:O} {ex}\n"); } catch { }
            SendToJs("ipc_error", new { message = ex.Message });
        }
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var uri = new Uri(e.Request.Uri);
        string rel = uri.AbsolutePath.TrimStart('/');
        if (string.IsNullOrEmpty(rel)) rel = "index.html";

        var asm = Assembly.GetExecutingAssembly();
        string suffix = rel.Replace('/', '.');
        var resName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        if (resName == null)
        {
            e.Response = _web.CoreWebView2.Environment.CreateWebResourceResponse(null, 404, "Not Found", "");
            return;
        }

        var stream = asm.GetManifestResourceStream(resName);
        string mime = Path.GetExtension(rel).ToLowerInvariant() switch
        {
            ".html" => "text/html; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".js" => "application/javascript; charset=utf-8",
            ".png" => "image/png",
            ".ttf" => "font/ttf",
            _ => "application/octet-stream"
        };
        e.Response = _web.CoreWebView2.Environment.CreateWebResourceResponse(stream, 200, "OK", $"Content-Type: {mime}");
    }

    private async void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_snapshotOutDir) && !_snapshotStarted)
        {
            _snapshotStarted = true;
            await RunSnapshotCaptureAsync(_snapshotOutDir);
        }
    }

    private async Task RunSnapshotCaptureAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        await Task.Delay(500);

        // Seed realistic live drive + junk data + scan a rich real directory and wait for completion
        var seedPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "APP DEV", "Spacy");
        if (!Directory.Exists(seedPath)) seedPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        await _web.CoreWebView2.ExecuteScriptAsync($"window.__spacyTestSeed && window.__spacyTestSeed({JsonSerializer.Serialize(seedPath)})");

        for (int i = 0; i < 45; i++)
        {
            await Task.Delay(200);
            var done = await _web.CoreWebView2.ExecuteScriptAsync("window.__spacyScanDone === true");
            if (done == "true") break;
        }
        await Task.Delay(250);

        async Task Capture(string file)
        {
            await Task.Delay(340);
            using var ms = new MemoryStream();
            await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
            await File.WriteAllBytesAsync(Path.Combine(outDir, file), ms.ToArray());
        }

        await Capture("01-overview-hyperglass.png");

        await _web.CoreWebView2.ExecuteScriptAsync("window.__spacySwitchView('explorer')");
        await Task.Delay(300);
        await Capture("02-treemap-explorer.png");

        await _web.CoreWebView2.ExecuteScriptAsync("window.__spacySwitchView('categories')");
        await Capture("03-categories.png");

        await _web.CoreWebView2.ExecuteScriptAsync("window.__spacySwitchView('junk')");
        await Task.Delay(450);
        await Capture("04-junk-cleaner.png");

        await _web.CoreWebView2.ExecuteScriptAsync($"window.__spacySwitchView('duplicates'); window.__spacyRunDuplicates && window.__spacyRunDuplicates({JsonSerializer.Serialize(seedPath)})");
        for (int i = 0; i < 35; i++)
        {
            await Task.Delay(200);
            var ddone = await _web.CoreWebView2.ExecuteScriptAsync("window.__spacyDupDone === true");
            if (ddone == "true") break;
        }
        await Capture("05-duplicates.png");

        await _web.CoreWebView2.ExecuteScriptAsync("window.__spacySwitchView('settings')");
        await Capture("06-settings-hyperglass.png");

        await _web.CoreWebView2.ExecuteScriptAsync("window.__spacySetTheme('light')");
        await Capture("07-liquid-light.png");

        Environment.Exit(0);
    }

    private void SendToJs(string type, object payload)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => SendToJs(type, payload));
            return;
        }
        if (_web.CoreWebView2 == null) return;
        var json = JsonSerializer.Serialize(new { type, payload }, JsonOpts);
        _web.CoreWebView2.PostWebMessageAsJson(json);
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            string cmd = doc.RootElement.GetProperty("cmd").GetString() ?? "";

            switch (cmd)
            {
                case "init":
                    if (_settings.ThemeMode != "light" && _settings.ThemeMode != "dark") _settings.ThemeMode = "light";
                    SendToJs("init_data", new
                    {
                        settings = _settings,
                        drives = DiskEngineService.GetDrives(),
                        places = DiskEngineService.GetPlaces(),
                        insights = DiskEngineService.GetSystemInsights()
                    });
                    break;

                case "drag_window":
                    ReleaseCapture();
                    SendMessage(Handle, 0x00A1 /* WM_NCLBUTTONDOWN */, 2 /* HTCAPTION */, 0);
                    break;

                case "win_min": WindowState = FormWindowState.Minimized; break;
                case "win_max": WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; break;
                case "win_close": Close(); break;

                case "browse_folder":
                    using (var fbd = new FolderBrowserDialog())
                    {
                        if (fbd.ShowDialog(this) == DialogResult.OK)
                            SendToJs("folder_picked", new { path = fbd.SelectedPath });
                    }
                    break;

                case "scan_path":
                    string root = doc.RootElement.GetProperty("path").GetString() ?? "";
                    if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) break;
                    _scanCts?.Cancel();
                    _scanCts = new CancellationTokenSource();
                    var token = _scanCts.Token;
                    try
                    {
                        var res = await DiskEngineService.ScanAsync(root, _settings,
                            (f, b, cur) => SendToJs("scan_progress", new { files = f, bytes = b, path = cur }), token);
                        SendToJs("scan_complete", res);
                    }
                    catch (OperationCanceledException)
                    {
                        SendToJs("scan_cancelled", new { });
                    }
                    break;

                case "cancel_scan":
                    _scanCts?.Cancel();
                    break;

                case "scan_duplicates":
                    string droot = doc.RootElement.GetProperty("path").GetString() ?? "";
                    if (string.IsNullOrWhiteSpace(droot) || !Directory.Exists(droot)) break;
                    _scanCts?.Cancel();
                    _scanCts = new CancellationTokenSource();
                    try
                    {
                        var groups = await DiskEngineService.FindDuplicatesAsync(droot, _settings,
                            (msg, pct) => SendToJs("dup_progress", new { message = msg, percent = pct }), _scanCts.Token);
                        SendToJs("dup_complete", new { groups });
                    }
                    catch (OperationCanceledException) { SendToJs("scan_cancelled", new { }); }
                    break;

                case "scan_junk":
                    var buckets = await DiskEngineService.ScanJunkAsync();
                    SendToJs("junk_complete", new { buckets });
                    break;

                case "clean_junk":
                    string jkey = doc.RootElement.GetProperty("key").GetString() ?? "";
                    var (jcnt, jfreed) = await DiskEngineService.CleanJunkBucketAsync(jkey);
                    var refreshed = await DiskEngineService.ScanJunkAsync();
                    SendToJs("junk_cleaned", new { key = jkey, count = jcnt, freedBytes = jfreed, buckets = refreshed });
                    break;

                case "trash_paths":
                    var arr = doc.RootElement.GetProperty("paths").EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList();
                    _trashCts?.Cancel();
                    _trashCts = new CancellationTokenSource();
                    var (moved, freed) = await DiskEngineService.MoveToRecycleBinAsync(arr,
                        (done, total) => SendToJs("trash_progress", new { done, total }), _trashCts.Token);
                    SendToJs("trash_complete", new { moved, freedBytes = freed, paths = arr, drives = DiskEngineService.GetDrives() });
                    break;

                case "cancel_trash":
                    _trashCts?.Cancel();
                    break;

                case "reveal":
                    DiskEngineService.RevealInExplorer(doc.RootElement.GetProperty("path").GetString() ?? "");
                    break;

                case "open_item":
                    DiskEngineService.OpenItem(doc.RootElement.GetProperty("path").GetString() ?? "");
                    break;

                case "copy_path":
                    try { Clipboard.SetText(doc.RootElement.GetProperty("path").GetString() ?? ""); } catch { }
                    break;

                case "save_settings":
                    var s = JsonSerializer.Deserialize<SpacySettings>(doc.RootElement.GetProperty("settings").GetRawText(), JsonOpts);
                    if (s != null)
                    {
                        _settings = s;
                        SettingsStore.Save(_settings);
                        ApplyDwmGlass();
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "spacy-ipc.log"), $"{DateTime.Now:O} {ex}\n"); } catch { }
            SendToJs("ipc_error", new { message = ex.Message });
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084 /* WM_NCHITTEST */ && WindowState == FormWindowState.Normal)
        {
            base.WndProc(ref m);
            var pt = PointToClient(Cursor.Position);
            const int grip = 7;
            if (pt.X < grip && pt.Y < grip) m.Result = (IntPtr)13;
            else if (pt.X > Width - grip && pt.Y < grip) m.Result = (IntPtr)14;
            else if (pt.X < grip && pt.Y > Height - grip) m.Result = (IntPtr)16;
            else if (pt.X > Width - grip && pt.Y > Height - grip) m.Result = (IntPtr)17;
            else if (pt.X < grip) m.Result = (IntPtr)10;
            else if (pt.X > Width - grip) m.Result = (IntPtr)11;
            else if (pt.Y > Height - grip) m.Result = (IntPtr)15;
            return;
        }
        base.WndProc(ref m);
    }
}
