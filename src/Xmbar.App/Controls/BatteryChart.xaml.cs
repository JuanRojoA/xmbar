using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Globalization.DateTimeFormatting;
using Xmbar.Common;
using Xmbar.ViewModels;

namespace Xmbar.App.Controls;

/// <summary>
/// The battery over today and the six days before. Solid where it was measured; dashed across
/// the time the headset was off or away, when nobody here knows the level.
/// </summary>
public sealed partial class BatteryChart : UserControl
{
    private const double Top = 8; // where 100% is
    private const double PixelsPerPercent = 0.96;
    private const double Reach = 24; // how far from a reading the pointer still picks it

    private static readonly DateTimeFormatter Clock = new("shorttime"); // 12 or 24 hours, as in Windows

    private readonly List<TextBlock> _dayNames = [];
    private DateTime _start = FirstDay;
    private IReadOnlyList<BatteryReading> _readings = [];

    public BatteryChart()
    {
        InitializeComponent();
        for (var day = 0; day < BatteryHistory.Days; day++)
        {
            var name = new TextBlock { Style = Sample.Style };
            Grid.SetColumn(name, day);
            DayNames.ColumnDefinitions.Add(new ColumnDefinition());
            DayNames.Children.Add(name);
            _dayNames.Add(name);
        }
    }

    /// <summary>The reading under the pointer in words; empty when there's none.</summary>
    public event Action<string>? Pointed;

    /// <summary>Midnight, six days ago.</summary>
    public static DateTime FirstDay => DateTime.Today.AddDays(1 - BatteryHistory.Days);

    /// <param name="readings">Since <see cref="FirstDay"/>, oldest first.</param>
    public void Show(IReadOnlyList<BatteryReading> readings)
    {
        (_start, _readings) = (FirstDay, readings);
        for (var day = 0; day < _dayNames.Count; day++)
        {
            _dayNames[day].Text = NameOf(_start.AddDays(day));
        }

        EmptyText.Visibility = readings.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(this, Summarize(readings));
        Unpoint();
        Draw();
    }

    private static string Summarize(IReadOnlyList<BatteryReading> readings) =>
        readings.Count == 0
            ? "No battery readings yet"
            : $"Battery, last 7 days. Latest {Describe(readings[^1])}. Lowest {Describe(readings.MinBy(r => r.Level))}.";

    private static string Describe(BatteryReading reading)
    {
        var clock = Clock.Format(reading.Time).Replace("\u200e", ""); // it comes with direction marks
        return $"{reading.Level}%, {NameOf(reading.Time.LocalDateTime)} {clock}";
    }

    private static string NameOf(DateTime day) =>
        day.Date == DateTime.Today ? "Today" : day.ToString("ddd", CultureInfo.CurrentCulture);

    private static PolyLineSegment AddLine(PathGeometry geometry, Point start)
    {
        var line = new PolyLineSegment();
        geometry.Figures.Add(new PathFigure { StartPoint = start, Segments = { line } });
        return line;
    }

    private Point PositionOf(BatteryReading reading) =>
        new(
            (reading.Time.LocalDateTime - _start) / TimeSpan.FromDays(BatteryHistory.Days) * Plot.ActualWidth,
            Top + (100 - reading.Level) * PixelsPerPercent
        );

    private void Draw()
    {
        var known = new PathGeometry();
        var unknown = new PathGeometry();
        Point? last = null;
        foreach (var stretch in BatteryHistory.SplitAtGaps(_readings))
        {
            var start = PositionOf(stretch[0]);
            if (last is { } end)
            {
                AddLine(unknown, end).Points.Add(start);
            }

            var line = AddLine(known, start);
            line.Points.Add(new Point(start.X + 0.01, start.Y)); // one reading alone still shows, as a dot
            foreach (var reading in stretch.Skip(1))
            {
                line.Points.Add(PositionOf(reading));
            }

            last = PositionOf(stretch[^1]);
        }

        KnownLine.Data = known;
        UnknownLine.Data = unknown;
    }

    private void Plot_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Unpoint();
        Draw();
    }

    private void Plot_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_readings.Count == 0)
        {
            return;
        }

        var x = e.GetCurrentPoint(Plot).Position.X;
        var nearest = _readings.MinBy(reading => Math.Abs(PositionOf(reading).X - x));
        var position = PositionOf(nearest);
        if (Math.Abs(position.X - x) > Reach)
        {
            Unpoint();
            return;
        }

        PointerShift.X = Math.Round(position.X);
        Canvas.SetTop(PointerDot, position.Y - PointerDot.Height / 2);
        PointerMark.Visibility = Visibility.Visible;
        Pointed?.Invoke(Describe(nearest));
    }

    private void Plot_PointerExited(object sender, PointerRoutedEventArgs e) => Unpoint();

    private void Unpoint()
    {
        if (PointerMark.Visibility == Visibility.Visible)
        {
            PointerMark.Visibility = Visibility.Collapsed;
            Pointed?.Invoke("");
        }
    }
}
