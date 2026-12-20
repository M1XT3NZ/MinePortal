using Avalonia;
using Avalonia.Controls;

namespace MinePortal.Controls;

/// <summary>
/// Fills whatever space its parent gives it but asks for none, so a background layer (e.g. a
/// blurred artwork backdrop) never makes a hero section taller than its foreground content.
/// </summary>
public sealed class BackdropPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(availableSize);
        }

        return default;
    }
}
