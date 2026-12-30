using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;

namespace SupCraft.Mac;

internal static class Appearance
{
    public static bool Dark { get; private set; }
    public static event Action? Changed;

    static readonly Dictionary<string, Color> LightPalette = new()
    {
        ["Surface"] = Color.Parse("#ecf0f7"), ["Header"] = Color.Parse("#f4f7fc"), ["Card"] = Color.Parse("#ffffff"),
        ["Field"] = Color.Parse("#ffffff"), ["FieldHover"] = Color.Parse("#f8fafd"), ["FieldDisabled"] = Color.Parse("#f3f6fb"),
        ["Panel2"] = Color.Parse("#f6f8fc"), ["Panel3"] = Color.Parse("#edf2f9"),
        ["HoverWhite"] = Color.Parse("#f4f7fc"), ["PressedWhite"] = Color.Parse("#e9eff8"),
        ["Line"] = Color.Parse("#e2e8f1"), ["LineStrong"] = Color.Parse("#cdd7e5"),
        ["Ink"] = Color.Parse("#101c34"), ["Ink2"] = Color.Parse("#2b3a55"), ["Muted"] = Color.Parse("#63718a"), ["Muted2"] = Color.Parse("#8a96aa"),
        ["Accent"] = Color.Parse("#2059e6"), ["AccentHover"] = Color.Parse("#1849c5"), ["AccentPressed"] = Color.Parse("#143eae"),
        ["AccentSoft"] = Color.Parse("#eaf1ff"), ["AccentSoft2"] = Color.Parse("#d9e6ff"), ["AccentInk"] = Color.Parse("#1a48bd"), ["White"] = Color.Parse("#ffffff"),
        ["DisabledBg"] = Color.Parse("#f2f5fa"), ["DisabledBorder"] = Color.Parse("#e2e8f1"), ["DisabledInk"] = Color.Parse("#9aa7bb"),
        ["AccentDisabledBg"] = Color.Parse("#dbe6fc"), ["AccentDisabledBorder"] = Color.Parse("#cfdcf9"), ["AccentDisabledInk"] = Color.Parse("#8ea5d6"),
        ["Danger"] = Color.Parse("#c53636"), ["DangerSoft"] = Color.Parse("#fdebea"),
        ["DangerButton"] = Color.Parse("#c53636"), ["DangerButtonHover"] = Color.Parse("#b02c2c"), ["DangerButtonPressed"] = Color.Parse("#992424"), ["DangerDisabledBg"] = Color.Parse("#f0e0e1"),
        ["Success"] = Color.Parse("#16815a"), ["Transparent"] = Colors.Transparent,
        ["StageBtn"] = Color.Parse("#1b2638"), ["StageBtnHover"] = Color.Parse("#26364f"), ["StageBtnPressed"] = Color.Parse("#2f4260"), ["StageBtnBorder"] = Color.Parse("#35425a"),
        ["StageBtnFg"] = Color.Parse("#e7edfa"), ["StageBtnDisabled"] = Color.Parse("#151f2e"), ["StageBtnDisabledFg"] = Color.Parse("#5f7190")
    };

    static readonly Dictionary<string, Color> DarkPalette = new()
    {
        ["Surface"] = Color.Parse("#0a1120"), ["Header"] = Color.Parse("#0c1526"), ["Card"] = Color.Parse("#111b2e"),
        ["Field"] = Color.Parse("#0f1a2d"), ["FieldHover"] = Color.Parse("#13223a"), ["FieldDisabled"] = Color.Parse("#0e1728"),
        ["Panel2"] = Color.Parse("#16233a"), ["Panel3"] = Color.Parse("#1c2b45"),
        ["HoverWhite"] = Color.Parse("#182740"), ["PressedWhite"] = Color.Parse("#1f3150"),
        ["Line"] = Color.Parse("#213049"), ["LineStrong"] = Color.Parse("#324561"),
        ["Ink"] = Color.Parse("#e8effb"), ["Ink2"] = Color.Parse("#c5d2e6"), ["Muted"] = Color.Parse("#92a2bd"), ["Muted2"] = Color.Parse("#6f81a0"),
        ["Accent"] = Color.Parse("#2f6af0"), ["AccentHover"] = Color.Parse("#4a7ff7"), ["AccentPressed"] = Color.Parse("#255bd6"),
        ["AccentSoft"] = Color.Parse("#1b2d52"), ["AccentSoft2"] = Color.Parse("#203664"), ["AccentInk"] = Color.Parse("#9cbbff"), ["White"] = Color.Parse("#ffffff"),
        ["DisabledBg"] = Color.Parse("#131e32"), ["DisabledBorder"] = Color.Parse("#1d2c45"), ["DisabledInk"] = Color.Parse("#5f7190"),
        ["AccentDisabledBg"] = Color.Parse("#1a2b4d"), ["AccentDisabledBorder"] = Color.Parse("#263c68"), ["AccentDisabledInk"] = Color.Parse("#7389b8"),
        ["Danger"] = Color.Parse("#ff8080"), ["DangerSoft"] = Color.Parse("#2e1c26"),
        ["DangerButton"] = Color.Parse("#c94a4a"), ["DangerButtonHover"] = Color.Parse("#d95c5c"), ["DangerButtonPressed"] = Color.Parse("#b33e3e"), ["DangerDisabledBg"] = Color.Parse("#35232b"),
        ["Success"] = Color.Parse("#4cc894"), ["Transparent"] = Colors.Transparent,
        ["StageBtn"] = Color.Parse("#1b2638"), ["StageBtnHover"] = Color.Parse("#26364f"), ["StageBtnPressed"] = Color.Parse("#2f4260"), ["StageBtnBorder"] = Color.Parse("#35425a"),
        ["StageBtnFg"] = Color.Parse("#e7edfa"), ["StageBtnDisabled"] = Color.Parse("#151f2e"), ["StageBtnDisabledFg"] = Color.Parse("#5f7190")
    };

