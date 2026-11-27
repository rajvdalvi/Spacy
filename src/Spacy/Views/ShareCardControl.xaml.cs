using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Spacy.Views;

public partial class ShareCardControl : UserControl
{
    public ShareCardControl()
    {
        InitializeComponent();
    }

    public static BitmapSource Render(string freedText, string subtitle, double beforeFraction, double afterFraction, string beforeText, string afterText)
    {
        var card = new ShareCardControl();
        card.FreedTxt.Text = freedText;
        card.SubtitleTxt.Text = subtitle;
        card.BeforeTxt.Text = beforeText;
        card.AfterTxt.Text = afterText;
        card.BeforeBar.Width = Math.Clamp(beforeFraction, 0.05, 1.0) * 360.0;
        card.AfterBar.Width = Math.Clamp(afterFraction, 0.05, 1.0) * 360.0;

        card.Measure(new Size(880, 420));
        card.Arrange(new Rect(0, 0, 880, 420));
        card.UpdateLayout();

        var bmp = new RenderTargetBitmap(1760, 840, 192, 192, PixelFormats.Pbgra32);
        bmp.Render(card);
        bmp.Freeze();
        return bmp;
    }

    public static void SavePng(BitmapSource img, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(img));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
