using Dracokith.Core.Models;
using Godot;

namespace Dracokith.App;

/// <summary>
/// Builds the cohesive warm-parchment / dark-slate / antique-gold <see cref="Theme"/> for
/// <c>dracokith</c>, tuned for crisp readability and unmistakable gamepad / Steam Deck focus rings.
/// </summary>
public static class UiThemeFactory
{
    // Core Dracokith Palette Constants (shared across HUD, Dialogue, Camp, Haven, Fishing & F1 Overlay)
    public static readonly Color ParchmentLight = new("#F5ECD8");
    public static readonly Color ParchmentWarm = new("#E6D6B8");
    public static readonly Color ParchmentBorder = new("#A3824A");
    public static readonly Color InkDark = new("#1A1612");

    public static readonly Color SlateVoid = new("#111620");
    public static readonly Color SlateDark = new("#181E2B");
    public static readonly Color SlatePanel = new("#1E2534");
    public static readonly Color SlateElevated = new("#2A3448");
    public static readonly Color SlateHover = new("#36435E");
    public static readonly Color SlatePressed = new("#4B3A21");
    public static readonly Color SlateDisabled = new("#191E28");

    public static readonly Color AntiqueGold = new("#D9A84E");
    public static readonly Color AntiqueGoldBright = new("#F7D47A");
    public static readonly Color AntiqueGoldMuted = new("#7C6234");

    public static readonly Color TextLight = new("#F5EFE2");
    public static readonly Color TextMuted = new("#B4AEA0");
    public static readonly Color TextDisabled = new("#6F6C65");

    public static readonly Color DraconicAzure = new("#38D4E8");
    public static readonly Color HpGreen = new("#49C66D");
    public static readonly Color ApBlue = new("#4AA4EC");
    public static readonly Color StrainHarmonic = new("#38D4E8");
    public static readonly Color StrainOverdrive = new("#F29B38");
    public static readonly Color StrainFeral = new("#E84747");
    public static readonly Color StrainOverburn = new("#C43BFF");

    private static Theme? _cachedTheme;

    /// <summary>
    /// Returns a cached shared instance of the Dracokith RPG <see cref="Theme"/>.
    /// </summary>
    public static Theme GetSharedTheme() => _cachedTheme ??= CreateDracokithTheme();

    /// <summary>
    /// Releases the cached shared <see cref="Theme"/> instance on shutdown.
    /// </summary>
    public static void ClearCache()
    {
        _cachedTheme?.Dispose();
        _cachedTheme = null;
    }

