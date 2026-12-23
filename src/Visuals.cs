using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Reframed;

static class Visuals
{
    static Color[] Palette(Mod mod)
    {
        if (mod.Gradient is { } custom) return custom.Select(Color.Parse).ToArray();
        var hue = mod.Id.Aggregate(0, (h, c) => (h * 31 + c) % 360);
        return [new HslColor(1, hue, 0.55, 0.38).ToRgb(), new HslColor(1, (hue + 40) % 360, 0.60, 0.14).ToRgb()];
    }

    static RelativePoint At(double x, double y) => new(x, y, RelativeUnit.Relative);

    static LinearGradientBrush Linear(RelativePoint start, RelativePoint end, params Color[] colors)
    {
        var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        for (var i = 0; i < colors.Length; i++)
            brush.GradientStops.Add(new GradientStop(colors[i], (double)i / (colors.Length - 1)));
        return brush;
    }

    public static IBrush Gradient(Mod mod) => Linear(At(0, 0), At(1, 1), Palette(mod));

    static Color Fade(Color c, byte alpha) => new(alpha, c.R, c.G, c.B);

    public static Control Ambient(Mod mod)
    {
        var color = Palette(mod)[0];
        return new Border
        {
            Background = new RadialGradientBrush
            {
                Center = At(0.3, 0.2),
                GradientOrigin = At(0.3, 0.2),
                RadiusX = new RelativeScalar(0.75, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(0.75, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Fade(color, 0x70), 0),
                    new GradientStop(Fade(color, 0x28), 0.55),
                    new GradientStop(Fade(color, 0), 1),
                },
            },
        };
    }

    static Avalonia.Controls.Shapes.Path CategoryIcon(string category, double size) => new()
    {
        Data = Geometry.Parse(category switch
        {
            "Comfort" => "M12,21.35L10.55,20.03C5.4,15.36 2,12.27 2,8.5C2,5.41 4.42,3 7.5,3C9.24,3 10.91,3.81 12,5.08C13.09,3.81 14.76,3 16.5,3C19.58,3 22,5.41 22,8.5C22,12.27 18.6,15.36 13.45,20.03L12,21.35Z",
            "Games" => "M7,6H17A6,6 0 0,1 23,12A6,6 0 0,1 17,18C15.22,18 13.63,17.23 12.53,16H11.47C10.37,17.23 8.78,18 7,18A6,6 0 0,1 1,12A6,6 0 0,1 7,6M6,9V11H4V13H6V15H8V13H10V11H8V9H6M15.5,12A1.5,1.5 0 0,0 14,13.5A1.5,1.5 0 0,0 15.5,15A1.5,1.5 0 0,0 17,13.5A1.5,1.5 0 0,0 15.5,12M18.5,9A1.5,1.5 0 0,0 17,10.5A1.5,1.5 0 0,0 18.5,12A1.5,1.5 0 0,0 20,10.5A1.5,1.5 0 0,0 18.5,9Z",
            "Tracking" => "M12,8A4,4 0 0,1 16,12A4,4 0 0,1 12,16A4,4 0 0,1 8,12A4,4 0 0,1 12,8M3.05,13H1V11H3.05C3.5,6.83 6.83,3.5 11,3.05V1H13V3.05C17.17,3.5 20.5,6.83 20.95,11H23V13H20.95C20.5,17.17 17.17,20.5 13,20.95V23H11V20.95C6.83,20.5 3.5,17.17 3.05,13M12,5A7,7 0 0,0 5,12A7,7 0 0,0 12,19A7,7 0 0,0 19,12A7,7 0 0,0 12,5Z",
            "Utilities" => "M22.7,19L13.6,9.9C14.5,7.6 14,4.9 12.1,3C10.1,1 7.1,0.6 4.7,1.7L9,6L6,9L1.6,4.7C0.4,7.1 0.9,10.1 2.9,12.1C4.8,14 7.5,14.5 9.8,13.6L18.9,22.7C19.3,23.1 19.9,23.1 20.3,22.7L22.6,20.4C23.1,20 23.1,19.3 22.7,19Z",
            "Video" => "M17,10.5V7A1,1 0 0,0 16,6H4A1,1 0 0,0 3,7V17A1,1 0 0,0 4,18H16A1,1 0 0,0 17,17V13.5L21,17.5V6.5L17,10.5Z",
            "Visuals" => "M12,9A3,3 0 0,0 9,12A3,3 0 0,0 12,15A3,3 0 0,0 15,12A3,3 0 0,0 12,9M12,17A5,5 0 0,1 7,12A5,5 0 0,1 12,7A5,5 0 0,1 17,12A5,5 0 0,1 12,17M12,4.5C7,4.5 2.73,7.61 1,12C2.73,16.39 7,19.5 12,19.5C17,19.5 21.27,16.39 23,12C21.27,7.61 17,4.5 12,4.5Z",
            _ => "M20.5,11H19V7C19,5.89 18.1,5 17,5H13V3.5A2.5,2.5 0 0,0 10.5,1A2.5,2.5 0 0,0 8,3.5V5H4A2,2 0 0,0 2,7V10.8H3.5C5,10.8 6.2,12 6.2,13.5C6.2,15 5,16.2 3.5,16.2H2V20A2,2 0 0,0 4,22H7.8V20.5C7.8,19 9,17.8 10.5,17.8C12,17.8 13.2,19 13.2,20.5V22H17A2,2 0 0,0 19,20V16H20.5A2.5,2.5 0 0,0 23,13.5A2.5,2.5 0 0,0 20.5,11Z",
        }),
        Fill = Brushes.White,
        Stretch = Stretch.Uniform,
        Width = size,
        Height = size,
    };

