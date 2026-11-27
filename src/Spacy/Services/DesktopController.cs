using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using Spacy.Core;
using Spacy.ViewModels;

namespace Spacy.Services;

public sealed class DesktopController : IDisposable
{
    private readonly Window _window;
    private readonly MainVM _vm;
    private readonly PreferencesStore _store = new(PreferencesStore.DefaultPath);
    private readonly NotificationService _notifications = new();
    private readonly BackgroundMonitor _monitor;
    private readonly Action _quit;
    private NotifyIcon? _tray;
    private bool _quitting;
    private bool _disposed;

    public Preferences Preferences { get; private set; }
    public bool IsDemo => _vm.IsDemo;

    public DesktopController(Window window, MainVM vm, Action quit)
    {
        _window = window;
        _vm = vm;
        _quit = quit;
        Preferences = (vm.IsDemo || Admin.IsElevated) ? new Preferences() : _store.Load();
        ThemeManager.Apply(Preferences.Theme, Preferences.DarkMode);

        _monitor = new BackgroundMonitor(
            () => Preferences,
            () => _disposed || _vm.Phase is CleanPhase.Scanning or CleanPhase.Cleaning || _vm.SpaceMap.IsScanning || _vm.Duplicates.IsScanning,
            (title, body, tag) => !IsDemo && _notifications.Show(title, body, tag),
            Save);

        _notifications.Activated += cmd => _window.Dispatcher.BeginInvoke(() => Handle(cmd));
        _window.Closing += OnClosing;
        RefreshTray();
    }

    public void RegisterNotificationActivation() => _notifications.Initialize();

    public void Save(Preferences updated)
    {
        if (_disposed) return;
        Preferences = updated.Normalize();
        ThemeManager.Apply(Preferences.Theme, Preferences.DarkMode);
        if (!IsDemo && !Admin.IsElevated)
            _store.Save(Preferences);
        _monitor.Reschedule();
        RefreshTray();
    }

    public void Handle(string command)
    {
        switch (command)
        {
            case "quit":
                Quit();
                break;
            case "scan":
                ShowWindow();
                _vm.ScanCommand.Execute(null);
                break;
            case "snooze":
                Save(Preferences with { SnoozedUntil = DateTimeOffset.UtcNow.AddDays(1) });
                break;
            case "disable":
                Save(Preferences with { LowSpaceAlerts = false, WeeklyChecks = false });
                break;
            case "background":
                break;
            default:
                ShowWindow();
                break;
        }
    }

    private void ShowWindow()
    {
        if (!_window.IsVisible) _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void RefreshTray()
    {
        if (_disposed) return;
        if (!Preferences.RunInBackground)
        {
            DisposeTray();
            return;
        }
        if (_tray != null) return;

        Icon? icon = null;
        try
        {
            var uri = new Uri("pack://application:,,,/Spacy;component/Assets/spacy.ico", UriKind.Absolute);
            var streamInfo = System.Windows.Application.GetResourceStream(uri);
            if (streamInfo != null)
            {
                using var s = streamInfo.Stream;
                icon = new Icon(s);
            }
        }
        catch { }

        icon ??= SystemIcons.Application;
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Spacy", null, (_, _) => _window.Dispatcher.BeginInvoke(ShowWindow));
        menu.Items.Add("Quick Cleanup Scan", null, (_, _) => _window.Dispatcher.BeginInvoke(() => { ShowWindow(); _vm.ScanCommand.Execute(null); }));
        menu.Items.Add("Settings", null, (_, _) => _window.Dispatcher.BeginInvoke(() => { ShowWindow(); _vm.ActiveSection = NavSection.Settings; }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit Spacy", null, (_, _) => _window.Dispatcher.BeginInvoke(Quit));

        _tray = new NotifyIcon
        {
            Icon = icon,
            Text = "Spacy — Cosmic Storage Cleaner",
            Visible = true,
            ContextMenuStrip = menu
        };
        _tray.DoubleClick += (_, _) => _window.Dispatcher.BeginInvoke(ShowWindow);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_quitting || IsDemo || !Preferences.RunInBackground)
        {
            _quitting = true;
            Dispose();
            _quit();
            return;
        }
        e.Cancel = true;
        _window.Hide();
    }

    private void Quit()
    {
        _quitting = true;
        Dispose();
        _window.Close();
        _quit();
    }

    private void DisposeTray()
    {
        if (_tray == null) return;
        _tray.Visible = false;
        _tray.Dispose();
        _tray = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _monitor.Dispose();
        _notifications.Dispose();
        DisposeTray();
    }
}