    /// <summary>
    /// Constructs a fresh warm-parchment / dark-slate / antique-gold <see cref="Theme"/>
    /// with high-contrast gamepad focus rings, styled panels, tabs, and progress bars.
    /// </summary>
    public static Theme CreateDracokithTheme()
    {
        var theme = new Theme
        {
            DefaultFontSize = 16
        };

        // Base Panel & PanelContainer
        StyleBoxFlat panelStyle = CreateFlatBox(
            bg: new Color(SlatePanel, 0.94f),
            border: AntiqueGold,
            borderWidth: 2,
            cornerRadius: 6,
            padH: 12,
            padV: 10,
            shadowSize: 6);
        theme.SetStylebox("panel", "Panel", panelStyle);
        theme.SetStylebox("panel", "PanelContainer", panelStyle);

        // Window / PopupPanel / TooltipPanel
        StyleBoxFlat popupStyle = CreateFlatBox(
            bg: new Color(SlateDark, 0.97f),
            border: AntiqueGoldBright,
            borderWidth: 2,
            cornerRadius: 6,
            padH: 12,
            padV: 10,
            shadowSize: 8);
        theme.SetStylebox("panel", "PopupPanel", popupStyle);
        theme.SetStylebox("panel", "PopupMenu", popupStyle);
        theme.SetStylebox("panel", "TooltipPanel", popupStyle);

        // Button styles (with unmistakable Steam Deck / Gamepad focus ring!)
        StyleBoxFlat btnNormal = CreateFlatBox(
            bg: SlateElevated,
            border: AntiqueGoldMuted,
            borderWidth: 2,
            cornerRadius: 5,
            padH: 12,
            padV: 7);

        StyleBoxFlat btnHover = CreateFlatBox(
            bg: SlateHover,
            border: AntiqueGold,
            borderWidth: 2,
            cornerRadius: 5,
            padH: 12,
            padV: 7);

        StyleBoxFlat btnFocus = CreateFlatBox(
            bg: new Color(SlateHover, 0.35f),
            border: AntiqueGoldBright,
            borderWidth: 3,
            cornerRadius: 6,
            padH: 12,
            padV: 7,
            shadowSize: 6);
        btnFocus.DrawCenter = false;
        btnFocus.ExpandMarginLeft = 2;
        btnFocus.ExpandMarginRight = 2;
        btnFocus.ExpandMarginTop = 2;
        btnFocus.ExpandMarginBottom = 2;
        btnFocus.ShadowColor = new Color(DraconicAzure, 0.45f);

        StyleBoxFlat btnPressed = CreateFlatBox(
            bg: SlatePressed,
            border: AntiqueGoldBright,
            borderWidth: 2,
            cornerRadius: 5,
            padH: 12,
            padV: 7);

        StyleBoxFlat btnDisabled = CreateFlatBox(
            bg: SlateDisabled,
            border: new Color(AntiqueGoldMuted, 0.4f),
            borderWidth: 1,
            cornerRadius: 5,
            padH: 12,
            padV: 7);

        foreach (string btnType in new[] { "Button", "OptionButton", "MenuButton", "CheckButton", "CheckBox" })
        {
            theme.SetStylebox("normal", btnType, btnNormal);
            theme.SetStylebox("hover", btnType, btnHover);
            theme.SetStylebox("focus", btnType, btnFocus);
            theme.SetStylebox("pressed", btnType, btnPressed);
            theme.SetStylebox("disabled", btnType, btnDisabled);

            theme.SetColor("font_color", btnType, TextLight);
            theme.SetColor("font_hover_color", btnType, AntiqueGoldBright);
            theme.SetColor("font_focus_color", btnType, AntiqueGoldBright);
            theme.SetColor("font_pressed_color", btnType, ParchmentLight);
            theme.SetColor("font_disabled_color", btnType, TextDisabled);
            theme.SetFontSize("font_size", btnType, 16);
        }

        // Label & RichTextLabel
        theme.SetColor("font_color", "Label", TextLight);
        theme.SetColor("font_shadow_color", "Label", new Color(0f, 0f, 0f, 0.55f));
        theme.SetConstant("shadow_offset_x", "Label", 1);
        theme.SetConstant("shadow_offset_y", "Label", 1);
        theme.SetFontSize("font_size", "Label", 16);

        theme.SetColor("default_color", "RichTextLabel", TextLight);
        theme.SetFontSize("normal_font_size", "RichTextLabel", 16);
        theme.SetFontSize("bold_font_size", "RichTextLabel", 17);

        // ProgressBar
        StyleBoxFlat barBg = CreateFlatBox(
            bg: SlateVoid,
            border: AntiqueGoldMuted,
            borderWidth: 1,
            cornerRadius: 4,
            padH: 2,
            padV: 2);
        StyleBoxFlat barFill = CreateFlatBox(
            bg: AntiqueGold,
            border: AntiqueGoldBright,
            borderWidth: 1,
            cornerRadius: 3,
            padH: 0,
            padV: 0);
        theme.SetStylebox("background", "ProgressBar", barBg);
        theme.SetStylebox("fill", "ProgressBar", barFill);
        theme.SetColor("font_color", "ProgressBar", TextLight);
        theme.SetFontSize("font_size", "ProgressBar", 14);

        // TabContainer & TabBar
        StyleBoxFlat tabSelected = CreateFlatBox(
            bg: SlateElevated,
            border: AntiqueGoldBright,
            borderWidth: 2,
            cornerRadius: 5,
            padH: 14,
            padV: 6);
        tabSelected.CornerRadiusBottomLeft = 0;
        tabSelected.CornerRadiusBottomRight = 0;

        StyleBoxFlat tabUnselected = CreateFlatBox(
            bg: SlateDark,
            border: AntiqueGoldMuted,
            borderWidth: 1,
            cornerRadius: 5,
            padH: 14,
            padV: 6);
        tabUnselected.CornerRadiusBottomLeft = 0;
        tabUnselected.CornerRadiusBottomRight = 0;

        StyleBoxFlat tabHovered = CreateFlatBox(
            bg: SlateHover,
            border: AntiqueGold,
            borderWidth: 1,
            cornerRadius: 5,
            padH: 14,
            padV: 6);
        tabHovered.CornerRadiusBottomLeft = 0;
        tabHovered.CornerRadiusBottomRight = 0;

        theme.SetStylebox("panel", "TabContainer", panelStyle);
        theme.SetStylebox("tab_selected", "TabContainer", tabSelected);
        theme.SetStylebox("tab_unselected", "TabContainer", tabUnselected);
        theme.SetStylebox("tab_hovered", "TabContainer", tabHovered);
        theme.SetStylebox("tab_focus", "TabContainer", btnFocus);
        theme.SetColor("font_selected_color", "TabContainer", AntiqueGoldBright);
        theme.SetColor("font_unselected_color", "TabContainer", TextMuted);
        theme.SetColor("font_hovered_color", "TabContainer", TextLight);

        theme.SetStylebox("tab_selected", "TabBar", tabSelected);
        theme.SetStylebox("tab_unselected", "TabBar", tabUnselected);
        theme.SetStylebox("tab_hovered", "TabBar", tabHovered);
        theme.SetStylebox("tab_focus", "TabBar", btnFocus);

        // LineEdit & TextEdit
        StyleBoxFlat inputNormal = CreateFlatBox(
            bg: SlateVoid,
            border: AntiqueGoldMuted,
            borderWidth: 2,
            cornerRadius: 4,
            padH: 10,
            padV: 6);
        StyleBoxFlat inputFocus = CreateFlatBox(
            bg: SlateDark,
            border: AntiqueGoldBright,
            borderWidth: 2,
            cornerRadius: 4,
            padH: 10,
            padV: 6);
        theme.SetStylebox("normal", "LineEdit", inputNormal);
        theme.SetStylebox("focus", "LineEdit", inputFocus);
        theme.SetColor("font_color", "LineEdit", TextLight);
        theme.SetColor("font_placeholder_color", "LineEdit", TextMuted);
        theme.SetStylebox("normal", "TextEdit", inputNormal);
        theme.SetStylebox("focus", "TextEdit", inputFocus);
        theme.SetColor("font_color", "TextEdit", TextLight);

        // ItemList
        theme.SetStylebox("panel", "ItemList", inputNormal);
        theme.SetStylebox("focus", "ItemList", btnFocus);
        theme.SetStylebox("selected", "ItemList", btnPressed);
        theme.SetStylebox("selected_focus", "ItemList", btnHover);
        theme.SetColor("font_color", "ItemList", TextLight);
        theme.SetColor("font_selected_color", "ItemList", AntiqueGoldBright);

        // Separator
        var sepLine = new StyleBoxLine
        {
            Color = new Color(AntiqueGoldMuted, 0.7f),
            Thickness = 2
        };
        theme.SetStylebox("separator", "HSeparator", sepLine);
        var vSepLine = new StyleBoxLine
        {
            Color = new Color(AntiqueGoldMuted, 0.7f),
            Thickness = 2,
            Vertical = true
        };
        theme.SetStylebox("separator", "VSeparator", vSepLine);

        return theme;
    }