    static IEnumerable<Control> IconArt(Mod mod, double size, Thickness margin, HorizontalAlignment across,
        VerticalAlignment down)
    {
        yield return new Border
        {
            Background = new RadialGradientBrush
            {
                Center = At(0.2, 0.1),
                GradientOrigin = At(0.2, 0.1),
                RadiusX = new RelativeScalar(0.9, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(0.7, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#30FFFFFF"), 0),
                    new GradientStop(Color.Parse("#00FFFFFF"), 1),
                },
            },
        };

        var watermark = CategoryIcon(mod.Category, size);
        watermark.Opacity = 0.24;
        watermark.HorizontalAlignment = across;
        watermark.VerticalAlignment = down;
        watermark.Margin = margin;
        yield return watermark;
    }

    static TextBlock Text(string text, double size, FontWeight weight, string color = "#FFFFFF") => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = Brush.Parse(color),
        TextWrapping = TextWrapping.Wrap,
    };

    public static void Title(TextBlock block, Mod mod)
    {
        block.Inlines?.Clear();
        var branded = mod.Id == "reframed";
        block.FontStyle = branded ? FontStyle.Italic : FontStyle.Normal;
        block.Padding = new Thickness(0, 0, branded ? block.FontSize / 4 : 0, 0);
        if (!branded)
        {
            block.Text = mod.Name;
            return;
        }
        block.Text = null;
        var accent = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(block.FontSize * 1.5, block.FontSize, RelativeUnit.Absolute),
            GradientStops =
            {
                new GradientStop(Color.Parse("#35E0FF"), 0),
                new GradientStop(Color.Parse("#B46CFF"), 1),
            },
        };
        block.Inlines!.Add(new Run("RE") { Foreground = accent });
        block.Inlines.Add(new Run("FRAMED") { Foreground = Brushes.White });
    }

    public static Control Tile(Mod mod, string? installed, bool update, Bitmap? art, int downloads,
        bool broken, bool fresh, bool favorite)
    {
        var panel = new Panel { ClipToBounds = true };
        if (art is not null)
        {
            var cover = new Image { Source = art, Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapInterpolationMode(cover, BitmapInterpolationMode.HighQuality);
            panel.Children.Add(cover);
        }
        else
        {
            panel.Children.Add(new Border { Background = Gradient(mod) });
            panel.Children.AddRange(IconArt(mod, 88, new Thickness(0, 46, 0, 0), HorizontalAlignment.Center,
                VerticalAlignment.Top));
        }

        panel.Children.Add(new Border
        {
            Background = Linear(At(0, 0.55), At(0, 1), Color.Parse("#00000000"), Color.Parse("#B8000000")),
        });
        var name = Text("", 21, FontWeight.Black);
        Title(name, mod);
        var author = Text(mod.Author, 13, FontWeight.SemiBold, "#C6D4DF");
        author.TextWrapping = TextWrapping.NoWrap;
        author.TextTrimming = TextTrimming.CharacterEllipsis;
        var details = new StackPanel
        {
            Margin = new Thickness(14, 0, 14, 14),
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { name, author },
        };
        panel.Children.Add(details);
        if (downloads >= 0)
        {
            var count = Text($"↓ {downloads:N0}", 12, FontWeight.SemiBold, "#8FA3B5");
            count.HorizontalAlignment = HorizontalAlignment.Right;
            count.VerticalAlignment = VerticalAlignment.Bottom;
            count.Margin = new Thickness(0, 0, 12, 14);
            author.Margin = new Thickness(0, 0, 40, 0);
            panel.Children.Add(count);
        }

        if (favorite)
        {
            var star = Text("★", 24, FontWeight.Black, "#FFD24A");
            star.HorizontalAlignment = HorizontalAlignment.Right;
            star.VerticalAlignment = VerticalAlignment.Top;
            star.Margin = new Thickness(0, 6, 10, 0);
            panel.Children.Add(star);
        }

        var label = broken ? "BROKEN" : installed is not null ? update ? "UPDATE" : "INSTALLED" : fresh ? "NEW" : null;
        if (label is null) return panel;

        var ribbon = Text(label, 11, FontWeight.Black);
        ribbon.TextAlignment = TextAlignment.Center;
        panel.Children.Add(new Border
        {
            Background = Brush.Parse(broken ? "#D64535" : update ? "#1A9FFF" : installed is null ? "#8B46D6" : "#5BA32B"),
            Width = 150,
            Padding = new Thickness(0, 4),
            Margin = new Thickness(-42, 22, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = new RotateTransform(-45),
            Child = ribbon,
        });
        return panel;
    }

    public static Control Banner(Mod mod, Bitmap? art, int downloads)
    {
        var panel = new Panel { ClipToBounds = true };
        panel.Children.Add(new Border
        {
            Background = art is null ? Gradient(mod) : new SolidColorBrush(Palette(mod)[0]),
        });
        if (art is not null)
        {
            var picture = new Image
            {
                Source = art, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Right,
                OpacityMask = new LinearGradientBrush
                {
                    StartPoint = At(0, 0),
                    EndPoint = At(1, 0),
                    GradientStops =
                    {
                        new GradientStop(Colors.Transparent, 0),
                        new GradientStop(Colors.Black, 0.35),
                    },
                },
            };
            RenderOptions.SetBitmapInterpolationMode(picture, BitmapInterpolationMode.HighQuality);
            panel.Children.Add(picture);
        }
        else
        {
            panel.Children.AddRange(IconArt(mod, 80, new Thickness(0, 0, 56, 0), HorizontalAlignment.Right,
                VerticalAlignment.Center));
        }
        panel.Children.Add(new Border
        {
            Background = Linear(At(0, 0), At(1, 0),
                Color.Parse("#E6121316"), Color.Parse("#99121316"), Color.Parse("#00121316")),
        });

        var summary = Text(mod.Summary, 17, FontWeight.Normal, "#DCE6EE");
        summary.MaxLines = 1;
        summary.TextWrapping = TextWrapping.NoWrap;
        summary.TextTrimming = TextTrimming.CharacterEllipsis;
        var name = Text("", 42, FontWeight.Black);
        Title(name, mod);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;

        panel.Children.Add(new StackPanel
        {
            Margin = new Thickness(32, 0),
            MaxWidth = 760,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { name, summary, Text($"by {mod.Author}  ·  v{mod.Version}" + (downloads >= 0 ? $"  ·  {Downloads.Label(downloads)}" : ""), 13, FontWeight.SemiBold, "#8FA3B5") },
        });
        return panel;
    }
}
