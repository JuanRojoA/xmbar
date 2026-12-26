using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Xmbar.App;

/// <summary>A few choices in a row; a thumb slides to the selected one.</summary>
public sealed partial class Segmented : UserControl
{
    RadioButton[] _buttons = [];
    TextBlock[] _labels = [];
    int _selected = -1;

    public Segmented() => InitializeComponent();

    /// <summary>The choice someone clicked or moved to. Selecting it is up to the owner, through <see cref="Show"/>.</summary>
    public event Action<int>? Picked;

    public void SetItems(params IReadOnlyList<string> names)
    {
        if (names.Count != _buttons.Length) Build(names.Count);
        for (var i = 0; i < names.Count; i++)
        {
            _labels[i].Text = names[i];
            AutomationProperties.SetName(_buttons[i], names[i]);
        }
    }

    void Build(int count)
    {
        foreach (var old in _buttons) Track.Children.Remove(old);
        Track.ColumnDefinitions.Clear();
        (_buttons, _labels) = (new RadioButton[count], new TextBlock[count]);
        for (var i = 0; i < count; i++)
        {
            Track.ColumnDefinitions.Add(new ColumnDefinition());
            _labels[i] = new TextBlock { Margin = new Thickness(8, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
            // Looked up in Resources, the style can't be cast in the AOT build.
            var button = new RadioButton { Style = Sample.Style, Content = _labels[i] };
            var index = i;
            button.Click += (_, _) => Picked?.Invoke(index);
            Grid.SetColumn(button, i);
            Track.Children.Add(button);
            _buttons[i] = button;
        }
    }

    /// <summary>Selects a choice; -1 for none.</summary>
    public void Show(int selected, bool animate)
    {
        for (var i = 0; i < _buttons.Length; i++)
        {
            _buttons[i].IsChecked = i == selected;
            _buttons[i].IsTabStop = i == Math.Max(0, selected);
        }
        _selected = selected;
        // Nothing to slide from before the first choice is known.
        var slide = animate && Tween.Enabled && Thumb.Visibility == Visibility.Visible;
        Thumb.Visibility = selected < 0 ? Visibility.Collapsed : Visibility.Visible;
        if (selected >= 0) MoveThumb(slide);
    }

    void MoveThumb(bool slide)
    {
        var x = _selected * Math.Max(0, Track.ActualWidth - Track.Padding.Left - Track.Padding.Right) / _buttons.Length;
        if (ThumbSlide.To == x) return;
        ThumbSlide.To = x;
        ThumbStoryboard.Begin();
        if (!slide) ThumbStoryboard.SkipToFill();
    }

    void Track_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_selected >= 0) MoveThumb(slide: false);
    }

    public void FocusSelected(FocusState state)
    {
        if (_buttons.Length > 0) _buttons[Math.Max(0, _selected)].Focus(state);
    }

    void Track_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var step = e.Key switch
        {
            VirtualKey.Left or VirtualKey.Up => -1,
            VirtualKey.Right or VirtualKey.Down => 1,
            _ => 0,
        };
        if (step == 0) return;
        e.Handled = true;
        var next = (Math.Max(0, _selected) + step + _buttons.Length) % _buttons.Length;
        Picked?.Invoke(next);
        _buttons[next].Focus(FocusState.Keyboard);
    }
}
