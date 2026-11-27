using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Spacy.Core;
using Spacy.ViewModels;

namespace Spacy.Controls;

public sealed class BoolToVisConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) =>
        value is Visibility v && v == Visibility.Visible;
}

public sealed class InverseBoolToVisConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) =>
        value is Visibility v && v != Visibility.Visible;
}

public sealed class NullToVisConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) =>
        value is string s ? (string.IsNullOrEmpty(s) ? Visibility.Collapsed : Visibility.Visible) : (value != null ? Visibility.Visible : Visibility.Collapsed);
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class AnimatedBytesText : TextBlock
{
    public static readonly DependencyProperty BytesValueProperty =
        DependencyProperty.Register(nameof(BytesValue), typeof(long), typeof(AnimatedBytesText),
            new PropertyMetadata(0L, OnBytesChanged));

    public long BytesValue
    {
        get => (long)GetValue(BytesValueProperty);
        set => SetValue(BytesValueProperty, value);
    }

    private long _shown;
    private long _from;
    private long _to;
    private DateTime _start;
    private DispatcherTimer? _timer;

    private static void OnBytesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AnimatedBytesText ctrl) ctrl.AnimateTo((long)e.NewValue);
    }

    private void AnimateTo(long target)
    {
        if (target == _shown)
        {
            Text = Format.Bytes(target);
            return;
        }
        _from = _shown;
        _to = target;
        _start = DateTime.UtcNow;

        if (_timer == null)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += (_, _) =>
            {
                double t = Math.Clamp((DateTime.UtcNow - _start).TotalMilliseconds / 450.0, 0.0, 1.0);
                double eased = 1.0 - Math.Pow(1.0 - t, 3);
                _shown = _from + (long)Math.Round((_to - _from) * eased);
                Text = Format.Bytes(_shown);
                if (t >= 1.0)
                {
                    _shown = _to;
                    Text = Format.Bytes(_to);
                    _timer.Stop();
                }
            };
        }
        _timer.Start();
    }
}

/// <summary>
/// Razor-sharp pill progress / usage bar with smooth 950ms CubicEase fill animation on reveal.
/// </summary>
public sealed class UsageBar : FrameworkElement
{
    public static readonly DependencyProperty TargetProperty =
        DependencyProperty.Register(nameof(Target), typeof(double), typeof(UsageBar),
            new PropertyMetadata(0.0, (d, _) => ((UsageBar)d).AnimateTo(fromZero: false)));

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(double), typeof(UsageBar),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty =
        DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(UsageBar),
            new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty =
        DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(UsageBar),
            new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Target { get => (double)GetValue(TargetProperty); set => SetValue(TargetProperty, value); }
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    public UsageBar()
    {
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) AnimateTo(fromZero: true);
        };
    }

    private void AnimateTo(bool fromZero)
    {
        double target = Math.Clamp(Target, 0.0, 1.0);
        if (!IsVisible)
        {
            BeginAnimation(ValueProperty, null);
            Value = target;
            return;
        }
        var anim = new DoubleAnimation
        {
            To = target,
            Duration = TimeSpan.FromMilliseconds(950),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        if (fromZero) anim.From = 0.0;
        BeginAnimation(ValueProperty, anim);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double r = h / 2.0;
        var track = Track ?? (Application.Current?.TryFindResource("TrackBrush") as Brush ?? Brushes.Gray);
        var fill = Fill ?? (Application.Current?.TryFindResource("AccentBrush") as Brush ?? Brushes.DodgerBlue);

        dc.DrawRoundedRectangle(track, null, new Rect(0, 0, w, h), r, r);
        double v = Math.Clamp(Value, 0.0, 1.0);
        if (v > 0.0)
            dc.DrawRoundedRectangle(fill, null, new Rect(0, 0, Math.Max(h, w * v), h), r, r);
    }
}