    static Dictionary<string, Color> palette = LightPalette;
    static readonly List<WeakReference<ButtonState>> ThemedStates = [];
    static readonly ConditionalWeakTable<Button, ButtonState> ButtonStates = new();

    public static void Apply(bool dark)
    {
        Dark = dark;
        palette = dark ? DarkPalette : LightPalette;
        var app = Application.Current!;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        foreach (var pair in palette) app.Resources[pair.Key] = new SolidColorBrush(pair.Value);
        app.Resources["CardShadow"] = BoxShadows.Parse(dark ? "0 10 26 0 #59000000" : "0 8 22 0 #14101C34");
        ApplyThemeResources(app);
        for (int i = ThemedStates.Count - 1; i >= 0; i--)
            if (ThemedStates[i].TryGetTarget(out var state)) state.Sync(); else ThemedStates.RemoveAt(i);
        Changed?.Invoke();
    }

    static void ApplyThemeResources(Application app)
    {
        var r = app.Resources;
        void Set(string key, string paletteKey) => r[key] = new SolidColorBrush(palette[paletteKey]);
        void SetStates(string prefix, string nBg, string hBg, string pBg, string dBg, string nBd, string hBd, string pBd, string dBd, string nFg, string hFg, string pFg, string dFg)
        {
            Set(prefix + "Background", nBg); Set(prefix + "BackgroundPointerOver", hBg); Set(prefix + "BackgroundPressed", pBg); Set(prefix + "BackgroundDisabled", dBg);
            Set(prefix + "BorderBrush", nBd); Set(prefix + "BorderBrushPointerOver", hBd); Set(prefix + "BorderBrushPressed", pBd); Set(prefix + "BorderBrushDisabled", dBd);
            Set(prefix + "Foreground", nFg); Set(prefix + "ForegroundPointerOver", hFg); Set(prefix + "ForegroundPressed", pFg); Set(prefix + "ForegroundDisabled", dFg);
        }

        r["ControlCornerRadius"] = new CornerRadius(8);
        r["FocusVisualPrimaryBrush"] = new SolidColorBrush(palette["Accent"]);
        r["FocusVisualSecondaryBrush"] = new SolidColorBrush(palette["Card"]);
        SetStates("Button", "Card", "HoverWhite", "PressedWhite", "DisabledBg", "LineStrong", "LineStrong", "LineStrong", "DisabledBorder", "Ink", "Ink", "Ink", "DisabledInk");
        Set("ButtonBackgroundFocused", "Card"); Set("ButtonBorderBrushFocused", "Accent"); Set("ButtonForegroundFocused", "Ink");
        SetStates("AccentButton", "Accent", "AccentHover", "AccentPressed", "AccentDisabledBg", "Accent", "AccentHover", "AccentPressed", "AccentDisabledBorder", "White", "White", "White", "AccentDisabledInk");
        Set("AccentButtonBackgroundFocused", "Accent"); Set("AccentButtonBorderBrushFocused", "Accent"); Set("AccentButtonForegroundFocused", "White");

        SetStates("TextControl", "Field", "FieldHover", "FieldHover", "FieldDisabled", "LineStrong", "LineStrong", "LineStrong", "DisabledBorder", "Ink", "Ink", "Ink", "DisabledInk");
        Set("TextControlBackgroundFocused", "Field"); Set("TextControlBorderBrushFocused", "Accent"); Set("TextControlForegroundFocused", "Ink");
        Set("TextControlPlaceholderForeground", "Muted2"); Set("TextControlPlaceholderForegroundPointerOver", "Muted"); Set("TextControlPlaceholderForegroundFocused", "Muted2"); Set("TextControlPlaceholderForegroundDisabled", "DisabledInk");
        Set("TextControlButtonBackground", "Transparent"); Set("TextControlButtonBackgroundPointerOver", "Panel3"); Set("TextControlButtonBackgroundPressed", "Panel3");
        Set("TextControlButtonForeground", "Muted"); Set("TextControlButtonForegroundPointerOver", "Ink"); Set("TextControlButtonForegroundPressed", "Ink");
        r["TextControlBorderThemeThicknessFocused"] = new Thickness(2);
        var accent = palette["Accent"];
        r["TextControlSelectionHighlightColor"] = new SolidColorBrush(Color.FromArgb(0x66, accent.R, accent.G, accent.B));

        SetStates("ComboBox", "Field", "FieldHover", "FieldHover", "FieldDisabled", "LineStrong", "LineStrong", "LineStrong", "DisabledBorder", "Ink", "Ink", "Ink", "DisabledInk");
        Set("ComboBoxBackgroundFocused", "Field"); Set("ComboBoxBorderBrushFocused", "Accent"); Set("ComboBoxForegroundFocused", "Ink");
        Set("ComboBoxPlaceholderForeground", "Muted2"); Set("ComboBoxPlaceholderForegroundPointerOver", "Muted"); Set("ComboBoxPlaceholderForegroundPressed", "Muted"); Set("ComboBoxPlaceholderForegroundDisabled", "DisabledInk"); Set("ComboBoxPlaceholderForegroundFocused", "Muted2");
        Set("ComboBoxDropDownBackground", "Card"); Set("ComboBoxDropDownBorderBrush", "LineStrong"); Set("ComboBoxDropDownForeground", "Ink");
        Set("ComboBoxDropDownGlyphForeground", "Muted"); Set("ComboBoxDropDownGlyphForegroundPointerOver", "Ink"); Set("ComboBoxDropDownGlyphForegroundPressed", "Ink"); Set("ComboBoxDropDownGlyphForegroundDisabled", "DisabledInk"); Set("ComboBoxDropDownGlyphForegroundFocused", "Muted");
        Set("ComboBoxItemBackground", "Transparent"); Set("ComboBoxItemBackgroundPointerOver", "Panel3"); Set("ComboBoxItemBackgroundPressed", "Panel3"); Set("ComboBoxItemBackgroundDisabled", "Transparent");
        Set("ComboBoxItemBackgroundSelected", "AccentSoft"); Set("ComboBoxItemBackgroundSelectedPointerOver", "AccentSoft2"); Set("ComboBoxItemBackgroundSelectedPressed", "AccentSoft2"); Set("ComboBoxItemBackgroundSelectedDisabled", "AccentSoft");
        Set("ComboBoxItemForeground", "Ink"); Set("ComboBoxItemForegroundPointerOver", "Ink"); Set("ComboBoxItemForegroundPressed", "Ink"); Set("ComboBoxItemForegroundDisabled", "DisabledInk");
        Set("ComboBoxItemForegroundSelected", "AccentInk"); Set("ComboBoxItemForegroundSelectedPointerOver", "AccentInk"); Set("ComboBoxItemForegroundSelectedPressed", "AccentInk"); Set("ComboBoxItemForegroundSelectedDisabled", "DisabledInk");

        Set("CheckBoxCheckBackgroundFillUnchecked", "Field"); Set("CheckBoxCheckBackgroundFillUncheckedPointerOver", "FieldHover"); Set("CheckBoxCheckBackgroundFillUncheckedPressed", "AccentSoft"); Set("CheckBoxCheckBackgroundFillUncheckedDisabled", "DisabledBg");
        Set("CheckBoxCheckBackgroundStrokeUnchecked", "LineStrong"); Set("CheckBoxCheckBackgroundStrokeUncheckedPointerOver", "Accent"); Set("CheckBoxCheckBackgroundStrokeUncheckedPressed", "Accent"); Set("CheckBoxCheckBackgroundStrokeUncheckedDisabled", "DisabledBorder");
        foreach (string state in new[] { "Checked", "Indeterminate" })
        {
            Set("CheckBoxCheckBackgroundFill" + state, "Accent"); Set("CheckBoxCheckBackgroundFill" + state + "PointerOver", "AccentHover"); Set("CheckBoxCheckBackgroundFill" + state + "Pressed", "AccentPressed"); Set("CheckBoxCheckBackgroundFill" + state + "Disabled", "AccentDisabledBg");
            Set("CheckBoxCheckBackgroundStroke" + state, "Accent"); Set("CheckBoxCheckBackgroundStroke" + state + "PointerOver", "AccentHover"); Set("CheckBoxCheckBackgroundStroke" + state + "Pressed", "AccentPressed"); Set("CheckBoxCheckBackgroundStroke" + state + "Disabled", "AccentDisabledBorder");
            Set("CheckBoxCheckGlyphForeground" + state, "White"); Set("CheckBoxCheckGlyphForeground" + state + "PointerOver", "White"); Set("CheckBoxCheckGlyphForeground" + state + "Pressed", "White"); Set("CheckBoxCheckGlyphForeground" + state + "Disabled", "AccentDisabledInk");
            Set("CheckBoxForeground" + state, "Ink"); Set("CheckBoxForeground" + state + "PointerOver", "Ink"); Set("CheckBoxForeground" + state + "Pressed", "Ink"); Set("CheckBoxForeground" + state + "Disabled", "DisabledInk");
        }
        Set("CheckBoxForegroundUnchecked", "Ink"); Set("CheckBoxForegroundUncheckedPointerOver", "Ink"); Set("CheckBoxForegroundUncheckedPressed", "Ink"); Set("CheckBoxForegroundUncheckedDisabled", "DisabledInk");
        r["CheckBoxCornerRadius"] = new CornerRadius(5);

        SetStates("ListBoxItem", "Transparent", "Panel3", "Panel3", "Transparent", "Transparent", "Transparent", "Transparent", "Transparent", "Ink", "Ink", "Ink", "DisabledInk");
        Set("ListBoxItemBackgroundSelected", "AccentSoft"); Set("ListBoxItemBackgroundSelectedPointerOver", "AccentSoft2"); Set("ListBoxItemBackgroundSelectedPressed", "AccentSoft2"); Set("ListBoxItemBackgroundSelectedDisabled", "AccentSoft");
        Set("ListBoxItemForegroundSelected", "AccentInk"); Set("ListBoxItemForegroundSelectedPointerOver", "AccentInk"); Set("ListBoxItemForegroundSelectedPressed", "AccentInk"); Set("ListBoxItemForegroundSelectedDisabled", "DisabledInk");

        SetStates("NumericUpDown", "Field", "FieldHover", "FieldHover", "FieldDisabled", "LineStrong", "LineStrong", "LineStrong", "DisabledBorder", "Ink", "Ink", "Ink", "DisabledInk");
        Set("NumericUpDownBackgroundFocused", "Field"); Set("NumericUpDownBorderBrushFocused", "Accent"); Set("NumericUpDownForegroundFocused", "Ink");
        SetStates("NumericUpDownButton", "Panel2", "Panel3", "AccentSoft", "FieldDisabled", "Line", "Line", "Line", "DisabledBorder", "Muted", "Ink", "AccentInk", "DisabledInk");
        SetStates("NumericUpDownSpinnerButton", "Panel2", "Panel3", "AccentSoft", "FieldDisabled", "Line", "Line", "Line", "DisabledBorder", "Muted", "Ink", "AccentInk", "DisabledInk");
        SetStates("ButtonSpinner", "Field", "FieldHover", "FieldHover", "FieldDisabled", "LineStrong", "LineStrong", "LineStrong", "DisabledBorder", "Ink", "Ink", "Ink", "DisabledInk");
        SetStates("ButtonSpinnerButton", "Panel2", "Panel3", "AccentSoft", "FieldDisabled", "Line", "Line", "Line", "DisabledBorder", "Muted", "Ink", "AccentInk", "DisabledInk");

        Set("ToolTipBackground", Dark ? "Panel2" : "Ink"); Set("ToolTipForeground", Dark ? "Ink" : "White"); Set("ToolTipBorderBrush", Dark ? "LineStrong" : "Ink");
    }

