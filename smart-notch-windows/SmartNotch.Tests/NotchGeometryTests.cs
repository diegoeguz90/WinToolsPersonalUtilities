using System.Drawing;
using SmartNotch.Core;
using Xunit;

namespace SmartNotch.Tests;

public sealed class NotchGeometryTests
{
    [Fact]
    public void CollapsedContentSize_IncludesWingsOnlyWhenActive()
    {
        var metrics = NotchMetrics.Measure();
        var withoutWings = metrics.CollapsedContentSize(hasActiveWings: false);
        var withWings = metrics.CollapsedContentSize(hasActiveWings: true);

        Assert.Equal(metrics.NotchSize.Width, withoutWings.Width);
        Assert.Equal(metrics.NotchSize.Width + (metrics.WingWidth * 2), withWings.Width);
        Assert.Equal(metrics.NotchSize.Height, withWings.Height);
    }

    [Fact]
    public void WindowRectForScreen_CentersHorizontallyAtTopWithDpiScaling()
    {
        var metrics = NotchMetrics.Measure();
        var bounds = new Rectangle(1920, 0, 3840, 2160);

        var rect = metrics.WindowRectForScreen(bounds, dpiScale: 2.0, isExpanded: true, hasActiveWings: false);

        // 1920px / 2.0 = 960 DIP left, 3840px / 2.0 = 1920 DIP width
        double expectedWidth = metrics.WindowExpandedSize.Width;
        double expectedX = 960 + ((1920 - expectedWidth) / 2.0);

        Assert.Equal(expectedX, rect.X, precision: 3);
        Assert.Equal(0, rect.Y, precision: 3);
        Assert.Equal(expectedWidth, rect.Width, precision: 3);
    }
}
