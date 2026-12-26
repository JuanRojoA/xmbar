using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Xmbar.App.Controls;

/// <summary>
/// A setting: its name on the left, the control that changes it on the right. Screen readers get
/// the name with the control. The looks are in SettingRow.xaml.
/// </summary>
public sealed partial class SettingRow : ContentControl
{
    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
        nameof(Header),
        typeof(string),
        typeof(SettingRow),
        new PropertyMetadata("", (row, _) => ((SettingRow)row).NameContent())
    );

    public string Header
    {
        get => (string)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        NameContent();
    }

    private void NameContent()
    {
        if (Content is Control control)
        {
            AutomationProperties.SetName(control, Header);
        }
    }
}
