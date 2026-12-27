using System.Windows;
using System.Windows.Media;

namespace RicoRecovery.App.Controls;

public sealed class SectorMap : FrameworkElement
{
    private const double Cell = 10;
    private const double Gap = 3;

    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(
        nameof(Percent),
        typeof(double),
        typeof(SectorMap),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Percent
    {
        get => (double)GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var columns = (int)((ActualWidth + Gap) / (Cell + Gap));
        var rows = (int)((ActualHeight + Gap) / (Cell + Gap));

        if (columns <= 0 || rows <= 0)
        {
            return;
        }

        var read = Lookup("AccentBrush", Brushes.CornflowerBlue);
        var head = Lookup("PrimaryTextBrush", Brushes.White);
        var unread = Lookup("TrackBrush", Brushes.DimGray);
        var total = columns * rows;
        var share = double.IsFinite(Percent) ? Math.Clamp(Percent, 0, 100) / 100 : 0;
        var filled = (int)(share * total);

        for (var index = 0; index < total; index++)
        {
            var brush = index < filled ? read : index == filled && filled > 0 ? head : unread;
            var area = new Rect(index % columns * (Cell + Gap), index / columns * (Cell + Gap), Cell, Cell);

            drawingContext.DrawRoundedRectangle(brush, null, area, 2, 2);
        }
    }

    private Brush Lookup(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;
}