    public static void Bind(AvaloniaObject control, AvaloniaProperty property, string key) => control.Bind(property, new DynamicResourceExtension(key));

    public static void Style(Window window)
    {
        Bind(window, Window.BackgroundProperty, "Surface");
        Bind(window, Window.ForegroundProperty, "Ink");
        window.FontSize = 13;
        window.Styles.Add(new Style(s => s.OfType<Button>()) { Setters = {
            new Setter(Button.PaddingProperty, new Thickness(13, 0)), new Setter(Button.CornerRadiusProperty, new CornerRadius(8)),
            new Setter(Button.MinHeightProperty, 34d), new Setter(Button.BorderThicknessProperty, new Thickness(1)),
            new Setter(Button.BackgroundProperty, new DynamicResourceExtension("Card")), new Setter(Button.BorderBrushProperty, new DynamicResourceExtension("LineStrong")),
            new Setter(Button.ForegroundProperty, new DynamicResourceExtension("Ink")), new Setter(Button.FontWeightProperty, FontWeight.Medium),
            new Setter(Button.HorizontalContentAlignmentProperty, HorizontalAlignment.Center), new Setter(Button.VerticalContentAlignmentProperty, VerticalAlignment.Center) } });
        window.Styles.Add(new Style(s => s.OfType<TextBox>()) { Setters = {
            new Setter(TextBox.CornerRadiusProperty, new CornerRadius(8)), new Setter(TextBox.MinHeightProperty, 34d),
            new Setter(TextBox.PaddingProperty, new Thickness(10, 5, 10, 7)), new Setter(TextBox.BorderThicknessProperty, new Thickness(1)),
            new Setter(TextBox.BackgroundProperty, new DynamicResourceExtension("Field")), new Setter(TextBox.BorderBrushProperty, new DynamicResourceExtension("LineStrong")),
            new Setter(TextBox.ForegroundProperty, new DynamicResourceExtension("Ink")) } });
        window.Styles.Add(new Style(s => s.OfType<ComboBox>()) { Setters = {
            new Setter(ComboBox.CornerRadiusProperty, new CornerRadius(8)), new Setter(ComboBox.MinHeightProperty, 34d),
            new Setter(ComboBox.BorderThicknessProperty, new Thickness(1)), new Setter(Visual.ClipToBoundsProperty, true),
            new Setter(ComboBox.BackgroundProperty, new DynamicResourceExtension("Field")), new Setter(ComboBox.BorderBrushProperty, new DynamicResourceExtension("LineStrong")),
            new Setter(ComboBox.ForegroundProperty, new DynamicResourceExtension("Ink")) } });
        window.Styles.Add(new Style(s => s.OfType<CheckBox>()) { Setters = {
            new Setter(CheckBox.CornerRadiusProperty, new CornerRadius(5)) } });
        window.Styles.Add(new Style(s => s.OfType<NumericUpDown>()) { Setters = {
            new Setter(NumericUpDown.CornerRadiusProperty, new CornerRadius(8)), new Setter(NumericUpDown.MinHeightProperty, 34d),
            new Setter(NumericUpDown.BorderThicknessProperty, new Thickness(1)),
            new Setter(NumericUpDown.BackgroundProperty, new DynamicResourceExtension("Field")), new Setter(NumericUpDown.BorderBrushProperty, new DynamicResourceExtension("LineStrong")),
            new Setter(NumericUpDown.ForegroundProperty, new DynamicResourceExtension("Ink")) } });
    }