/// <summary>
/// Clean single-ring minimal spinner matching modern macOS/Windows desktop utilities.
/// </summary>
public sealed class MinimalSpinner : Grid
{
    public MinimalSpinner()
    {
        var track = new Ellipse { StrokeThickness = 3.0 };
        track.SetResourceReference(Shape.StrokeProperty, "TrackBrush");

        var arc = new System.Windows.Shapes.Path
        {
            StrokeThickness = 3.0,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform()
        };
        arc.SetResourceReference(Shape.StrokeProperty, "AccentBrush");

        Children.Add(track);
        Children.Add(arc);

        SizeChanged += (_, _) =>
        {
            double s = Math.Min(ActualWidth, ActualHeight);
            if (s < 12) return;
            double rad = (s - 3.0) / 2.0;
            double cx = ActualWidth / 2.0, cy = ActualHeight / 2.0;
            Point p0 = new(cx, cy - rad);
            Point p1 = new(cx + rad, cy);
            arc.Data = new PathGeometry(new[]
            {
                new PathFigure(p0, new[] { new ArcSegment(p1, new Size(rad, rad), 0, false, SweepDirection.Clockwise, true) }, false)
            });
        };

        Loaded += (_, _) =>
        {
            var anim = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(950))
            {
                RepeatBehavior = RepeatBehavior.Forever
            };
            arc.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, anim);
        };
    }
}

/// <summary>
/// Clean, restrained DaisyDisk / GrandPerspective-style treemap that adapts smoothly to Dark & Light modes.
/// </summary>
public sealed class VisualTreemapControl : Canvas
{
    public static readonly DependencyProperty NodesProperty =
        DependencyProperty.Register(nameof(Nodes), typeof(IReadOnlyList<SpaceNode>), typeof(VisualTreemapControl),
            new PropertyMetadata(null, (d, _) => ((VisualTreemapControl)d).Rebuild()));

    public static readonly DependencyProperty DrillCommandProperty =
        DependencyProperty.Register(nameof(DrillCommand), typeof(ICommand), typeof(VisualTreemapControl));

    public IReadOnlyList<SpaceNode>? Nodes
    {
        get => (IReadOnlyList<SpaceNode>?)GetValue(NodesProperty);
        set => SetValue(NodesProperty, value);
    }

    public ICommand? DrillCommand
    {
        get => (ICommand?)GetValue(DrillCommandProperty);
        set => SetValue(DrillCommandProperty, value);
    }

    private static readonly Color[] DarkPalette =
    {
        Color.FromRgb(30, 58, 95),
        Color.FromRgb(22, 78, 99),
        Color.FromRgb(39, 46, 61),
        Color.FromRgb(30, 64, 115),
        Color.FromRgb(20, 83, 78),
        Color.FromRgb(49, 55, 70)
    };

    private static readonly Color[] LightPalette =
    {
        Color.FromRgb(219, 234, 254),
        Color.FromRgb(207, 250, 254),
        Color.FromRgb(226, 232, 240),
        Color.FromRgb(204, 251, 241),
        Color.FromRgb(224, 231, 255),
        Color.FromRgb(241, 245, 249)
    };

    public VisualTreemapControl()
    {
        ClipToBounds = true;
        SizeChanged += (_, _) => Rebuild();
    }

    public void RefreshColors() => Rebuild();

