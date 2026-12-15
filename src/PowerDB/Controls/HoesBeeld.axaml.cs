using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using PowerDB.Services;

namespace PowerDB.Controls;

public partial class HoesBeeld : UserControl
{
    public static readonly StyledProperty<long> CoverIdProperty =
        AvaloniaProperty.Register<HoesBeeld, long>(nameof(CoverId));

    public static readonly StyledProperty<string?> PadProperty =
        AvaloniaProperty.Register<HoesBeeld, string?>(nameof(Pad));

    public static readonly StyledProperty<string> LetterProperty =
        AvaloniaProperty.Register<HoesBeeld, string>(nameof(Letter), "?");

    public static readonly StyledProperty<CornerRadius> HoekProperty =
        AvaloniaProperty.Register<HoesBeeld, CornerRadius>(nameof(Hoek), new CornerRadius(8));

    int _generatie;

    public HoesBeeld()
    {
        InitializeComponent();
    }

    public long CoverId
    {
        get => GetValue(CoverIdProperty);
        set => SetValue(CoverIdProperty, value);
    }

    public string? Pad
    {
        get => GetValue(PadProperty);
        set => SetValue(PadProperty, value);
    }

    public string Letter
    {
        get => GetValue(LetterProperty);
        set => SetValue(LetterProperty, value);
    }

    public CornerRadius Hoek
    {
        get => GetValue(HoekProperty);
        set => SetValue(HoekProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PadProperty || change.Property == CoverIdProperty)
            _ = Laad();
        else if (change.Property == LetterProperty)
            LetterBlok.Text = Letter;
        else if (change.Property == HoekProperty)
            Kader.CornerRadius = Hoek;
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LetterBlok.Text = Letter;
        Kader.CornerRadius = Hoek;
        LetterBlok.FontSize = Math.Max(12, Bounds.Width * 0.38);
        _ = Laad();
    }

    async Task Laad()
    {
        var pad = Pad;
        var coverId = CoverId;
        var generatie = Interlocked.Increment(ref _generatie);
        if (coverId <= 0 && string.IsNullOrWhiteSpace(pad))
        {
            Toon(null);
            return;
        }

        var breedte = MiniBreedte();
        var bitmap = await Task.Run(() => HoesCache.Miniatuur(coverId, pad, breedte));
        if (generatie != _generatie)
            return;
        Toon(bitmap);
    }

    int MiniBreedte()
    {
        var pixels = Bounds.Width > 8 ? Bounds.Width * 2 : 96;
        var emmer = (int)Math.Clamp(pixels, 48, 240);
        return Math.Max(48, emmer / 16 * 16);
    }

    void Toon(Bitmap? bitmap)
    {
        Plaat.Source = bitmap;
        Plaat.IsVisible = bitmap is not null;
    }
}
