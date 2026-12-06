using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using CodexBar.Windows.Platform;

namespace CodexBar.Windows.Menu;

/// Rounded menu surface with its own shadow. DWM only offers an 8px corner, smaller than the Mac menu's, so the
/// menu windows are layered and draw the material themselves; the window extends `ShadowMargin` past the surface.
public sealed class FlyoutSurface : Grid
{
    public const double ShadowMargin = 18;
    public const double CornerRadiusValue = 14;

    private readonly Border shadow;
    private readonly Border surface;

    public FlyoutSurface(Thickness padding)
    {
        this.Margin = new Thickness(ShadowMargin);
        var radius = new CornerRadius(CornerRadiusValue);
        this.shadow = new Border { CornerRadius = radius, IsHitTestVisible = false };
        this.surface = new Border { CornerRadius = radius, BorderThickness = new Thickness(1), Padding = padding };
        this.surface.SizeChanged += (_, args) => this.surface.Clip = new RectangleGeometry(
            new Rect(args.NewSize), CornerRadiusValue, CornerRadiusValue);
        this.Children.Add(this.shadow);
        this.Children.Add(this.surface);
        this.Apply(Palette.Current);
    }

    public UIElement? Content
    {
        get => this.surface.Child;
        set => this.surface.Child = value;
    }

    public void Apply(Palette palette)
    {
        var tint = Palette.Brush(palette.MenuBackground);
        this.surface.Background = tint;
        this.surface.BorderBrush = Palette.Brush(palette.MenuBorder);
        this.shadow.Background = tint;
        this.shadow.Effect = new DropShadowEffect
        {
            BlurRadius = 26,
            ShadowDepth = 6,
            Direction = 270,
            Color = Colors.Black,
            Opacity = palette.IsDark ? 0.5 : 0.22,
            RenderingBias = RenderingBias.Quality,
        };
    }
}
