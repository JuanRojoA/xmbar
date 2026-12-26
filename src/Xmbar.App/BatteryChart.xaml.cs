using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Globalization.DateTimeFormatting;

namespace Xmbar.App;

/// <summary>
/// The battery over today and the six days before. Solid where it was measured; dashed across
/// the time the headset was off or away, when nobody here knows the level.
/// </summary>
public sealed partial class BatteryChart : UserControl
{
    const int Days = 7;
    const double Reach = 24; // how far from a reading the pointer still picks it

    static readonly DateTimeFormatter Clock = new("shorttime"); // 12 or 24 hours, as in Windows

    DateTime _start = FirstDay;
    List<BatteryReading> _readings = [];

    public BatteryChart()
    {
        InitializeComponent();
        for (var i = 0; i < Days; i++)
        {
            DayNames.ColumnDefinitions.Add(new ColumnDefinition());
            var name = new TextBlock { Style = Sample.Style };
            Grid.SetColumn(name, i);
            DayNames.Children.Add(name);
        }
    }

    /// <summary>The reading under the pointer, in words; empty when there's none.</summary>
    public event Action<string>? Pointing;

    /// <summary>Midnight, six days ago.</summary>
    public static DateTime FirstDay => DateTime.Today.AddDays(1 - Days);

    /// <param name="readings">Since <see cref="FirstDay"/>, oldest first.</param>
    public void Show(List<BatteryReading> readings)
    {
        (_start, _readings) = (FirstDay, readings);
        for (var i = 0; i < Days; i++) ((TextBlock)DayNames.Children[i]).Text = DayName(_start.AddDays(i));
        EmptyText.Visibility = readings.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(this, readings.Count == 0 ? "No battery readings yet"
            : $"Battery, last 7 days. Latest {Describe(readings[^1])}. Lowest {Describe(readings.MinBy(r => r.Level))}.");
        Unpoint();
        Draw();
    }

    static string DayName(DateTime day) => day.Date == DateTime.Today ? "Today" : day.ToString("ddd");
    static string Describe(BatteryReading r) => $"{r.Level}%, {DayName(r.Time)} {Clock.Format(r.Time).Replace("\u200e", "")}";

    Point At(BatteryReading r) => new((r.Time - _start).TotalDays / Days * Plot.ActualWidth, 8 + (100 - r.Level) * 0.96);

    void Draw()
    {
        if (Plot.ActualWidth == 0) return;
        var (known, unknown) = (new PathGeometry(), new PathGeometry());
        PolyLineSegment? line = null;
        for (var i = 0; i < _readings.Count; i++)
        {
            var point = At(_readings[i]);
            if (line is null || (_readings[i].Time - _readings[i - 1].Time).TotalSeconds > BatteryFile.GapSeconds)
            {
                if (i > 0) Start(unknown, At(_readings[i - 1])).Points.Add(point);
                line = Start(known, point);
                line.Points.Add(new Point(point.X + 0.01, point.Y)); // one reading alone still shows, as a dot
            }
            else line.Points.Add(point);
        }
        (Known.Data, Unknown.Data) = (known, unknown);

        static PolyLineSegment Start(PathGeometry geometry, Point from)
        {
            var segment = new PolyLineSegment();
            geometry.Figures.Add(new PathFigure { StartPoint = from, IsFilled = false, Segments = { segment } });
            return segment;
        }
    }

    void Plot_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Unpoint();
        Draw();
    }

    void Plot_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var x = e.GetCurrentPoint(Plot).Position.X;
        if (_readings.Count == 0) return;
        var nearest = _readings.MinBy(r => Math.Abs(At(r).X - x));
        var point = At(nearest);
        if (Math.Abs(point.X - x) > Reach) { Unpoint(); return; }
        PointedShift.X = Math.Round(point.X);
        Canvas.SetTop(Dot, point.Y - 5);
        Pointed.Visibility = Visibility.Visible;
        Pointing?.Invoke(Describe(nearest));
    }

    void Plot_PointerExited(object sender, PointerRoutedEventArgs e) => Unpoint();

    void Unpoint()
    {
        if (Pointed.Visibility == Visibility.Collapsed) return;
        Pointed.Visibility = Visibility.Collapsed;
        Pointing?.Invoke("");
    }
}