    public static Button NewButton(string text, string variant = "default")
    {
        var button = new Button { Content = text };
        SetVariant(button, variant);
        return button;
    }

    public static void SetVariant(Button button, string variant)
    {
        if (!ButtonStates.TryGetValue(button, out var state))
        {
            state = new ButtonState(button);
            ButtonStates.Add(button, state);
        }
        static string[] K(string bg0, string bg1, string bg2, string bg3, string bd0, string bd1, string bd2, string bd3, string fg0, string fg1, string fg2, string fg3) => [bg0, bg1, bg2, bg3, bd0, bd1, bd2, bd3, fg0, fg1, fg2, fg3];
        string[] normal = K("Card", "HoverWhite", "PressedWhite", "DisabledBg", "LineStrong", "LineStrong", "LineStrong", "DisabledBorder", "Ink", "Ink", "Ink", "DisabledInk");
        string[] accent = K("Accent", "AccentHover", "AccentPressed", "AccentDisabledBg", "Accent", "AccentHover", "AccentPressed", "AccentDisabledBorder", "White", "White", "White", "AccentDisabledInk");
        string[] soft = K("AccentSoft", "AccentSoft2", "AccentSoft2", "DisabledBg", "AccentSoft", "AccentSoft2", "AccentSoft2", "DisabledBorder", "AccentInk", "AccentInk", "AccentInk", "DisabledInk");
        string[] clear = K("Transparent", "Panel3", "Panel3", "Transparent", "Transparent", "Transparent", "Transparent", "Transparent", "Muted", "Ink", "Ink", "DisabledInk");
        string[] tool = K("Card", "Panel3", "AccentSoft", "DisabledBg", "LineStrong", "LineStrong", "AccentSoft2", "DisabledBorder", "Ink", "Ink", "AccentInk", "DisabledInk");
        (string[] colors, double padX, double fontSize, FontWeight weight, Thickness border, bool primary, bool stretch) = variant switch
        {
            "primary" => (accent, 14d, 13d, FontWeight.SemiBold, new Thickness(1), true, false),
            "small-primary" => (accent, 11d, 12.5d, FontWeight.SemiBold, new Thickness(1), true, false),
            "small" => (normal, 10d, 12.5d, FontWeight.Medium, new Thickness(1), false, false),
            "aux" => (soft, 13d, 13d, FontWeight.Medium, new Thickness(1), false, false),
            "aux-small" => (soft, 10d, 12.5d, FontWeight.Medium, new Thickness(1), false, false),
            "link" => (K("Transparent", "AccentSoft", "AccentSoft2", "Transparent", "Transparent", "Transparent", "Transparent", "Transparent", "AccentInk", "AccentInk", "AccentInk", "DisabledInk"), 6d, 12.5d, FontWeight.Medium, new Thickness(0), false, false),
            "tab" => (K("Transparent", "Panel3", "Panel3", "Transparent", "Transparent", "LineStrong", "LineStrong", "Transparent", "Muted", "Ink", "Ink", "DisabledInk"), 12d, 14d, FontWeight.SemiBold, new Thickness(1), false, false),
            "tab-active" => (K("AccentSoft", "AccentSoft2", "AccentSoft2", "DisabledBg", "AccentSoft", "AccentSoft2", "AccentSoft2", "DisabledBorder", "AccentInk", "AccentInk", "AccentInk", "DisabledInk"), 12d, 14d, FontWeight.SemiBold, new Thickness(1), false, false),
            "tool" => (tool, 11d, 13d, FontWeight.SemiBold, new Thickness(1), false, false),
            "icon" => (tool, 0d, 13d, FontWeight.Medium, new Thickness(1), false, false),
            "menu-item" => (clear, 9d, 13d, FontWeight.Medium, new Thickness(0), false, true),
            "danger" => (K("DangerButton", "DangerButtonHover", "DangerButtonPressed", "DangerDisabledBg", "DangerButton", "DangerButtonHover", "DangerButtonPressed", "DangerDisabledBg", "White", "White", "White", "DisabledInk"), 14d, 13d, FontWeight.SemiBold, new Thickness(1), true, false),
            "stage" => (K("StageBtn", "StageBtnHover", "StageBtnPressed", "StageBtnDisabled", "StageBtnBorder", "StageBtnBorder", "StageBtnBorder", "StageBtnBorder", "StageBtnFg", "StageBtnFg", "StageBtnFg", "StageBtnDisabledFg"), 12d, 12.5d, FontWeight.Medium, new Thickness(1), false, false),
            _ => (normal, 13d, 13d, FontWeight.Medium, new Thickness(1), false, false)
        };
        state.Set(colors);
        button.Padding = new Thickness(padX, 0);
        button.MinHeight = 34d;
        button.FontSize = fontSize;
        button.FontWeight = weight;
        button.BorderThickness = border;
        button.CornerRadius = new CornerRadius(8);
        button.HorizontalContentAlignment = stretch ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        button.VerticalContentAlignment = VerticalAlignment.Center;
        button.Classes.Set("primary", primary);
    }

