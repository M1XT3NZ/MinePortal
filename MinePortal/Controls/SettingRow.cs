using Avalonia;
using Avalonia.Controls;

namespace MinePortal.Controls;

/// <summary>
/// One line of a settings card: title + description on the left, the editing control
/// (the row's <see cref="ContentControl.Content"/>) on the right. Template lives in Styles/Controls.axaml.
/// </summary>
public sealed class SettingRow : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<SettingRow, string?>(nameof(Title));

    public static readonly StyledProperty<string?> DescriptionProperty =
        AvaloniaProperty.Register<SettingRow, string?>(nameof(Description));

    public static readonly StyledProperty<bool> StackedProperty =
        AvaloniaProperty.Register<SettingRow, bool>(nameof(Stacked));

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>When true the control sits under the text instead of beside it (wide inputs).</summary>
    public bool Stacked
    {
        get => GetValue(StackedProperty);
        set => SetValue(StackedProperty, value);
    }
}
