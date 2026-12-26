using Microsoft.UI.Xaml.Controls;

namespace Xmbar.App;

/// <summary>The ten bands. Levels are the headset's: 0 to 12, 6 is flat.</summary>
public sealed partial class EqualizerView : UserControl
{
    const int Flat = 6;
    static readonly string[] Names = ["31", "63", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"];

    readonly EqualizerBand[] _bands = new EqualizerBand[Names.Length];
    bool _showing;

    public EqualizerView()
    {
        InitializeComponent();
        for (var i = 0; i < _bands.Length; i++)
        {
            var name = Names[i];
            var band = _bands[i] = new EqualizerBand(name, name.EndsWith('k') ? $"{name[..^1]} kilohertz" : $"{name} hertz");
            band.Moved += () => { if (!_showing) Changed?.Invoke([.. _bands.Select(b => b.Value + Flat)]); };
            Root.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(band, i);
            Root.Children.Add(band);
        }
        IsEnabled = false; // until the levels are known
    }

    /// <summary>All levels, when someone moves one.</summary>
    public event Action<int[]>? Changed;

    public bool IsFlat => _bands.All(b => b.Value == 0);

    public void Show(int[] levels)
    {
        if (levels.Length != _bands.Length) return;
        IsEnabled = true;
        _showing = true;
        for (var i = 0; i < _bands.Length; i++) _bands[i].Value = levels[i] - Flat;
        _showing = false;
    }
}