    private void Rebuild()
    {
        Children.Clear();
        var items = Nodes;
        if (items == null || items.Count == 0 || ActualWidth < 40 || ActualHeight < 40) return;

        long total = items.Sum(n => Math.Max(0, n.Size));
        if (total <= 0) return;

        bool dark = ThemeManager.IsDark;
        var palette = dark ? DarkPalette : LightPalette;
        var textColor = dark ? Color.FromRgb(243, 244, 246) : Color.FromRgb(17, 24, 39);
        var subColor = dark ? Color.FromRgb(186, 194, 206) : Color.FromRgb(71, 85, 105);
        var borderColor = dark ? Color.FromArgb(45, 255, 255, 255) : Color.FromArgb(40, 15, 23, 42);

        var rects = PartitionRoot(items, total, new Rect(0, 0, ActualWidth, ActualHeight));
        for (int i = 0; i < rects.Count; i++)
        {
            var (node, r) = rects[i];
            if (r.Width < 5 || r.Height < 5) continue;

            Color c = palette[i % palette.Length];
            var normalBg = new SolidColorBrush(c);
            var hoverBg = new SolidColorBrush(dark
                ? Color.FromRgb((byte)Math.Min(255, c.R + 18), (byte)Math.Min(255, c.G + 20), (byte)Math.Min(255, c.B + 22))
                : Color.FromRgb((byte)Math.Max(0, c.R - 14), (byte)Math.Max(0, c.G - 14), (byte)Math.Max(0, c.B - 10)));

            var tile = new Border
            {
                Width = Math.Max(2, r.Width - 4),
                Height = Math.Max(2, r.Height - 4),
                CornerRadius = new CornerRadius(8),
                Background = normalBg,
                BorderBrush = new SolidColorBrush(borderColor),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = $"{node.Name} — {Format.Bytes(node.Size)} ({node.Size * 100.0 / total:0.#}%)\nDouble-click to open",
                Padding = new Thickness(10, 7, 10, 7)
            };

            if (r.Width > 76 && r.Height > 36)
            {
                var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new TextBlock
                {
                    Text = node.Name,
                    Foreground = new SolidColorBrush(textColor),
                    FontWeight = FontWeights.SemiBold,
                    FontSize = r.Width > 140 ? 12.5 : 11,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                if (r.Height > 48)
                {
                    sp.Children.Add(new TextBlock
                    {
                        Text = Format.Bytes(node.Size),
                        Foreground = new SolidColorBrush(subColor),
                        FontSize = 11
                    });
                }
                tile.Child = sp;
            }

            tile.MouseEnter += (_, _) => tile.Background = hoverBg;
            tile.MouseLeave += (_, _) => tile.Background = normalBg;
            tile.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount >= 2 && DrillCommand?.CanExecute(node) == true)
                    DrillCommand.Execute(node);
            };

            SetLeft(tile, r.X + 2);
            SetTop(tile, r.Y + 2);
            Children.Add(tile);
        }
    }

    private static List<(SpaceNode Node, Rect Bounds)> PartitionRoot(IReadOnlyList<SpaceNode> nodes, long total, Rect bounds)
    {
        var result = new List<(SpaceNode, Rect)>();
        Partition(nodes.Where(n => n.Size > 0).OrderByDescending(n => n.Size).ToList(), total, bounds, result);
        return result;
    }

    private static void Partition(List<SpaceNode> list, long sum, Rect area, List<(SpaceNode, Rect)> outRects)
    {
        if (list.Count == 0 || sum <= 0 || area.Width <= 1 || area.Height <= 1) return;
        if (list.Count == 1) { outRects.Add((list[0], area)); return; }

        long half = sum / 2;
        long acc = 0;
        int split = 1;
        for (int i = 0; i < list.Count - 1; i++)
        {
            acc += list[i].Size;
            split = i + 1;
            if (acc >= half) break;
        }

        double ratio = Math.Clamp((double)acc / sum, 0.08, 0.92);
        var left = list.Take(split).ToList();
        var right = list.Skip(split).ToList();

        if (area.Width >= area.Height)
        {
            double w1 = area.Width * ratio;
            Partition(left, acc, new Rect(area.X, area.Y, w1, area.Height), outRects);
            Partition(right, sum - acc, new Rect(area.X + w1, area.Y, area.Width - w1, area.Height), outRects);
        }
        else
        {
            double h1 = area.Height * ratio;
            Partition(left, acc, new Rect(area.X, area.Y, area.Width, h1), outRects);
            Partition(right, sum - acc, new Rect(area.X, area.Y + h1, area.Width, area.Height - h1), outRects);
        }
    }
}
