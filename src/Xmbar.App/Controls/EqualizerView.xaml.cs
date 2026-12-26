using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xmbar.Core;

namespace Xmbar.App.Controls;

/// <summary>The equalizer's ten bands.</summary>
public sealed partial class EqualizerView : UserControl
{
    public static readonly DependencyProperty LevelsProperty = DependencyProperty.Register(
        nameof(Levels),
        typeof(IReadOnlyList<int>),
        typeof(EqualizerView),
        new PropertyMetadata(Array.Empty<int>(), (view, _) => ((EqualizerView)view).ShowLevels())
    );

    private readonly List<EqualizerBand> _bands = [];
    private bool _isShowing;

    public EqualizerView()
    {
        InitializeComponent();
        foreach (var frequency in Equalizer.Frequencies)
        {
            var band = new EqualizerBand(frequency);
            band.Moved += OnMoved;
            Grid.SetColumn(band, _bands.Count);
            Root.ColumnDefinitions.Add(new ColumnDefinition());
            Root.Children.Add(band);
            _bands.Add(band);
        }

        IsEnabled = false; // until the levels are known
    }

    /// <summary>
    /// The headset's, see <see cref="Equalizer.Bands"/>. Empty while they aren't known: the last
    /// ones stay on screen.
    /// </summary>
    public IReadOnlyList<int> Levels
    {
        get => (IReadOnlyList<int>)GetValue(LevelsProperty);
        set => SetValue(LevelsProperty, value);
    }

    private void OnMoved()
    {
        if (!_isShowing)
        {
            Levels = [.. _bands.Select(band => band.Level + Equalizer.FlatLevel)];
        }
    }

    private void ShowLevels()
    {
        if (Levels.Count != _bands.Count)
        {
            return;
        }

        IsEnabled = true;
        _isShowing = true;
        foreach (var (band, level) in _bands.Zip(Levels))
        {
            band.Level = level - Equalizer.FlatLevel;
        }

        _isShowing = false;
    }
}