    public static TextBlock Text(string text, double size = 13, string color = "Ink")
    {
        var block = new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        Bind(block, TextBlock.ForegroundProperty, color); return block;
    }

    public static Border Card(Control child, double padding = 16)
    {
        var card = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(padding), Child = child };
        Bind(card, Border.BackgroundProperty, "Card"); Bind(card, Border.BorderBrushProperty, "Line"); Bind(card, Border.BoxShadowProperty, "CardShadow"); return card;
    }

    sealed class ButtonState
    {
        readonly Button button;
        readonly SolidColorBrush bg0 = new(), bg1 = new(), bg2 = new(), bg3 = new(), bd0 = new(), bd1 = new(), bd2 = new(), bd3 = new(), fg0 = new(), fg1 = new(), fg2 = new(), fg3 = new(), focus = new();
        string[] keys = ["Card", "HoverWhite", "PressedWhite", "DisabledBg", "LineStrong", "LineStrong", "LineStrong", "DisabledBorder", "Ink", "Ink", "Ink", "DisabledInk"];

        public ButtonState(Button button)
        {
            this.button = button;
            foreach (string prefix in new[] { "Button", "AccentButton" })
            {
                button.Resources[prefix + "Background"] = bg0; button.Resources[prefix + "BackgroundPointerOver"] = bg1; button.Resources[prefix + "BackgroundPressed"] = bg2; button.Resources[prefix + "BackgroundDisabled"] = bg3;
                button.Resources[prefix + "BorderBrush"] = bd0; button.Resources[prefix + "BorderBrushPointerOver"] = bd1; button.Resources[prefix + "BorderBrushPressed"] = bd2; button.Resources[prefix + "BorderBrushDisabled"] = bd3;
                button.Resources[prefix + "Foreground"] = fg0; button.Resources[prefix + "ForegroundPointerOver"] = fg1; button.Resources[prefix + "ForegroundPressed"] = fg2; button.Resources[prefix + "ForegroundDisabled"] = fg3;
                button.Resources[prefix + "BackgroundFocused"] = bg0; button.Resources[prefix + "BorderBrushFocused"] = focus; button.Resources[prefix + "ForegroundFocused"] = fg0;
            }
            ThemedStates.Add(new WeakReference<ButtonState>(this));
        }

        public void Set(string[] paletteKeys) { keys = paletteKeys; Sync(); }

        public void Sync()
        {
            var p = palette;
            bg0.Color = p[keys[0]]; bg1.Color = p[keys[1]]; bg2.Color = p[keys[2]]; bg3.Color = p[keys[3]];
            bd0.Color = p[keys[4]]; bd1.Color = p[keys[5]]; bd2.Color = p[keys[6]]; bd3.Color = p[keys[7]];
            fg0.Color = p[keys[8]]; fg1.Color = p[keys[9]]; fg2.Color = p[keys[10]]; fg3.Color = p[keys[11]];
            focus.Color = p["Accent"];
            button.Background = bg0; button.BorderBrush = bd0; button.Foreground = fg0;
        }
    }
}