    /// <summary>
    /// Warm Yoshikawa-parchment card panel style (pair with <see cref="InkDark"/> text for Dialogue / Codex cards).
    /// </summary>
    public static StyleBoxFlat CreateParchmentCardStyle() => CreateFlatBox(
        bg: ParchmentLight,
        border: ParchmentBorder,
        borderWidth: 3,
        cornerRadius: 6,
        padH: 14,
        padV: 12,
        shadowSize: 6);

    /// <summary>
    /// Creates a crisp colored progress-bar fill style (for HP, AP, Dragon Strain, Boss Disrupt, or Fishing Tension).
    /// </summary>
    public static StyleBoxFlat CreateHudBarStyle(Color fillColor) => CreateFlatBox(
        bg: fillColor,
        border: fillColor.Lightened(0.28f),
        borderWidth: 1,
        cornerRadius: 3,
        padH: 0,
        padV: 0);

    /// <summary>
    /// Creates a compact pill/badge panel style for Element icons, Azure Rune tags, and Boss Phase Pips.
    /// </summary>
    public static StyleBoxFlat CreateBadgeStyle(Color accentColor) => CreateFlatBox(
        bg: new Color(accentColor.Darkened(0.55f), 0.92f),
        border: accentColor,
        borderWidth: 2,
        cornerRadius: 4,
        padH: 8,
        padV: 3);

    public static Color GetElementColor(ElementType element) => element switch
    {
        ElementType.Fire => new Color("#F06236"),
        ElementType.Wind => new Color("#55D194"),
        ElementType.Water => new Color("#3AA9EA"),
        ElementType.Earth => new Color("#C89B54"),
        ElementType.Radiant => new Color("#F7D459"),
        ElementType.Umbral => new Color("#A675FF"),
        ElementType.Physical => new Color("#D8CFC0"),
        _ => new Color("#9BA7B8")
    };

    public static Color GetStrainBandColor(StrainBand band) => band switch
    {
        StrainBand.Harmonic => StrainHarmonic,
        StrainBand.ResonantOverdrive => StrainOverdrive,
        StrainBand.FeralBrink => StrainFeral,
        StrainBand.OverburnBacklash => StrainOverburn,
        _ => StrainHarmonic
    };

    // =========================================================================
    // Additive BoF III/IV Combat HUD Typography, Rim Colors & Glass Helpers (M3)
    // =========================================================================

    public const int CombatHeaderFontSize = 16;
    public const int CombatPrimaryFontSize = 15;
    public const int CombatBodyFontSize = 14;
    public const int CombatTagFontSize = 13;

