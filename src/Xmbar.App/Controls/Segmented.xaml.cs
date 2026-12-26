using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Xmbar.App.Animation;

namespace Xmbar.App.Controls;

/// <summary>A few choices in a row; a thumb slides to the selected one.</summary>
public sealed partial class Segmented : UserControl
{
    public static readonly DependencyProperty SelectedIndexProperty = DependencyProperty.Register(
        nameof(SelectedIndex),
        typeof(int),
        typeof(Segmented),
        new PropertyMetadata(-1, (segmented, _) => ((Segmented)segmented).ShowSelection())
    );

    private readonly List<RadioButton> _buttons = [];

    public Segmented() => InitializeComponent();

    /// <summary>-1 for none.</summary>
    public int SelectedIndex
    {
        get => (int)GetValue(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    public IReadOnlyList<string> Labels
    {
        get;
        set
        {
            if (value.SequenceEqual(field))
            {
                return;
            }

            field = value;
            if (value.Count != _buttons.Count)
            {
                Build(value.Count);
                ShowSelection();
            }

            foreach (var (button, label) in _buttons.Zip(value))
            {
                ((TextBlock)button.Content).Text = label;
                AutomationProperties.SetName(button, label);
            }
        }
    } = [];

    /// <summary>The choice that gets the focus: the control is one tab stop, and arrows move within it.</summary>
    private int TabStop => Math.Max(0, SelectedIndex);

    public void FocusSelected()
    {
        if (_buttons.Count > 0)
        {
            _buttons[TabStop].Focus(FocusState.Pointer); // without a ring until a key is pressed
        }
    }

    private void Build(int count)
    {
        foreach (var button in _buttons)
        {
            Track.Children.Remove(button);
        }

        _buttons.Clear();
        Track.ColumnDefinitions.Clear();
        for (var i = 0; i < count; i++)
        {
            var button = new RadioButton
            {
                Style = Sample.Style, // looked up in Resources, a style can't be cast in the AOT build
                Content = new TextBlock { Style = SampleLabel.Style },
            };
            var index = i;
            button.Click += (_, _) => SelectedIndex = index;
            Grid.SetColumn(button, i);
            Track.ColumnDefinitions.Add(new ColumnDefinition());
            Track.Children.Add(button);
            _buttons.Add(button);
        }
    }

    private void ShowSelection()
    {
        for (var i = 0; i < _buttons.Count; i++)
        {
            _buttons[i].IsChecked = i == SelectedIndex;
            _buttons[i].IsTabStop = i == TabStop;
        }

        var hadThumb = Thumb.Visibility == Visibility.Visible; // or there's nothing to slide from
        Thumb.Visibility = SelectedIndex < 0 ? Visibility.Collapsed : Visibility.Visible;
        MoveThumb(slide: hadThumb && Motion.IsWantedFor(this));
    }

    private void MoveThumb(bool slide)
    {
        if (SelectedIndex < 0 || _buttons.Count == 0)
        {
            return;
        }

        var width = Math.Max(0, Track.ActualWidth - Track.Padding.Left - Track.Padding.Right);
        ThumbSlide.To = SelectedIndex * width / _buttons.Count;
        ThumbStoryboard.Begin();
        if (!slide)
        {
            ThumbStoryboard.SkipToFill();
        }
    }

    private void Track_SizeChanged(object sender, SizeChangedEventArgs e) => MoveThumb(slide: false);

    private void Track_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var step = e.Key switch
        {
            VirtualKey.Left or VirtualKey.Up => -1,
            VirtualKey.Right or VirtualKey.Down => 1,
            _ => 0,
        };
        if (step == 0)
        {
            return;
        }

        e.Handled = true;
        SelectedIndex = (TabStop + step + _buttons.Count) % _buttons.Count;
        _buttons[TabStop].Focus(FocusState.Keyboard);
    }
}
