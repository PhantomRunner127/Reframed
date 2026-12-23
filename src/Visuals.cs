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

    static Border Frame(double size, double angle, double opacity, Thickness margin) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 5),
        BorderThickness = new Thickness(size / 11),
        BorderBrush = Brushes.White,
        Opacity = opacity,
        Margin = margin,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Top,
        RenderTransform = new RotateTransform(angle),
    };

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

    static Border Chip(string text, string background) => new()
    {
        Background = Brush.Parse(background),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(12, 4),
        Child = Text(text, 13, FontWeight.Bold),
    };

    public static Control Tile(Mod mod, string? installed, bool update, Bitmap? art, int downloads)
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
            panel.Children.Add(Frame(120, -16, 0.16, new Thickness(0, 22, -20, 0)));
            panel.Children.Add(Frame(120, 8, 0.28, new Thickness(0, 58, 14, 0)));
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

        if (installed is null) return panel;

        var ribbon = Text(update ? "UPDATE" : "INSTALLED", 11, FontWeight.Black);
        ribbon.TextAlignment = TextAlignment.Center;
        panel.Children.Add(new Border
        {
            Background = Brush.Parse(update ? "#1A9FFF" : "#5BA32B"),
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

    public static Control Banner(Mod mod, string? installed, bool update, Bitmap? art, int downloads)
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
            panel.Children.Add(Frame(230, -16, 0.14, new Thickness(0, -10, 170, 0)));
            panel.Children.Add(Frame(230, 8, 0.24, new Thickness(0, 55, 70, 0)));
        }
        panel.Children.Add(new Border
        {
            Background = Linear(At(0, 0), At(1, 0),
                Color.Parse("#E6121316"), Color.Parse("#99121316"), Color.Parse("#00121316")),
        });

        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        chips.Children.Add(Chip(mod.Category.ToUpperInvariant(), "#33FFFFFF"));
        if (installed is not null)
            chips.Children.Add(Chip(update ? "UPDATE AVAILABLE" : "INSTALLED", update ? "#1A9FFF" : "#5BA32B"));

        var summary = Text(mod.Summary, 17, FontWeight.Normal, "#DCE6EE");
        summary.MaxLines = 2;
        summary.TextTrimming = TextTrimming.CharacterEllipsis;
        var name = Text("", 42, FontWeight.Black);
        Title(name, mod);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;

        panel.Children.Add(new StackPanel
        {
            Margin = new Thickness(32, 0, 32, 24),
            MaxWidth = 640,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { chips, name, summary, Text($"by {mod.Author}  ·  v{mod.Version}" + (downloads >= 0 ? $"  ·  {Downloads.Label(downloads)}" : ""), 13, FontWeight.SemiBold, "#8FA3B5") },
        });
        return panel;
    }
}