public enum GlyphKind { Sliders, Eye, Package, GitHub, Moon, Sun, ChevronDown }

public sealed class Glyph : Control
{
    public static readonly StyledProperty<GlyphKind> KindProperty = AvaloniaProperty.Register<Glyph, GlyphKind>(nameof(Kind));
    public static readonly StyledProperty<IBrush?> StrokeProperty = AvaloniaProperty.Register<Glyph, IBrush?>(nameof(Stroke), Brushes.Black);

    public GlyphKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    // Standard GitHub Octocat mark (16x16 mark-github silhouette), filled as a single path.
    static readonly Geometry GitHubMark = Geometry.Parse(
        "M 8 0 C 3.58 0 0 3.58 0 8 c 0 3.54 2.29 6.53 5.47 7.59 c 0.4 0.07 0.55 -0.17 0.55 -0.38 " +
        "c 0 -0.19 -0.01 -0.82 -0.01 -1.49 c -2.01 0.37 -2.53 -0.49 -2.69 -0.94 c -0.09 -0.23 -0.48 -0.94 -0.82 -1.13 " +
        "c -0.28 -0.15 -0.68 -0.52 -0.01 -0.53 c 0.63 -0.01 1.08 0.58 1.23 0.82 c 0.72 1.21 1.87 0.87 2.33 0.66 " +
        "c 0.07 -0.52 0.28 -0.87 0.51 -1.07 c -1.78 -0.2 -3.64 -0.89 -3.64 -3.95 c 0 -0.87 0.31 -1.59 0.82 -2.15 " +
        "c -0.08 -0.2 -0.36 -1.02 0.08 -2.12 c 0 0 0.67 -0.21 2.2 0.82 c 0.64 -0.18 1.32 -0.27 2 -0.27 " +
        "c 0.68 0 1.36 0.09 2 0.27 c 1.53 -1.04 2.2 -0.82 2.2 -0.82 c 0.44 1.1 0.16 1.92 0.08 2.12 " +
        "c 0.51 0.56 0.82 1.27 0.82 2.15 c 0 3.07 -1.87 3.75 -3.65 3.95 c 0.29 0.25 0.54 0.73 0.54 1.48 " +
        "c 0 1.07 -0.01 1.93 -0.01 2.2 c 0 0.21 0.15 0.46 0.55 0.38 A 8.012 8.012 0 0 0 16 8 c 0 -4.42 -3.58 -8 -8 -8 Z");

