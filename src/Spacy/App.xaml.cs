using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Toolkit.Uwp.Notifications;
using Spacy.Core;
using Spacy.Services;
using Spacy.ViewModels;
using Spacy.Views;

namespace Spacy;

public partial class App : Application
{
    private SingleInstance? _instance;
    private DesktopController? _desktop;
    private NotificationService? _activationRelay;

    public App()
    {
        CrashLog.Install();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            await StartAsync(e.Args);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "startup");
            CrashLog.ShowNative(ex, "Spacy could not start.");
            Shutdown(1);
        }
    }

    private async Task StartAsync(string[] args)
    {
        if (args.Contains("--uninstall"))
        {
            try
            {
                using var inst = new SingleInstance(Admin.IsElevated, demo: false);
                if (!inst.IsPrimary) await inst.SendAsync("quit");
                await StartupRegistration.SetEnabledAsync(false);
                ToastNotificationManagerCompat.Uninstall();
            }
            catch { }
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, exArgs) =>
        {
            CrashLog.Write(exArgs.Exception, "ui");
            MessageBox.Show(exArgs.Exception.Message, "Spacy", MessageBoxButton.OK, MessageBoxImage.Warning);
            exArgs.Handled = true;
        };

        string? exportIcon = Arg("--export-icon");
        if (exportIcon != null)
        {
            ExportSpacyIcons(exportIcon);
            Shutdown();
            return;
        }

        string? snapshotDir = Arg("--snapshot");
        bool demo = args.Contains("--demo") || snapshotDir != null;
        bool background = args.Contains("--background");
        bool toastActivated = args.Contains("-ToastActivated");

        if (snapshotDir != null)
        {
            var snapVm = new MainVM(demo: true);
            var snapWin = new MainWindow(snapVm)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -20000,
                Top = 0,
                ShowInTaskbar = false,
                ShowActivated = false
            };
            snapWin.Show();
            await snapWin.CaptureScreenshotsAsync(snapshotDir);
            Shutdown();
            return;
        }

        string? Arg(string flag)
        {
            int idx = Array.IndexOf(args, flag);
            return (idx >= 0 && idx + 1 < args.Length) ? args[idx + 1] : null;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _instance = new SingleInstance(Admin.IsElevated, demo);

        if (!_instance.IsPrimary)
        {
            if (toastActivated)
            {
                _activationRelay = new NotificationService();
                _activationRelay.Activated += cmd =>
                {
                    Dispatcher.BeginInvoke(async () =>
                    {
                        await _instance.SendAsync(cmd);
                        Shutdown();
                    });
                };
                if (!_activationRelay.Initialize()) { Shutdown(); return; }
                await Task.Delay(TimeSpan.FromSeconds(10));
                Shutdown();
                return;
            }

            string msg = background ? "background" : (args.Contains("--scan") ? "scan" : "open");
            if (!await _instance.SendAsync(msg) && !background)
                MessageBox.Show("Spacy is already opening.", "Spacy");
            Shutdown();
            return;
        }

        var vm = new MainVM(demo);
        var window = new MainWindow(vm);
        MainWindow = window;

        _desktop = new DesktopController(window, vm, () => Shutdown());
        vm.SavePreferencesHook = prefs => _desktop.Save(prefs);
        vm.LoadPreferences(_desktop.Preferences);

        _instance.Listen(cmd => Dispatcher.BeginInvoke(() => _desktop.Handle(cmd)));

        if (background && !_desktop.Preferences.RunInBackground)
        {
            Shutdown();
            return;
        }
        if (toastActivated) _desktop.RegisterNotificationActivation();

        if (!background && !toastActivated) window.Show();
        if (args.Contains("--scan")) vm.ScanCommand.Execute(null);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _desktop?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    private static void ExportSpacyIcons(string icoPath)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        var frames = new System.Collections.Generic.List<byte[]>();
        foreach (int sz in sizes) frames.Add(RenderIconPng(sz));

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(icoPath))!);
        using (var fs = File.Create(icoPath))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((short)0);
            bw.Write((short)1);
            bw.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte dim = sizes[i] >= 256 ? (byte)0 : (byte)sizes[i];
                bw.Write(dim);
                bw.Write(dim);
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((short)1);
                bw.Write((short)32);
                bw.Write(frames[i].Length);
                bw.Write(offset);
                offset += frames[i].Length;
            }
            foreach (var f in frames) bw.Write(f);
        }
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(icoPath))!, "spacy_logo.png"), RenderIconPng(512));
    }

    private static byte[] RenderIconPng(int size)
    {
        var mark = new Spacy.Controls.SpacyLogoMark { Width = size, Height = size };
        mark.Measure(new Size(size, size));
        mark.Arrange(new Rect(0, 0, size, size));
        mark.UpdateLayout();
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(size, size, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(mark);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }
}
