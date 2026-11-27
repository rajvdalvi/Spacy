using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Toolkit.Uwp.Notifications;
using Microsoft.Win32;
using Spacy.Core;
using Windows.ApplicationModel;
using Windows.UI.Notifications;

namespace Spacy.Services;

public sealed record StartupStatus(bool Enabled, bool Blocked, string? Message);

public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _stop = new();

    public bool IsPrimary { get; }

    public SingleInstance(bool elevated, bool demo)
        : this(InstanceName(elevated, demo))
    {
    }

    private static string InstanceName(bool elevated, bool demo)
    {
        using var id = WindowsIdentity.GetCurrent();
        string user = id.User?.Value ?? Environment.UserName;
        using var proc = Process.GetCurrentProcess();
        return $"Spacy.{user}.{proc.SessionId}.{(elevated ? "admin" : "user")}{(demo ? ".demo" : "")}";
    }

    internal SingleInstance(string name)
    {
        _pipeName = name;
        _mutex = new Mutex(initiallyOwned: true, "Local\\" + _pipeName, out bool created);
        IsPrimary = created;
    }

    public void Listen(Action<string> received) => _ = ListenAsync(received);

    private async Task ListenAsync(Action<string> received)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_stop.Token);
                using var reader = new StreamReader(pipe, Encoding.UTF8);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(2));
                var sb = new StringBuilder();
                char[] buf = new char[1];
                while (sb.Length < 64 && await reader.ReadAsync(buf.AsMemory(), timeout.Token) > 0)
                {
                    if (buf[0] == '\n')
                    {
                        received(sb.ToString().Trim());
                        break;
                    }
                    sb.Append(buf[0]);
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException)
            {
                try { await Task.Delay(200, _stop.Token); } catch { }
            }
        }
    }

    public async Task<bool> SendAsync(string command)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(3000);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
            await writer.WriteLineAsync(command);
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is TimeoutException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        if (IsPrimary)
        {
            try { _mutex.ReleaseMutex(); } catch { }
        }
        _mutex.Dispose();
    }
}

public static class StartupRegistration
{
    private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
    private const string ApprovedKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run";
    private const string Name = "Spacy";
    public const string TaskId = "SpacyStartup";

    public static bool IsPackaged
    {
        get
        {
            try { _ = Package.Current.Id; return true; }
            catch (InvalidOperationException) { return false; }
        }
    }

    public static async Task<StartupStatus> ReadAsync()
    {
        if (IsPackaged)
            return FromState((await StartupTask.GetAsync(TaskId)).State);

        using var rk = Registry.CurrentUser.OpenSubKey(RunKey);
        using var ak = Registry.CurrentUser.OpenSubKey(ApprovedKey);
        bool blocked = ak?.GetValue(Name) is byte[] raw && raw.Length > 0 && (raw[0] == 3 || raw[0] == 7);
        return new StartupStatus(rk?.GetValue(Name) is string && !blocked, blocked, blocked ? "Disabled in Windows Startup Apps." : null);
    }

    public static async Task<StartupStatus> SetEnabledAsync(bool enabled)
    {
        if (IsPackaged)
        {
            var st = await StartupTask.GetAsync(TaskId);
            if (enabled) return FromState(await st.RequestEnableAsync());
            st.Disable();
            return FromState(st.State);
        }

        if (enabled)
        {
            var cur = await ReadAsync();
            if (cur.Blocked) return cur;
            string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate Spacy executable.");
            using var rk = Registry.CurrentUser.CreateSubKey(RunKey);
            rk.SetValue(Name, $"\"{exe}\" --background");
        }
        else
        {
            using var rk = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            rk?.DeleteValue(Name, throwOnMissingValue: false);
        }
        return await ReadAsync();
    }

    private static StartupStatus FromState(StartupTaskState state)
    {
        bool enabled = state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        bool blocked = state is StartupTaskState.DisabledByUser or StartupTaskState.DisabledByPolicy or StartupTaskState.EnabledByPolicy;
        string? msg = state switch
        {
            StartupTaskState.DisabledByUser => "Disabled in Windows Startup Apps.",
            StartupTaskState.DisabledByPolicy or StartupTaskState.EnabledByPolicy => "Managed by system policy.",
            _ => null
        };
        return new StartupStatus(enabled, blocked, msg);
    }
}

public sealed class NotificationService : IDisposable
{
    private bool _registered;
    public string? Error { get; private set; }
    public event Action<string>? Activated;

