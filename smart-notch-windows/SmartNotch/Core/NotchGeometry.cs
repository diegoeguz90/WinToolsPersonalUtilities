using System.Drawing;

namespace SmartNotch.Core;

public readonly record struct NotchSize(double Width, double Height);

public readonly record struct NotchRect(double X, double Y, double Width, double Height);

/// <summary>
/// Métricas calculadas para la píldora de la Isla Dinámica en Windows 11 (unidades DIP de WPF).
/// </summary>
public sealed record NotchMetrics(
    NotchSize NotchSize,
    double WingWidth,
    double TopOffset,
    NotchSize ExpandedSize,
    NotchSize WindowExpandedSize)
{
    public static readonly NotchSize DefaultExpandedSize = new(572, 212);
    public const double ShadowPadding = 24;

    public NotchSize CollapsedContentSize(bool hasActiveWings)
    {
        double extraWidth = hasActiveWings ? (WingWidth * 2) : 0;
        return new NotchSize(NotchSize.Width + extraWidth, NotchSize.Height);
    }

    public static NotchMetrics Measure()
    {
        var baseSize = new NotchSize(192, 32);
        var expanded = DefaultExpandedSize;
        return new NotchMetrics(
            NotchSize: baseSize,
            WingWidth: 44,
            TopOffset: 6,
            ExpandedSize: expanded,
            WindowExpandedSize: new NotchSize(
                expanded.Width + (ShadowPadding * 2),
                expanded.Height + ShadowPadding + 8));
    }

    /// <summary>
    /// Calcula el rectángulo de la ventana WPF en DIPs (origen arriba-izquierda) centrado arriba en la pantalla dada.
    /// </summary>
    public NotchRect WindowRectForScreen(Rectangle physicalBounds, double dpiScale, bool isExpanded, bool hasActiveWings)
    {
        double scale = dpiScale > 0 ? dpiScale : 1.0;
        double screenLeftDip = physicalBounds.Left / scale;
        double screenTopDip = physicalBounds.Top / scale;
        double screenWidthDip = physicalBounds.Width / scale;

        NotchSize size;
        if (isExpanded)
        {
            size = WindowExpandedSize;
        }
        else
        {
            var collapsed = CollapsedContentSize(hasActiveWings);
            size = new NotchSize(collapsed.Width + 16, collapsed.Height + TopOffset + 10);
        }

        double originX = screenLeftDip + ((screenWidthDip - size.Width) / 2.0);
        double originY = screenTopDip;
        return new NotchRect(originX, originY, size.Width, size.Height);
    }
}