    static Glyph() => AffectsRender<Glyph>(KindProperty, StrokeProperty);

    public Glyph(GlyphKind kind = GlyphKind.Sliders, double size = 16, string color = "Muted")
    {
        Kind = kind; Width = size; Height = size;
        HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center;
        IsHitTestVisible = false;
        if (color.Length > 0) Appearance.Bind(this, StrokeProperty, color);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Kind == GlyphKind.GitHub)
        {
            if (Stroke == null) return;
            double scale = Math.Min(Bounds.Width, Bounds.Height) / 16.0;
            if (scale <= 0) return;
            using (context.PushTransform(Matrix.CreateScale(scale, scale)))
                context.DrawGeometry(Stroke, null, GitHubMark);
            return;
        }
        double s = Math.Min(Bounds.Width, Bounds.Height) / 24.0;
        if (s <= 0 || Stroke == null) return;
        var brush = Stroke;
        var pen = new Pen(brush, 1.7, null, PenLineCap.Round, PenLineJoin.Round);
        Point P(double x, double y) => new(x * s, y * s);

        StreamGeometry Scaled(params (double X, double Y)[] points) => new Func<StreamGeometry>(() =>
        {
            var geometry = new StreamGeometry();
            using var ctx = geometry.Open();
            ctx.BeginFigure(P(points[0].X, points[0].Y), false);
            for (int i = 1; i < points.Length; i++) ctx.LineTo(P(points[i].X, points[i].Y));
            ctx.EndFigure(points[0] == points[^1]);
            return geometry;
        })();

