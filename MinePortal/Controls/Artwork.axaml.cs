using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace MinePortal.Controls;

/// <summary>
/// Pack / account artwork with a generated fallback. When <see cref="Source"/> is null the
/// control paints a deterministic gradient (keyed by <see cref="Initials"/>) with a monogram,
/// so every instance has a recognisable tile even before icons load.
/// </summary>
public partial class Artwork : UserControl
{
    public static readonly StyledProperty<IImage?> SourceProperty =
        AvaloniaProperty.Register<Artwork, IImage?>(nameof(Source));

    public static readonly StyledProperty<string?> InitialsProperty =
        AvaloniaProperty.Register<Artwork, string?>(nameof(Initials));

    public static readonly StyledProperty<Stretch> StretchProperty =
        AvaloniaProperty.Register<Artwork, Stretch>(nameof(Stretch), Stretch.UniformToFill);

    public static readonly StyledProperty<double> InitialsFontSizeProperty =
        AvaloniaProperty.Register<Artwork, double>(nameof(InitialsFontSize), 26);

    private static readonly (Color From, Color To)[] Palettes =
    [
        (Color.Parse("#7C3AED"), Color.Parse("#4F46E5")),
        (Color.Parse("#0EA5E9"), Color.Parse("#6366F1")),
        (Color.Parse("#10B981"), Color.Parse("#0E7490")),
        (Color.Parse("#F59E0B"), Color.Parse("#DC2626")),
        (Color.Parse("#EC4899"), Color.Parse("#7C3AED")),
        (Color.Parse("#14B8A6"), Color.Parse("#15803D")),
        (Color.Parse("#F97316"), Color.Parse("#BE185D")),
        (Color.Parse("#6366F1"), Color.Parse("#0891B2")),
    ];

    public Artwork()
    {
        InitializeComponent();
        Refresh();
    }

    public IImage? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public string? Initials
    {
        get => GetValue(InitialsProperty);
        set => SetValue(InitialsProperty, value);
    }

    public Stretch Stretch
    {
        get => GetValue(StretchProperty);
        set => SetValue(StretchProperty, value);
    }

    public double InitialsFontSize
    {
        get => GetValue(InitialsFontSizeProperty);
        set => SetValue(InitialsFontSizeProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty
            || change.Property == InitialsProperty
            || change.Property == StretchProperty
            || change.Property == InitialsFontSizeProperty
            || change.Property == CornerRadiusProperty)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        if (Surface is null)
        {
            return;
        }

        var hasSource = Source is not null;
        Surface.CornerRadius = CornerRadius;
        ArtImage.Source = Source;
        ArtImage.Stretch = Stretch;
        ArtImage.IsVisible = hasSource;
        FallbackLayer.IsVisible = !hasSource;

        var initials = string.IsNullOrWhiteSpace(Initials) ? "?" : Initials.Trim();
        InitialsText.Text = initials;
        InitialsText.FontSize = InitialsFontSize;

        var (from, to) = Palettes[StableIndex(initials, Palettes.Length)];
        FallbackLayer.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(from, 0),
                new GradientStop(to, 1),
            },
        };
    }

    private static int StableIndex(string value, int modulo)
    {
        // string.GetHashCode is randomized per process; keep tiles stable between launches.
        unchecked
        {
            var hash = 17;
            foreach (var character in value)
            {
                hash = (hash * 31) + character;
            }

            return (int)((uint)hash % (uint)modulo);
        }
    }
}
