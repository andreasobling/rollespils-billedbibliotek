using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace RollespilsBilledbibliotek;

internal static class Appearance
{
    private static readonly string[] ResourceKeys =
        ["Canvas", "Surface", "Text", "Muted", "Stroke", "Raised", "Accent", "OnAccent", "Selected", "PreviewBackground"];

    public static void Apply(int theme)
    {
        string[] colors = theme switch
        {
            1 => ["#101114", "#1B1D22", "#F0F2F5", "#B3BDC9", "#3D4653", "#262932", "#74AFF8", "#101827", "#284670", "#141922"],
            2 => ["#1B2A38", "#253646", "#F0F6FA", "#B8CCDC", "#486175", "#304657", "#90DDDE", "#14282E", "#315B6E", "#182B3B"],
            _ => ["#F1F4F8", "#FFFFFF", "#172740", "#4F6079", "#CBD5E1", "#EEF2F7", "#2059AD", "#FFFFFF", "#D6E6FC", "#202B3A"]
        };

        var app = Application.Current!;
        for (int i = 0; i < ResourceKeys.Length; i++)
            app.Resources[ResourceKeys[i]] = new SolidColorBrush(Color.Parse(colors[i]));
        app.RequestedThemeVariant = theme == 0 ? ThemeVariant.Light : ThemeVariant.Dark;
    }
}