    public bool Initialize()
    {
        if (_registered) return true;
        try
        {
            ToastNotificationManagerCompat.OnActivated += OnActivated;
            _registered = true;
            ToastNotificationManagerCompat.CreateToastNotifier();
            Error = null;
            return true;
        }
        catch (Exception ex)
        {
            Error = "Windows notifications unavailable: " + ex.Message;
            Dispose();
            return false;
        }
    }

    private void OnActivated(ToastNotificationActivatedEventArgsCompat args)
    {
        Activated?.Invoke(args.Argument switch
        {
            "snooze" => "snooze",
            "disable" => "disable",
            "scan" => "scan",
            _ => "open"
        });
    }

    public bool Show(string title, string body, string tag)
    {
        if (!Initialize()) return false;
        try
        {
            var notifier = ToastNotificationManagerCompat.CreateToastNotifier();
            if (notifier.Setting != NotificationSetting.Enabled) return false;
            var content = new ToastContent
            {
                Launch = "scan",
                Visual = new ToastVisual
                {
                    BindingGeneric = new ToastBindingGeneric
                    {
                        Children = { new AdaptiveText { Text = title }, new AdaptiveText { Text = body } }
                    }
                },
                Actions = new ToastActionsCustom
                {
                    Buttons =
                    {
                        new ToastButton("Open Spacy", "scan"),
                        new ToastButton("Snooze 24h", "snooze") { ActivationType = ToastActivationType.Background },
                        new ToastButton("Disable", "disable") { ActivationType = ToastActivationType.Background }
                    }
                }
            };
            notifier.Show(new ToastNotification(content.GetXml()) { Tag = tag, Group = "spacy-alerts", ExpirationTime = DateTimeOffset.Now.AddDays(1) });
            return true;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            return false;
        }
    }

    public void Dispose()
    {
        if (_registered)
        {
            ToastNotificationManagerCompat.OnActivated -= OnActivated;
            _registered = false;
        }
    }
}

public sealed class BackgroundMonitor : IDisposable
{
    private readonly Func<Preferences> _getPrefs;
    private readonly Func<bool> _isBusy;
    private readonly Func<string, string, string, bool> _notify;
    private readonly Action<Preferences> _savePrefs;
    private readonly System.Threading.Timer _timer;

    public BackgroundMonitor(Func<Preferences> getPrefs, Func<bool> isBusy, Func<string, string, string, bool> notify, Action<Preferences> savePrefs)
    {
        _getPrefs = getPrefs;
        _isBusy = isBusy;
        _notify = notify;
        _savePrefs = savePrefs;
        _timer = new System.Threading.Timer(_ => Check(), null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(15));
    }

    public void Reschedule()
    {
        var prefs = _getPrefs();
        int mins = Math.Clamp(prefs.CheckEveryMinutes, 15, 60);
        _timer.Change(TimeSpan.FromMinutes(mins), TimeSpan.FromMinutes(mins));
    }

    private void Check()
    {
        try
        {
            var prefs = _getPrefs();
            if (!prefs.RunInBackground || _isBusy()) return;
            if (prefs.SnoozedUntil.HasValue && DateTimeOffset.UtcNow < prefs.SnoozedUntil.Value) return;
            if (prefs.LastNotification.HasValue && DateTimeOffset.UtcNow - prefs.LastNotification.Value < TimeSpan.FromHours(12)) return;

            if (prefs.LowSpaceAlerts)
            {
                var sysDrive = new DriveInfo(Env.SystemRoot);
                if (sysDrive.IsReady)
                {
                    long threshold = prefs.LowSpaceGB * 1_073_741_824L;
                    if (sysDrive.TotalFreeSpace < threshold)
                    {
                        if (_notify("Spacy: Low Disk Space", $"{sysDrive.Name} only has {Format.Bytes(sysDrive.TotalFreeSpace)} free. Click to clean junk.", "low-space"))
                        {
                            _savePrefs(prefs with { LastNotification = DateTimeOffset.UtcNow });
                            return;
                        }
                    }
                }
            }

            if (prefs.WeeklyChecks && (!prefs.LastWeeklyCheck.HasValue || DateTimeOffset.UtcNow - prefs.LastWeeklyCheck.Value >= TimeSpan.FromDays(7)))
            {
                if (_notify("Spacy Weekly Check", "Time for a quick scan to reclaim cached space & keep your PC snappy.", "weekly"))
                    _savePrefs(prefs with { LastWeeklyCheck = DateTimeOffset.UtcNow, LastNotification = DateTimeOffset.UtcNow });
            }
        }
        catch
        {
        }
    }

    public void Dispose() => _timer.Dispose();
}
