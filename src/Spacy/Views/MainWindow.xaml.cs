using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Spacy.Core;
using Spacy.ViewModels;

namespace Spacy.Views;

public partial class MainWindow : Window
{
    private readonly MainVM _vm;

    public MainWindow(MainVM vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;

        SourceInitialized += (_, _) => ApplyDwm(_vm.DarkMode);
        StateChanged += (_, _) =>
        {
            RootGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            MaxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        };

        _vm.ShareRequested += OnShareRequested;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainVM.DarkMode))
            {
                ApplyDwm(_vm.DarkMode);
                TreemapView.RefreshColors();
                return;
            }
            if (e.PropertyName == nameof(MainVM.SelectedTheme))
            {
                TreemapView.RefreshColors();
                return;
            }
            if (!_vm.AnimationsEnabled) return;

            switch (e.PropertyName)
            {
                case nameof(MainVM.ActiveSection):
                    AnimateActiveSection();
                    break;
                case nameof(MainVM.Phase):
                    AnimateActivePhase();
                    break;
            }
        };

        Loaded += (_, _) => AnimateEntrance(HomePhaseView);
    }

    private void ApplyDwm(bool dark)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int d = dark ? 1 : 0;
        int round = 2;
        try
        {
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref d, sizeof(int));
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        }
        catch { }
    }

    public async Task CaptureScreenshotsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        await Task.Delay(1100);
        Snap(Path.Combine(outDir, "home-dark.png"));

        _vm.ScanCommand.Execute(null);
        await Task.Delay(1600);
        Snap(Path.Combine(outDir, "scan-results.png"));

        _vm.ActiveSection = NavSection.SpaceMap;
        await Task.Delay(1600);
        Snap(Path.Combine(outDir, "space-explorer.png"));

        _vm.DarkMode = false;
        _vm.HomeCommand.Execute(null);
        await Task.Delay(1100);
        Snap(Path.Combine(outDir, "home-light.png"));

        Close();
    }

    private void Snap(string path)
    {
        RootGrid.UpdateLayout();
        int w = Math.Max(900, (int)Math.Ceiling(ActualWidth));
        int h = Math.Max(620, (int)Math.Ceiling(ActualHeight));
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(RootGrid);
        ShareCardControl.SavePng(rtb, path);
    }

    private void AnimateActiveSection()
    {
        FrameworkElement? target = _vm.ActiveSection switch
        {
            NavSection.Cleanup => CleanupSectionHost,
            NavSection.SpaceMap => SpaceSectionHost,
            NavSection.Duplicates => DuplicatesSectionHost,
            NavSection.Settings => SettingsSectionHost,
            _ => null
        };
        if (target != null) AnimateEntrance(target);
    }

    private void AnimateActivePhase()
    {
        FrameworkElement? target = _vm.Phase switch
        {
            CleanPhase.Home => HomePhaseView,
            CleanPhase.Scanning => ScanningPhaseView,
            CleanPhase.Results => ResultsPhaseView,
            CleanPhase.Cleaning => CleaningPhaseView,
            CleanPhase.Done => DonePhaseView,
            _ => null
        };
        if (target != null)
        {
            if (_vm.Phase == CleanPhase.Results) CleanupScroll.ScrollToTop();
            AnimateEntrance(target);
        }
        if (_vm.Phase == CleanPhase.Done && DoneCheck.RenderTransform is ScaleTransform st)
        {
            var spring = new DoubleAnimation(0.4, 1.0, TimeSpan.FromMilliseconds(580))
            {
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.50 }
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, spring);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, spring);
        }
    }

    private static void AnimateEntrance(FrameworkElement el)
    {
        el.Opacity = 0;
        var tx = new TranslateTransform(0, 14);
        el.RenderTransform = tx;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        tx.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
    }

    private void OnShareRequested()
    {
        try
        {
            BitmapSource bmp = ShareCardControl.Render(
                _vm.FreedText,
                _vm.DoneSubtitle,
                _vm.BeforeFraction,
                _vm.AfterFraction,
                _vm.BeforeText,
                _vm.AfterText);

            Clipboard.SetImage(bmp);
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Spacy");
            string file = Path.Combine(dir, $"spacy-freed-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            ShareCardControl.SavePng(bmp, file);
            _vm.ShowToast("Summary card copied to clipboard & saved to Pictures\\Spacy.");
        }
        catch (Exception ex)
        {
            _vm.ShowToast("Could not create summary card: " + ex.Message);
        }
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