        switch (Kind)
        {
            case GlyphKind.Sliders:
                foreach (var (y, knob) in new[] { (5d, 15d), (12d, 8.2d), (19d, 14.6d) })
                {
                    context.DrawLine(pen, P(3, y), P(knob - 2.6, y));
                    context.DrawLine(pen, P(knob + 2.6, y), P(21, y));
                    context.DrawEllipse(null, pen, P(knob, y), 2.2 * s, 2.2 * s);
                }
                break;
            case GlyphKind.Eye:
                {
                    var geometry = new StreamGeometry();
                    using (var ctx = geometry.Open())
                    {
                        ctx.BeginFigure(P(2.5, 12), false);
                        ctx.CubicBezierTo(P(5.6, 6.9), P(8.6, 5.2), P(12, 5.2));
                        ctx.CubicBezierTo(P(15.4, 5.2), P(18.4, 6.9), P(21.5, 12));
                        ctx.CubicBezierTo(P(18.4, 17.1), P(15.4, 18.8), P(12, 18.8));
                        ctx.CubicBezierTo(P(8.6, 18.8), P(5.6, 17.1), P(2.5, 12));
                        ctx.EndFigure(true);
                    }
                    context.DrawGeometry(null, pen, geometry);
                    context.DrawEllipse(null, pen, P(12, 12), 3.1 * s, 3.1 * s);
                }
                break;
            case GlyphKind.Package:
                context.DrawGeometry(null, pen, Scaled((12, 2.7), (20.5, 7.4), (20.5, 16.6), (12, 21.3), (3.5, 16.6), (3.5, 7.4), (12, 2.7)));
                context.DrawGeometry(null, pen, Scaled((3.5, 7.4), (12, 12.1), (20.5, 7.4)));
                context.DrawLine(pen, P(12, 12.1), P(12, 21.3));
                break;
            case GlyphKind.Moon:
                {
                    var geometry = new StreamGeometry();
                    using (var ctx = geometry.Open())
                    {
                        ctx.BeginFigure(P(17.7, 4.2), false);
                        ctx.CubicBezierTo(P(12.22, 2.09), P(6.34, 6.13), P(6.34, 12));
                        ctx.CubicBezierTo(P(6.34, 17.87), P(12.22, 21.91), P(17.7, 19.8));
                        ctx.CubicBezierTo(P(14.14, 18.89), P(11.65, 15.68), P(11.65, 12));
                        ctx.CubicBezierTo(P(11.65, 8.32), P(14.14, 5.11), P(17.7, 4.2));
                        ctx.EndFigure(true);
                    }
                    context.DrawGeometry(null, pen, geometry);
                }
                break;
            case GlyphKind.Sun:
                context.DrawEllipse(null, pen, P(12, 12), 4.1 * s, 4.1 * s);
                context.DrawLine(pen, P(2.4, 12), P(5.2, 12)); context.DrawLine(pen, P(18.8, 12), P(21.6, 12));
                context.DrawLine(pen, P(12, 2.4), P(12, 5.2)); context.DrawLine(pen, P(12, 18.8), P(12, 21.6));
                context.DrawLine(pen, P(5.2, 5.2), P(7.2, 7.2)); context.DrawLine(pen, P(16.8, 16.8), P(18.8, 18.8));
                context.DrawLine(pen, P(18.8, 5.2), P(16.8, 7.2)); context.DrawLine(pen, P(7.2, 16.8), P(5.2, 18.8));
                break;
            case GlyphKind.ChevronDown:
                context.DrawGeometry(null, pen, Scaled((6.5, 9.5), (12, 15), (17.5, 9.5)));
                break;
        }
    }
}