    public static readonly Color RimAmbushGreen = new("#49D47A");
    public static readonly Color RimSpeedBlue = new("#46A8F0");
    public static readonly Color RimAlertRed = new("#E84B4B");

    /// <summary>
    /// Translucent dark-slate floating glass panel for BoF III/IV perimeter combat chrome.
    /// </summary>
    public static StyleBoxFlat CreateCombatGlassPanelStyle(
        float alpha = 0.86f,
        Color? border = null,
        int padH = 8,
        int padV = 4,
        int cornerRadius = 6) => CreateFlatBox(
        bg: new Color(SlateDark, alpha),
        border: border ?? AntiqueGoldMuted,
        borderWidth: 1,
        cornerRadius: cornerRadius,
        padH: padH,
        padV: padV,
        shadowSize: 4);

    /// <summary>
    /// Sleek floating top-strip pill style for Initiative Ribbon, Strain Pill, Speed/Log pills, and Action Banner.
    /// </summary>
    public static StyleBoxFlat CreateCombatPillStyle(
        Color borderColor,
        float bgAlpha = 0.88f,
        int padH = 8,
        int padV = 3) => CreateFlatBox(
        bg: new Color(SlateVoid, bgAlpha),
        border: borderColor,
        borderWidth: 1,
        cornerRadius: 6,
        padH: padH,
        padV: padV,
        shadowSize: 3);

    /// <summary>
    /// Crisp slim vertical BoF IV command-row button style allowing 14px typography inside compact 23px rows.
    /// </summary>
    public static StyleBoxFlat CreateCombatCommandRowStyle(bool highlighted, Color accentColor) => new()
    {
        BgColor = highlighted
            ? new Color(accentColor.Darkened(0.68f), 0.94f)
            : new Color(SlateElevated, 0.84f),
        BorderColor = highlighted ? accentColor : new Color(AntiqueGoldMuted, 0.65f),
        BorderWidthLeft = highlighted ? 3 : 1,
        BorderWidthRight = 0,
        BorderWidthTop = 0,
        BorderWidthBottom = 0,
        CornerRadiusTopLeft = 3,
        CornerRadiusTopRight = 3,
        CornerRadiusBottomLeft = 3,
        CornerRadiusBottomRight = 3,
        ContentMarginLeft = 10,
        ContentMarginRight = 8,
        ContentMarginTop = 1,
        ContentMarginBottom = 1,
        AntiAliasing = true
    };

    /// <summary>
    /// Slim 22px bottom contextual help footer bar style.
    /// </summary>
    public static StyleBoxFlat CreateCombatFooterStyle() => new()
    {
        BgColor = new Color(SlateVoid, 0.88f),
        BorderColor = AntiqueGoldMuted,
        BorderWidthLeft = 0,
        BorderWidthRight = 0,
        BorderWidthTop = 1,
        BorderWidthBottom = 0,
        CornerRadiusTopLeft = 0,
        CornerRadiusTopRight = 0,
        CornerRadiusBottomLeft = 0,
        CornerRadiusBottomRight = 0,
        ContentMarginLeft = 12,
        ContentMarginRight = 12,
        ContentMarginTop = 1,
        ContentMarginBottom = 1,
        AntiAliasing = true
    };

    /// <summary>
    /// High-clarity floating popover style for Free Scan QuickInspect and on-demand Combat Log drawers.
    /// </summary>
    public static StyleBoxFlat CreateCombatInspectStyle(Color? border = null) => CreateFlatBox(
        bg: new Color(SlateVoid, 0.94f),
        border: border ?? DraconicAzure,
        borderWidth: 2,
        cornerRadius: 7,
        padH: 12,
        padV: 10,
        shadowSize: 8);

    /// <summary>
    /// Warm translucent parchment banner style for celebratory highlights or high-contrast focus callouts.
    /// </summary>
    public static StyleBoxFlat CreateCombatParchmentBannerStyle(Color? border = null) => CreateFlatBox(
        bg: new Color(ParchmentLight, 0.95f),
        border: border ?? ParchmentBorder,
        borderWidth: 2,
        cornerRadius: 6,
        padH: 12,
        padV: 6,
        shadowSize: 6);

    private static StyleBoxFlat CreateFlatBox(
        Color bg,
        Color border,
        int borderWidth,
        int cornerRadius,
        int padH,
        int padV,
        int shadowSize = 0)
    {
        var box = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = cornerRadius,
            CornerRadiusTopRight = cornerRadius,
            CornerRadiusBottomLeft = cornerRadius,
            CornerRadiusBottomRight = cornerRadius,
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV,
            AntiAliasing = true
        };

        if (shadowSize > 0)
        {
            box.ShadowSize = shadowSize;
            box.ShadowOffset = new Vector2(0, 2);
            box.ShadowColor = new Color(0f, 0f, 0f, 0.42f);
        }

        return box;
    }
}
