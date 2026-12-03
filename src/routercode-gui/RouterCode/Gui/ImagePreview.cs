// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace RouterCode.Gui;

/// <summary>
/// A picture at full resolution: Fit or 100% (one image pixel per screen pixel), zoom with Ctrl+wheel or + / −,
/// scroll or drag to pan, a checkerboard behind transparent areas, and Save as….
/// </summary>
internal sealed class ImagePreview : Window
{
    private readonly Bitmap _bitmap;
    private readonly Image _image;
    private readonly ScrollViewer _scroll;
    private readonly Border _canvas;
    private readonly TextBlock _zoomText = new() { FontFamily = Look.Mono, FontSize = 12, Foreground = Look.Muted, VerticalAlignment = VerticalAlignment.Center, MinWidth = 52 };
    private double _zoom = 1;
    private bool _fit = true;
    private Point? _dragFrom;
    private Vector _dragOffset;

    public static void Show(Window owner, byte[] data, string name, Func<Task>? save)
    {
        Bitmap bitmap;
        try
        {
            using var stream = new MemoryStream(data);
            bitmap = new Bitmap(stream);
        }
        catch
        {
            return;
        }
        new ImagePreview(bitmap, name, save).Show(owner);
    }

    private ImagePreview(Bitmap bitmap, string name, Func<Task>? save)
    {
        _bitmap = bitmap;
        int w = bitmap.PixelSize.Width, h = bitmap.PixelSize.Height;
        Title = L.F("Preview — {0} · {1} × {2} px", TextSafety.Clean(name), w, h);
        Background = Look.Bg;
        Foreground = Look.TextBrush;
        FontFamily = Look.Ui;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 1100;
        Height = 820;
        MinWidth = 420;
        MinHeight = 300;

        _image = new Image { Source = bitmap, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapInterpolationMode(_image, BitmapInterpolationMode.HighQuality);
        _canvas = new Border
        {
            Background = Checkerboard(),
            Child = _image,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _scroll = new ScrollViewer
        {
            Content = _canvas,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Background = Look.Panel
        };
        _scroll.SizeChanged += (_, _) => { if (_fit) Apply(); };
        _scroll.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if ((e.KeyModifiers & KeyModifiers.Control) == 0) return;
            ZoomBy(e.Delta.Y > 0 ? 1.25 : 0.8);
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // drag to pan
        _canvas.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(_scroll).Properties.IsLeftButtonPressed) return;
            _dragFrom = e.GetPosition(_scroll);
            _dragOffset = _scroll.Offset;
            _canvas.Cursor = new Cursor(StandardCursorType.SizeAll);
            e.Pointer.Capture(_canvas);
        };
        _canvas.PointerMoved += (_, e) =>
        {
            if (_dragFrom is not { } from) return;
            Point now = e.GetPosition(_scroll);
            _scroll.Offset = _dragOffset - (now - from);
        };
        _canvas.PointerReleased += (_, e) =>
        {
            _dragFrom = null;
            _canvas.Cursor = Cursor.Default;
            e.Pointer.Capture(null);
        };

        Button Tool(string text, string tip, Action action)
        {
            var b = Look.SmallButton(text, action, tip);
            b.Margin = new Thickness(0, 0, 6, 0);
            Avalonia.Automation.AutomationProperties.SetName(b, tip);
            return b;
        }
        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                Tool(L.T("Fit"), L.T("Fit to window (F)"), () => { _fit = true; Apply(); }),
                Tool("100 %", L.T("Actual pixels (1)"), () => SetZoom(1)),
                Tool("−", L.T("Zoom out (−)"), () => ZoomBy(0.8)),
                Tool("+", L.T("Zoom in (+)"), () => ZoomBy(1.25)),
                _zoomText,
                new TextBlock
                {
                    Text = L.F("{0} × {1} px", w, h) + "  ·  " + L.T("Ctrl+wheel zooms · drag to move"),
                    FontSize = 12, Foreground = Look.Subtle, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0)
                }
            }
        };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (save != null) right.Children.Add(Look.SmallButton(L.T("Save as…"), async () => await save(), L.T("Save this image to a file")));
        right.Children.Add(Look.SmallButton(L.T("Close"), Close, L.T("Close (Esc)")));
        var top = new DockPanel { Margin = new Thickness(10, 8) };
        DockPanel.SetDock(right, Dock.Right);
        top.Children.Add(right);
        top.Children.Add(bar);
        var root = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(_scroll);
        Content = root;

        KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Escape: Close(); break;
                case Key.F: _fit = true; Apply(); break;
                case Key.D1 or Key.NumPad1: SetZoom(1); break;
                case Key.OemPlus or Key.Add: ZoomBy(1.25); break;
                case Key.OemMinus or Key.Subtract: ZoomBy(0.8); break;
                default: return;
            }
            e.Handled = true;
        };
        Opened += (_, _) => Apply();
        Closed += (_, _) => _bitmap.Dispose();
    }

    private void SetZoom(double zoom)
    {
        _fit = false;
        _zoom = Math.Clamp(zoom, 0.05, 16);
        Apply();
    }

    private void ZoomBy(double factor) => SetZoom(_zoom * factor);

    /// <summary>Sizes the picture: zoom 1 = one image pixel per screen pixel (display scaling taken into account).</summary>
    private void Apply()
    {
        double scaling = RenderScaling > 0 ? RenderScaling : 1;
        double w = _bitmap.PixelSize.Width / scaling, h = _bitmap.PixelSize.Height / scaling;
        if (_fit)
        {
            Size view = _scroll.Bounds.Size;
            if (view.Width > 0 && view.Height > 0)
                _zoom = Math.Min(1, Math.Min((view.Width - 4) / w, (view.Height - 4) / h));
        }
        _image.Width = Math.Max(1, w * _zoom);
        _image.Height = Math.Max(1, h * _zoom);
        _zoomText.Text = $"{Math.Round(_zoom * 100)} %";
    }

    /// <summary>Grey checkerboard tile, so transparent areas are visible.</summary>
    private static IBrush Checkerboard()
    {
        const int size = 16, half = 8;
        var bitmap = new WriteableBitmap(new PixelSize(size, size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        var pixels = new int[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = ((x < half) ^ (y < half)) ? unchecked((int)0xFFCCCCCC) : unchecked((int)0xFFFFFFFF);
        using (var frame = bitmap.Lock())
            Marshal.Copy(pixels, 0, frame.Address, pixels.Length);
        return new ImageBrush(bitmap)
        {
            TileMode = TileMode.Tile,
            DestinationRect = new RelativeRect(0, 0, size, size, RelativeUnit.Absolute)
        };
    }
}
