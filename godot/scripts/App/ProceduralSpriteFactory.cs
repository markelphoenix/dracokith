using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.App;

/// <summary>
/// Programmatically generates crisp hi-bit pixel-art <see cref="ImageTexture"/> assets (zero external
/// art dependencies), dynamic 3-Slot Aspect Loom Dragon sprites, 9 enemy/boss sprites, world interactables,
/// Yoshikawa-framed 96x96 portrait cards, and preconfigured 2.5D shader materials.
/// Pair with <c>Nearest</c> texture filtering for razor-sharp pixels.
/// </summary>
public static class ProceduralSpriteFactory
{
    public const string BillboardShaderPath = "res://assets/shaders/billboard_sprite_25d.gdshader";
    public const string WallDitherShaderPath = "res://assets/shaders/wall_dither_cutout.gdshader";

    private static readonly Dictionary<string, ImageTexture> Cache = new(StringComparer.Ordinal);
    private static Shader? _billboardShader;
    private static Shader? _wallDitherShader;

    private static readonly Color InkOutline = new("#14121B");
    private static readonly Color SkinLight = new("#F5D6BE");
    private static readonly Color SkinShadow = new("#C89B7B");
    private static readonly Color PorcelainSkin = new("#EFEAE0");
    private static readonly Color PorcelainShadow = new("#C7C0B5");
    private static readonly Color SteelLight = new("#DDE5EE");
    private static readonly Color SteelMid = new("#8C99AA");

    /// <summary>
    /// Clears and releases all cached procedural textures and shader references.
    /// </summary>
    public static void ClearCache()
    {
        foreach (ImageTexture tex in Cache.Values)
        {
            tex.Dispose();
        }
        Cache.Clear();

        _billboardShader?.Dispose();
        _billboardShader = null;
        _wallDitherShader?.Dispose();
        _wallDitherShader = null;
    }

    // =========================================================================
    // Shader & Crisp Nearest-Filter Helpers
    // =========================================================================

    public static ShaderMaterial CreateBillboardMaterial(
        Texture2D texture,
        Color? auraColor = null,
        float auraStrength = 0.0f,
        bool spherical = false)
    {
        _billboardShader ??= GD.Load<Shader>(BillboardShaderPath);
        var mat = new ShaderMaterial
        {
            Shader = _billboardShader
        };
        mat.SetShaderParameter("albedo_texture", texture);
        mat.SetShaderParameter("billboard_mode", spherical ? 1 : 0);
        mat.SetShaderParameter("aura_color", auraColor ?? UiThemeFactory.DraconicAzure);
        mat.SetShaderParameter("aura_strength", auraStrength);
        return mat;
    }

    public static ShaderMaterial CreateWallDitherMaterial(
        Color albedoColor,
        float cutoutRadius = 2.6f,
        float roughness = 0.85f)
    {
        _wallDitherShader ??= GD.Load<Shader>(WallDitherShaderPath);
        var mat = new ShaderMaterial
        {
            Shader = _wallDitherShader
        };
        mat.SetShaderParameter("albedo_color", albedoColor);
        mat.SetShaderParameter("cutout_radius", cutoutRadius);
        mat.SetShaderParameter("roughness", roughness);
        return mat;
    }

    public static void ApplyNearestFilter(Sprite3D sprite)
    {
        sprite.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
    }

    public static void ApplyNearestFilter(TextureRect rect)
    {
        rect.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
    }

    // =========================================================================
    // 1. Hero Sprites (32x48 Hi-Bit Pixel Art)
    // =========================================================================

    public static ImageTexture GetHeroSprite(HeroDefinition hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        string key = $"hero|{hero.Id}|{hero.Palette.Primary}|{hero.Palette.Secondary}|{hero.Palette.Accent}";
        if (Cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        Color primary = ParseHex(hero.Palette.Primary, new Color("#3B5B8A"));
        Color secondary = ParseHex(hero.Palette.Secondary, new Color("#D99B52"));
        Color accent = ParseHex(hero.Palette.Accent, new Color("#38D4E8"));

        var tex = BuildHeroTexture(hero.Id, primary, secondary, accent);
        Cache[key] = tex;
        return tex;
    }

    public static ImageTexture GetHeroSprite(string heroId, BalanceDatabase? db = null)
    {
        BalanceDatabase? resolvedDb = db ?? GameSession.Instance?.Db;
        if (resolvedDb is not null && resolvedDb.Heroes.TryGetValue(heroId, out HeroDefinition? def))
        {
            return GetHeroSprite(def);
        }

        (Color primary, Color secondary, Color accent) = GetFallbackHeroPalette(heroId);
        string key = $"hero_fallback|{heroId}";
        if (Cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        var tex = BuildHeroTexture(heroId, primary, secondary, accent);
        Cache[key] = tex;
        return tex;
    }

    private static ImageTexture BuildHeroTexture(string heroId, Color primary, Color secondary, Color accent)
    {
        var c = new PixelCanvas(32, 48);
        Color pDark = primary.Darkened(0.32f);
        Color pLight = primary.Lightened(0.24f);
        Color sDark = secondary.Darkened(0.30f);
        Color sLight = secondary.Lightened(0.22f);
        Color aGlow = accent.Lightened(0.28f);

        // Ground shadow ellipse
        c.FillEllipse(16, 44, 8, 2, new Color(0.05f, 0.05f, 0.08f, 0.45f));

        switch (heroId)
        {
            case "hero_kael":
            {
                // Flowing indigo scarf tail to left
                c.FillRect(5, 19, 7, 4, primary);
                c.FillRect(3, 21, 5, 4, pDark);
                c.FillRect(6, 20, 4, 2, pLight);
                // Boots & legs
                c.FillRect(12, 34, 3, 10, sDark);
                c.FillRect(17, 34, 3, 10, sDark);
                c.FillRect(12, 39, 3, 5, secondary);
                c.FillRect(17, 39, 3, 5, secondary);
                // Indigo cloak & ochre tunic
                c.FillRect(10, 21, 12, 14, primary);
                c.FillRect(12, 22, 8, 12, secondary);
                c.FillRect(11, 22, 2, 12, pLight);
                c.FillRect(19, 22, 2, 12, pDark);
                c.FillRect(12, 30, 8, 2, sDark); // belt
                // Glowing azure dragon-collar rune
                c.FillRect(14, 21, 4, 3, accent);
                c.Set(15, 22, aGlow);
                c.Set(16, 22, aGlow);
                // Head & spiky blue-indigo hair
                c.FillRect(12, 11, 8, 9, SkinLight);
                c.FillRect(12, 18, 8, 2, SkinShadow);
                c.Set(14, 15, new Color("#1D283A"));
                c.Set(18, 15, new Color("#1D283A"));
                c.FillRect(11, 8, 10, 5, pDark);
                c.FillRect(12, 7, 8, 3, primary);
                c.FillRect(10, 9, 2, 4, pDark);
                c.Set(12, 6, pLight);
                c.Set(16, 6, pLight);
                c.Set(19, 7, pLight);
                // Held glowing curved saber on right
                c.FillRect(21, 25, 3, 3, sDark); // hilt/gauntlet
                c.DrawLine(23, 26, 28, 10, accent);
                c.DrawLine(24, 25, 29, 11, aGlow);
                c.DrawLine(22, 24, 27, 11, SteelLight);
                c.Set(29, 9, Colors.White);
                break;
            }
            case "hero_lyra":
            {
                // Spread articulated feathered ivory wings behind shoulders
                c.FillEllipse(7, 21, 6, 4, primary);
                c.FillEllipse(5, 25, 4, 5, pDark);
                c.FillEllipse(8, 20, 4, 2, Colors.White);
                c.FillEllipse(25, 21, 6, 4, primary);
                c.FillEllipse(27, 25, 4, 5, pDark);
                c.FillEllipse(24, 20, 4, 2, Colors.White);
                // Feather tips
                c.DrawLine(2, 23, 6, 29, pDark);
                c.DrawLine(30, 23, 26, 29, pDark);
                // Legs & boots
                c.FillRect(13, 35, 2, 9, sDark);
                c.FillRect(17, 35, 2, 9, sDark);
                // Graceful ivory & cerulean tunic/sash
                c.FillRect(11, 22, 10, 15, primary);
                c.FillRect(12, 23, 8, 13, secondary);
                c.FillRect(13, 23, 6, 4, sLight);
                c.FillRect(14, 29, 4, 7, primary);
                c.FillRect(12, 28, 8, 2, accent); // gold waist sash
                // Head & sunlit gold hair + crest
                c.FillRect(12, 11, 8, 9, SkinLight);
                c.FillRect(12, 18, 8, 2, SkinShadow);
                c.Set(14, 15, secondary);
                c.Set(18, 15, secondary);
                c.FillRect(11, 9, 10, 4, accent);
                c.FillRect(10, 12, 2, 8, accent.Darkened(0.18f));
                c.FillRect(20, 12, 2, 8, accent.Darkened(0.18f));
                c.FillRect(14, 8, 4, 2, aGlow);
                // Radiant Sun-Rod staff held on right
                c.DrawLine(24, 12, 24, 42, sDark);
                c.FillEllipse(24, 11, 3, 3, accent);
                c.Set(24, 11, Colors.White);
                break;
            }
            case "hero_torin":
            {
                // Curved striped feline tail arching left
                c.DrawLine(12, 33, 5, 31, primary);
                c.DrawLine(5, 31, 3, 25, primary);
                c.DrawLine(3, 25, 5, 22, pDark);
                c.Set(7, 31, pDark);
                c.Set(4, 28, pDark);
                // Athletic legs in crouched agile stance
                c.FillRect(11, 33, 3, 11, pDark);
                c.FillRect(18, 33, 3, 11, pDark);
                c.FillRect(11, 39, 3, 5, sDark);
                c.FillRect(18, 39, 3, 5, sDark);
                // Forest ranger vest & tawny arms
                c.FillRect(11, 22, 10, 12, secondary);
                c.FillRect(12, 23, 8, 10, sLight);
                c.FillRect(10, 20, 12, 4, secondary); // scarf
                c.FillRect(12, 21, 8, 2, accent); // scarf clasp
                // Felkin head + pointed striped ears
                c.FillRect(12, 12, 8, 8, primary);
                c.FillRect(13, 16, 6, 4, pLight); // muzzle
                c.Set(14, 15, accent); // amber eyes
                c.Set(18, 15, accent);
                // Pointed feline ears
                c.DrawTri(11, 13, 12, 7, 15, 11, primary);
                c.DrawTri(20, 13, 19, 7, 16, 11, primary);
                c.Set(12, 9, pDark);
                c.Set(19, 9, pDark);
                // Twin curved gleaming daggers (left & right)
                c.DrawLine(9, 27, 4, 33, SteelLight);
                c.DrawLine(10, 27, 5, 32, SteelMid);
                c.DrawLine(22, 27, 27, 21, SteelLight);
                c.DrawLine(23, 27, 28, 22, SteelMid);
                break;
            }
            case "hero_brenna":
            {
                // Heavy armored greaves (tall commanding build)
                c.FillRect(11, 33, 4, 11, pDark);
                c.FillRect(17, 33, 4, 11, pDark);
                c.FillRect(11, 36, 4, 3, secondary);
                c.FillRect(17, 36, 4, 3, secondary);
                // Sculpted terracotta chestplate & wide bronze pauldrons
                c.FillRect(9, 19, 14, 15, primary);
                c.FillRect(11, 20, 10, 12, pLight);
                c.FillRect(13, 22, 6, 6, secondary); // breastplate trim
                c.FillRect(7, 19, 5, 6, secondary); // left pauldron
                c.FillRect(20, 19, 5, 6, secondary); // right pauldron
                c.FillRect(8, 20, 3, 2, sLight);
                c.FillRect(21, 20, 3, 2, sLight);
                // Jade crest plume behind helm
                c.FillRect(14, 5, 4, 4, accent);
                c.FillRect(15, 4, 3, 2, aGlow);
                // Head & curved Ironhorn ram horns
                c.FillRect(12, 10, 8, 9, SkinLight);
                c.FillRect(11, 9, 10, 3, primary); // helm brow
                c.Set(14, 14, new Color("#2D1C18"));
                c.Set(18, 14, new Color("#2D1C18"));
                // Sweeping curved horns
                c.DrawLine(11, 10, 7, 7, sLight);
                c.DrawLine(7, 7, 6, 12, secondary);
                c.DrawLine(20, 10, 24, 7, sLight);
                c.DrawLine(24, 7, 25, 12, secondary);
                // Heavy Tower-Maul / Greataxe across right shoulder
                c.DrawLine(23, 38, 26, 9, sDark);
                c.FillRect(22, 7, 8, 9, SteelMid);
                c.FillRect(24, 8, 5, 7, SteelLight);
                c.FillRect(23, 10, 6, 2, accent);
                break;
            }
            case "hero_juno":
            {
                // Workshop boots & leggings
                c.FillRect(12, 34, 3, 10, sDark);
                c.FillRect(17, 34, 3, 10, sDark);
                c.FillRect(12, 40, 3, 4, accent.Darkened(0.35f));
                c.FillRect(17, 40, 3, 4, accent.Darkened(0.35f));
                // Crimson gearwright coat & slate tool-vest
                c.FillRect(10, 21, 12, 14, primary);
                c.FillRect(12, 22, 8, 12, secondary);
                c.FillRect(10, 21, 3, 13, pLight);
                c.FillRect(19, 21, 3, 13, pDark);
                c.FillRect(11, 29, 10, 2, accent); // brass utility belt
                // Head & tousled crimson hair
                c.FillRect(12, 11, 8, 9, SkinLight);
                c.FillRect(12, 18, 8, 2, SkinShadow);
                c.Set(14, 15, new Color("#263A2E"));
                c.Set(18, 15, new Color("#263A2E"));
                c.FillRect(10, 8, 12, 5, primary);
                c.FillRect(11, 7, 9, 2, pLight);
                c.FillRect(9, 11, 2, 5, pDark);
                c.FillRect(21, 11, 2, 5, pDark);
                // Iconic shiny brass brow-goggles perched on forehead!
                c.FillRect(11, 10, 10, 3, accent);
                c.FillRect(12, 11, 3, 2, new Color("#8DF2FF"));
                c.FillRect(17, 11, 3, 2, new Color("#8DF2FF"));
                // Copper-coil rotary brass carbine rifle held diagonally across body
                c.DrawLine(8, 29, 28, 22, secondary);
                c.DrawLine(9, 28, 27, 21, SteelMid);
                c.FillRect(19, 22, 5, 3, accent); // glowing copper coils
                c.Set(28, 21, aGlow); // muzzle spark
                break;
            }
            case "hero_nyssa":
            {
                // Flowing deep-jade botanical cloak sweeping to ground
                c.DrawTri(16, 19, 8, 42, 24, 42, primary);
                c.FillRect(11, 22, 10, 19, primary);
                c.FillRect(13, 23, 6, 17, pLight);
                c.FillRect(12, 34, 8, 6, pDark);
                // Sculpted porcelain pauldrons & collar
                c.FillRect(9, 20, 14, 4, secondary);
                c.FillRect(10, 20, 12, 2, PorcelainSkin);
                // Violet botanical blossoms along cloak hem
                c.Set(11, 37, accent);
                c.Set(16, 39, aGlow);
                c.Set(20, 36, accent);
                // Ethereal porcelain face & flowing vine-hair
                c.FillRect(12, 11, 8, 9, PorcelainSkin);
                c.FillRect(12, 18, 8, 2, PorcelainShadow);
                c.Set(14, 15, accent); // glowing umbral eyes
                c.Set(18, 15, accent);
                c.FillRect(10, 8, 12, 4, pDark);
                c.FillRect(9, 11, 3, 12, primary); // flowing vine-hair strands
                c.FillRect(20, 11, 3, 12, primary);
                c.Set(10, 14, accent);
                c.Set(21, 16, accent);
                // Floating glowing umbral crystal & lantern staff on right
                c.DrawLine(25, 19, 25, 42, sDark);
                c.FillEllipse(25, 13, 3, 4, accent);
                c.FillRect(24, 11, 2, 4, aGlow);
                c.Set(25, 12, Colors.White);
                break;
            }
            default:
            {
                // Clean generic adventurer silhouette fallback
                c.FillRect(12, 34, 3, 10, sDark);
                c.FillRect(17, 34, 3, 10, sDark);
                c.FillRect(10, 21, 12, 14, primary);
                c.FillRect(12, 22, 8, 12, secondary);
                c.FillRect(12, 11, 8, 9, SkinLight);
                c.FillRect(11, 8, 10, 4, pDark);
                c.FillRect(14, 22, 4, 3, accent);
                break;
            }
        }

        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    // =========================================================================
    // 2. Dynamic Modular Dragon Sprite Builder (64x64)
    // =========================================================================

    /// <summary>
    /// Dynamically composes a 64x64 hi-bit Dragon sprite from Chassis, optional Affinity,
    /// optional Catalyst, and optional Ally-Resonance Hybrid with tri-tone palette swaps,
    /// elemental crest/wings, catalyst motifs, and outer aura glow.
    /// </summary>
    public static ImageTexture GetDragonSprite(
        ChassisDefinition chassis,
        AffinityDefinition? affinity = null,
        CatalystDefinition? catalyst = null,
        AllyHybridDefinition? hybrid = null)
    {
        ArgumentNullException.ThrowIfNull(chassis);

        string key = $"dragon|{chassis.Id}|{affinity?.Id ?? "none"}|{catalyst?.Id ?? "none"}|{hybrid?.Id ?? "none"}";
        if (Cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        // Resolve tri-tone palette layering: Hybrid/Chassis base -> Affinity tint -> Catalyst shift.
        HeroPalette? basePal = hybrid?.Palette ?? chassis.Palette;
        Color primary = ParseHex(basePal?.Primary, new Color("#38D4E8"));
        Color secondary = ParseHex(basePal?.Secondary, new Color("#2B567D"));
        Color accent = ParseHex(basePal?.Accent, new Color("#7EF0FF"));

        if (affinity?.Palette is not null)
        {
            Color affPrim = ParseHex(affinity.Palette.Primary, primary);
            Color affSec = ParseHex(affinity.Palette.Secondary, secondary);
            Color affAcc = ParseHex(affinity.Palette.Accent, accent);
            float blendWeight = hybrid is not null ? 0.42f : 0.65f;
            primary = primary.Lerp(affPrim, blendWeight);
            secondary = secondary.Lerp(affSec, 0.38f);
            accent = accent.Lerp(affAcc, 0.72f);
        }

        if (catalyst is not null)
        {
            if (catalyst.InvertsElementAndStats)
            {
                // Invert: high-contrast obsidian-violet refraction
                primary = primary.Lerp(new Color("#582C83"), 0.50f);
                secondary = secondary.Lerp(new Color("#1C152B"), 0.45f);
                accent = new Color("#C864FF");
            }
            else if (catalyst.EnablesTwoStepCatastrophe)
            {
                // Ascend: radiant celestial gold trim
                secondary = secondary.Lerp(new Color("#F4D26A"), 0.55f);
                accent = accent.Lerp(new Color("#FFE484"), 0.65f);
            }
            else if (catalyst.AutoPassFeral)
            {
                // Anchor: serene jade-teal resonance bands
                secondary = secondary.Lerp(new Color("#3B8C84"), 0.45f);
                accent = accent.Lerp(new Color("#4FD1C5"), 0.55f);
            }
        }

        Color auraColor = ParseHex(
            catalyst?.AuraHex ?? affinity?.AuraHex ?? hybrid?.AuraHex ?? chassis.AuraHex,
            accent);

        var c = new PixelCanvas(64, 64);
        Color pDark = primary.Darkened(0.32f);
        Color pLight = primary.Lightened(0.24f);
        Color sDark = secondary.Darkened(0.28f);
        Color sLight = secondary.Lightened(0.24f);
        Color aBright = accent.Lightened(0.32f);

        // Ground shadow
        c.FillEllipse(32, 57, 20, 4, new Color(0.04f, 0.04f, 0.08f, 0.48f));

        // 1. Silhouette body by Chassis / Bond Hybrid
        if (chassis.IsBondHybrid && hybrid is not null)
        {
            DrawBondHybridBody(c, hybrid.Id, primary, pDark, pLight, secondary, sDark, sLight, accent, aBright);
        }
        else if (string.Equals(chassis.Id, "chassis_vanguard", StringComparison.Ordinal))
        {
            DrawVanguardDragonBody(c, primary, pDark, pLight, secondary, sDark, sLight, accent, aBright);
        }
        else
        {
            DrawWhelpDragonBody(c, primary, pDark, pLight, secondary, sDark, sLight, accent, aBright);
        }

        // 2. Elemental Affinity Crest & Wing Accent Overlay
        if (affinity is not null)
        {
            DrawAffinityOverlay(c, affinity.Element, accent, aBright);
        }

        // 3. Catalyst Signature Overlay (Crown / Lightning / Anchor Runes)
        if (catalyst is not null)
        {
            DrawCatalystOverlay(c, catalyst, auraColor);
        }

        // 4. Crisp 1px ink outline + luminous pixel aura sparkles
        c.ApplyDarkOutline(InkOutline);
        c.ApplyAuraHalo(auraColor, strength: (affinity is not null || catalyst is not null) ? 0.85f : 0.48f);

        var tex = c.ToTexture();
        Cache[key] = tex;
        return tex;
    }

    /// <summary>
    /// Convenience overload resolving Chassis/Affinity/Catalyst/Hybrid definitions directly from <see cref="BalanceDatabase"/>.
    /// </summary>
    public static ImageTexture GetDragonSprite(
        BalanceDatabase db,
        string chassisId,
        string? affinityId = null,
        string? catalystId = null,
        string? partnerHeroId = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        ChassisDefinition chassis = db.Chassis.TryGetValue(chassisId, out ChassisDefinition? ch)
            ? ch
            : db.Chassis.Values.First();
        AffinityDefinition? affinity = !string.IsNullOrWhiteSpace(affinityId) && db.Affinities.TryGetValue(affinityId, out AffinityDefinition? af)
            ? af
            : null;
        CatalystDefinition? catalyst = !string.IsNullOrWhiteSpace(catalystId) && db.Catalysts.TryGetValue(catalystId, out CatalystDefinition? ca)
            ? ca
            : null;
        AllyHybridDefinition? hybrid = null;
        if (chassis.IsBondHybrid && !string.IsNullOrWhiteSpace(partnerHeroId))
        {
            db.AllyHybridsByPartnerHeroId.TryGetValue(partnerHeroId, out hybrid);
            if (hybrid is null)
            {
                db.AllyHybrids.TryGetValue(partnerHeroId, out hybrid);
            }
        }

        return GetDragonSprite(chassis, affinity, catalyst, hybrid);
    }

    private static void DrawWhelpDragonBody(
        PixelCanvas c, Color p, Color pD, Color pL, Color s, Color sD, Color sL, Color a, Color aB)
    {
        // Sweeping bat-like wings
        c.DrawTri(28, 28, 7, 13, 12, 34, pD);
        c.DrawTri(27, 29, 10, 16, 15, 32, a.Darkened(0.20f));
        c.DrawTri(36, 28, 57, 13, 52, 34, pD);
        c.DrawTri(37, 29, 54, 16, 49, 32, a.Darkened(0.20f));
        c.DrawLine(28, 27, 7, 13, pL);
        c.DrawLine(36, 27, 57, 13, pL);
        // Sinuous curled tail
        c.DrawLine(36, 44, 51, 47, pD);
        c.DrawLine(51, 47, 56, 39, p);
        c.DrawTri(56, 39, 59, 34, 53, 36, a);
        // Legs & claws
        c.FillRect(22, 42, 6, 12, pD);
        c.FillRect(36, 42, 6, 12, pD);
        c.FillRect(20, 52, 8, 3, sL);
        c.FillRect(36, 52, 8, 3, sL);
        // Compact arched drake torso + plated belly
        c.FillEllipse(32, 37, 11, 10, p);
        c.FillEllipse(32, 39, 7, 7, sL);
        c.FillEllipse(32, 34, 4, 4, a);
        c.FillEllipse(32, 34, 2, 2, aB);
        // Neck & classic horned dragon head
        c.FillRect(28, 19, 8, 12, p);
        c.FillEllipse(31, 17, 8, 6, pL);
        c.FillRect(22, 16, 7, 4, p); // snout
        c.Set(26, 15, aB); // fierce glowing eye
        c.Set(27, 15, Colors.White);
        // Twin swept horns
        c.DrawLine(32, 13, 39, 7, sL);
        c.DrawLine(35, 14, 42, 10, s);
    }

    private static void DrawVanguardDragonBody(
        PixelCanvas c, Color p, Color pD, Color pL, Color s, Color sD, Color sL, Color a, Color aB)
    {
        // Sweeping bladed armored wings
        c.DrawTri(24, 25, 4, 10, 10, 38, sD);
        c.DrawTri(24, 27, 8, 15, 14, 34, p);
        c.DrawTri(40, 25, 60, 10, 54, 38, sD);
        c.DrawTri(40, 27, 56, 15, 50, 34, p);
        c.DrawLine(4, 10, 10, 38, a);
        c.DrawLine(60, 10, 54, 38, a);
        // Heavy armored tail
        c.DrawLine(38, 45, 54, 51, pD);
        c.DrawLine(54, 51, 59, 43, s);
        // Armored legs & broad stance
        c.FillRect(19, 39, 8, 16, pD);
        c.FillRect(37, 39, 8, 16, pD);
        c.FillRect(19, 44, 8, 4, s);
        c.FillRect(37, 44, 8, 4, s);
        // Broad armored chest & pauldrons
        c.FillEllipse(32, 33, 14, 12, p);
        c.FillRect(22, 24, 20, 15, s);
        c.FillRect(25, 26, 14, 11, pL);
        c.FillEllipse(17, 25, 6, 5, sL);
        c.FillEllipse(47, 25, 6, 5, sL);
        // Glowing draconic core crystal on chest
        c.FillEllipse(32, 31, 4, 5, a);
        c.FillRect(31, 29, 2, 4, Colors.White);
        // Swept lance-horned dragon knight head
        c.FillEllipse(32, 16, 8, 6, pL);
        c.FillRect(28, 14, 8, 5, sL); // visor crest
        c.Set(29, 16, aB);
        c.Set(35, 16, aB);
        c.DrawLine(27, 13, 17, 6, sL);
        c.DrawLine(37, 13, 47, 6, sL);
    }

    private static void DrawBondHybridBody(
        PixelCanvas c, string hybridId, Color p, Color pD, Color pL, Color s, Color sD, Color sL, Color a, Color aB)
    {
        switch (hybridId)
        {
            case "hybrid_lyra": // Sky-Seraph Wyrm: quadruple feathered wings + radiant sun halo
                c.DrawRing(32, 16, 11, 2, aB);
                c.FillEllipse(13, 22, 11, 5, pL);
                c.FillEllipse(51, 22, 11, 5, pL);
                c.FillEllipse(15, 34, 9, 4, sL);
                c.FillEllipse(49, 34, 9, 4, sL);
                c.FillEllipse(32, 35, 9, 13, p);
                c.FillEllipse(32, 36, 5, 9, s);
                c.FillEllipse(32, 17, 7, 6, pL);
                c.Set(29, 16, a);
                c.Set(35, 16, a);
                c.FillRect(27, 46, 10, 9, s);
                break;

            case "hybrid_torin": // Gale-Stalker Drake: sleek panther-wyrm w/ twin gale claws
                c.DrawLine(42, 43, 58, 34, p);
                c.DrawLine(58, 34, 54, 24, a);
                c.FillEllipse(33, 38, 15, 8, p);
                c.FillEllipse(33, 40, 10, 4, sL);
                c.FillRect(17, 42, 5, 13, pD);
                c.FillRect(26, 43, 5, 12, pD);
                c.FillRect(39, 42, 5, 13, pD);
                c.DrawLine(15, 53, 10, 48, aB); // gale blade claws
                c.DrawLine(24, 53, 19, 49, aB);
                c.FillEllipse(20, 26, 8, 6, pL); // fierce feline-drake head
                c.DrawTri(17, 22, 18, 14, 23, 21, p);
                c.DrawTri(24, 22, 26, 14, 28, 22, p);
                c.Set(17, 25, aB);
                c.DrawLine(25, 30, 45, 22, a); // wind-fin spine
                break;

            case "hybrid_brenna": // Ironhorn Behemoth: massive fortress wyrm w/ colossal ram horns
                c.FillEllipse(32, 37, 19, 14, p);
                c.FillRect(16, 26, 32, 16, s);
                c.FillRect(20, 29, 24, 11, pL);
                c.FillRect(15, 45, 9, 11, pD);
                c.FillRect(40, 45, 9, 11, pD);
                c.FillEllipse(13, 27, 7, 6, sL);
                c.FillEllipse(51, 27, 7, 6, sL);
                c.FillEllipse(32, 20, 9, 7, pL);
                // Colossal curved ram horns
                c.DrawLine(24, 17, 10, 10, sL);
                c.DrawLine(10, 10, 9, 21, s);
                c.DrawLine(40, 17, 54, 10, sL);
                c.DrawLine(54, 10, 55, 21, s);
                c.FillRect(29, 32, 6, 6, a); // jade core
                c.Set(29, 19, aB);
                c.Set(35, 19, aB);
                break;

            case "hybrid_juno": // Pyro-Coil Wyvern: mechanical brass-turbine wing wyvern
                c.DrawTri(25, 28, 5, 14, 11, 37, s);
                c.DrawTri(39, 28, 59, 14, 53, 37, s);
                c.FillRect(15, 19, 6, 12, a); // left rotary flame coil
                c.FillRect(43, 19, 6, 12, a); // right rotary flame coil
                c.FillRect(16, 15, 4, 5, aB); // exhaust flames
                c.FillRect(44, 15, 4, 5, aB);
                c.FillEllipse(32, 36, 12, 11, p);
                c.FillEllipse(32, 37, 7, 7, sL);
                c.FillRect(23, 45, 6, 10, sD);
                c.FillRect(35, 45, 6, 10, sD);
                c.FillEllipse(32, 18, 8, 6, pL);
                c.FillRect(25, 15, 14, 4, a); // brass wyvern visor goggles
                c.FillRect(27, 16, 3, 2, new Color("#8DF2FF"));
                c.FillRect(34, 16, 3, 2, new Color("#8DF2FF"));
                break;

            case "hybrid_nyssa": // Relic-Bloom Leviathan: coiled porcelain-jade botanical serpent
                c.DrawRing(32, 40, 15, 5, p);
                c.DrawRing(32, 39, 13, 2, sL);
                c.FillEllipse(32, 30, 8, 14, pL);
                c.FillEllipse(32, 16, 8, 6, sL); // porcelain serpent head
                c.Set(29, 15, aB);
                c.Set(35, 15, aB);
                // Floating violet blossoms & crystal petals
                c.FillEllipse(14, 24, 4, 4, a);
                c.FillEllipse(50, 24, 4, 4, a);
                c.FillEllipse(18, 46, 3, 3, aB);
                c.FillEllipse(46, 46, 3, 3, aB);
                c.FillEllipse(32, 7, 3, 4, aB);
                break;

            default:
                DrawWhelpDragonBody(c, p, pD, pL, s, sD, sL, a, aB);
                break;
        }
    }

    private static void DrawAffinityOverlay(PixelCanvas c, ElementType element, Color accent, Color bright)
    {
        switch (element)
        {
            case ElementType.Fire:
                // Flickering flame plumes along crown & wingtips
                c.DrawTri(32, 4, 28, 12, 36, 12, accent);
                c.DrawTri(32, 6, 30, 11, 34, 11, bright);
                c.FillEllipse(8, 12, 3, 4, accent);
                c.FillEllipse(56, 12, 3, 4, accent);
                break;
            case ElementType.Wind:
                // Sweeping emerald gale ribbons
                c.DrawLine(6, 20, 18, 14, bright);
                c.DrawLine(58, 20, 46, 14, bright);
                c.DrawLine(8, 42, 20, 46, accent);
                c.DrawLine(56, 42, 44, 46, accent);
                break;
            case ElementType.Water:
                // Hydro-fin crests & orbiting water droplets
                c.FillEllipse(12, 14, 3, 3, bright);
                c.FillEllipse(52, 14, 3, 3, bright);
                c.FillEllipse(10, 38, 2, 3, accent);
                c.FillEllipse(54, 38, 2, 3, accent);
                break;
            case ElementType.Earth:
                // Crystalline bastion stone plates on flanks
                c.DrawTri(12, 36, 7, 46, 17, 46, accent);
                c.DrawTri(52, 36, 47, 46, 57, 46, accent);
                c.Set(12, 39, bright);
                c.Set(52, 39, bright);
                break;
        }
    }

    private static void DrawCatalystOverlay(PixelCanvas c, CatalystDefinition catalyst, Color auraColor)
    {
        Color bright = auraColor.Lightened(0.35f);
        if (catalyst.EnablesTwoStepCatastrophe)
        {
            // Ascend: twin celestial halo crown above head
            c.DrawRing(32, 9, 8, 1, bright);
            c.Set(32, 3, Colors.White);
        }
        else if (catalyst.InvertsElementAndStats)
        {
            // Invert: crackling diagonal violet refraction arcs
            c.DrawLine(10, 8, 18, 18, bright);
            c.DrawLine(54, 8, 46, 18, bright);
            c.DrawLine(12, 52, 20, 44, auraColor);
            c.DrawLine(52, 52, 44, 44, auraColor);
        }
        else if (catalyst.AutoPassFeral)
        {
            // Anchor: stabilizing jade-teal hexagonal ring framing the chest
            c.DrawRing(32, 34, 16, 1, auraColor);
            c.FillRect(15, 33, 3, 3, bright);
            c.FillRect(46, 33, 3, 3, bright);
        }
    }

    // =========================================================================
    // 3. All 9 Enemies & Bosses (40x40 Standard, 64x64 Bosses & Practice Golem)
    // =========================================================================

    public static ImageTexture GetEnemySprite(EnemyDefinition enemy)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        return GetEnemySprite(enemy.Id);
    }

    public static ImageTexture GetEnemySprite(string enemyId)
    {
        string key = $"enemy|{enemyId}";
        if (Cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        ImageTexture tex = enemyId switch
        {
            "enemy_meadow_slime" => BuildMeadowSlime(),
            "enemy_thorn_boar" => BuildThornBoar(),
            "enemy_gale_harpy" => BuildGaleHarpy(),
            "enemy_copper_drone" => BuildCopperDrone(),
            "enemy_spore_mite" => BuildSporeMite(),
            "boss_mire_broodmother" => BuildMireBroodmother(),
            "boss_aegis_warden" => BuildAegisWarden(),
            "boss_hollow_arbiter" => BuildHollowArbiter(),
            "enemy_practice_golem" => BuildPracticeGolem(),
            "enemy_valley_wolf" or "valley_wolf" => BuildValleyWolf(),
            _ => BuildGenericEnemyFallback(enemyId)
        };

        Cache[key] = tex;
        return tex;
    }

    private static ImageTexture BuildMeadowSlime()
    {
        var c = new PixelCanvas(40, 40);
        c.FillEllipse(20, 34, 12, 3, new Color(0.05f, 0.08f, 0.10f, 0.42f));
        // Translucent aqua-mint dome body
        c.FillEllipse(20, 25, 12, 10, new Color("#4BC8B8"));
        c.FillEllipse(20, 26, 10, 8, new Color("#6EE6D6"));
        c.FillEllipse(16, 20, 4, 3, new Color("#C8FFF8")); // glossy highlight
        // Leaf sprout atop head
        c.DrawLine(20, 15, 20, 10, new Color("#3A8B45"));
        c.FillEllipse(24, 11, 4, 2, new Color("#67C95C"));
        c.FillEllipse(16, 12, 3, 2, new Color("#4FA84B"));
        // Expressive eyes
        c.FillRect(15, 24, 2, 4, InkOutline);
        c.FillRect(23, 24, 2, 4, InkOutline);
        c.Set(15, 24, Colors.White);
        c.Set(23, 24, Colors.White);
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildThornBoar()
    {
        var c = new PixelCanvas(40, 40);
        c.FillEllipse(20, 35, 13, 3, new Color(0.05f, 0.05f, 0.08f, 0.42f));
        // Hooved legs
        c.FillRect(11, 28, 4, 7, new Color("#5A3624"));
        c.FillRect(24, 28, 4, 7, new Color("#5A3624"));
        // Stocky russet boar body
        c.FillEllipse(21, 24, 12, 8, new Color("#8A4E32"));
        c.FillEllipse(20, 22, 10, 5, new Color("#A86544"));
        // Thorny green bramble crest along back
        c.DrawTri(16, 16, 19, 10, 22, 16, new Color("#4A8540"));
        c.DrawTri(22, 17, 26, 11, 29, 17, new Color("#3B6E32"));
        c.DrawTri(12, 18, 14, 12, 17, 17, new Color("#62A854"));
        // Snout, angry eye, curved ivory tusks
        c.FillEllipse(10, 24, 4, 4, new Color("#B57B5E"));
        c.Set(13, 21, new Color("#FF5533"));
        c.DrawLine(9, 26, 5, 22, new Color("#F5EFE0"));
        c.DrawLine(11, 27, 7, 23, new Color("#F5EFE0"));
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildValleyWolf()
    {
        var c = new PixelCanvas(40, 40);
        c.FillEllipse(20, 35, 12, 3, new Color(0.05f, 0.05f, 0.08f, 0.42f));
        c.FillRect(12, 27, 3, 8, new Color("#5B6675"));
        c.FillRect(24, 27, 3, 8, new Color("#5B6675"));
        c.FillEllipse(20, 23, 11, 6, new Color("#7E8A9B"));
        c.FillEllipse(11, 18, 5, 5, new Color("#9BA7B8"));
        c.DrawTri(10, 14, 11, 9, 14, 14, new Color("#5B6675"));
        c.DrawLine(30, 22, 36, 17, new Color("#9BA7B8"));
        c.Set(10, 17, new Color("#F4CA5E"));
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildGaleHarpy()
    {
        var c = new PixelCanvas(40, 40);
        c.FillEllipse(20, 36, 9, 2, new Color(0.05f, 0.05f, 0.08f, 0.35f));
        // Wide swept emerald-and-cream wings
        c.DrawTri(19, 19, 3, 8, 8, 25, new Color("#3D9E7A"));
        c.DrawTri(18, 20, 6, 12, 11, 23, new Color("#7EE3B8"));
        c.DrawTri(21, 19, 37, 8, 32, 25, new Color("#3D9E7A"));
        c.DrawTri(22, 20, 34, 12, 29, 23, new Color("#7EE3B8"));
        // Agile raptor body & talons
        c.FillEllipse(20, 21, 6, 8, new Color("#EFE8D5"));
        c.FillEllipse(20, 14, 5, 5, new Color("#3D9E7A"));
        c.DrawTri(16, 15, 12, 16, 16, 18, new Color("#F2C94C")); // golden beak
        c.Set(18, 13, new Color("#FFE45E"));
        c.DrawLine(17, 29, 15, 33, new Color("#D4A74E"));
        c.DrawLine(23, 29, 25, 33, new Color("#D4A74E"));
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildCopperDrone()
    {
        var c = new PixelCanvas(40, 40);
        c.FillEllipse(20, 36, 9, 2, new Color(0.04f, 0.07f, 0.09f, 0.38f));
        // Oxidized verdigris-copper outer gyroscope ring
        c.DrawRing(20, 19, 11, 3, new Color("#4F8E85"));
        c.DrawRing(20, 19, 9, 1, new Color("#B87344"));
        // Central copper core & glowing amber-teal optic
        c.FillEllipse(20, 19, 6, 6, new Color("#9C5E36"));
        c.FillEllipse(20, 19, 4, 4, new Color("#213038"));
        c.FillEllipse(20, 19, 2, 2, new Color("#38F0E8"));
        // Arc prongs top/bottom/sides
        c.FillRect(18, 4, 4, 5, new Color("#C88652"));
        c.FillRect(18, 30, 4, 5, new Color("#C88652"));
        c.FillRect(4, 17, 5, 4, new Color("#5BA89B"));
        c.FillRect(31, 17, 5, 4, new Color("#5BA89B"));
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildSporeMite()
    {
        var c = new PixelCanvas(40, 40);
        c.FillEllipse(20, 35, 11, 3, new Color(0.06f, 0.04f, 0.09f, 0.42f));
        // 6 spindly chitin legs
        c.DrawLine(13, 27, 7, 33, new Color("#4B3359"));
        c.DrawLine(16, 28, 12, 34, new Color("#4B3359"));
        c.DrawLine(27, 27, 33, 33, new Color("#4B3359"));
        c.DrawLine(24, 28, 28, 34, new Color("#4B3359"));
        // Bulbous fungal cap & glowing toxic spore spots
        c.FillEllipse(20, 24, 9, 6, new Color("#584068"));
        c.FillEllipse(20, 18, 12, 7, new Color("#7E3B8A"));
        c.FillEllipse(15, 16, 2, 2, new Color("#C4FF5E"));
        c.FillEllipse(22, 15, 3, 2, new Color("#FF70E8"));
        c.FillEllipse(26, 18, 2, 2, new Color("#C4FF5E"));
        c.Set(16, 24, new Color("#FF6B9E"));
        c.Set(24, 24, new Color("#FF6B9E"));
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildMireBroodmother()
    {
        var c = new PixelCanvas(64, 64);
        c.FillEllipse(32, 57, 22, 4, new Color(0.06f, 0.04f, 0.09f, 0.48f));
        // Spindly matriarch limbs & pincers
        c.DrawLine(18, 42, 7, 54, new Color("#432E52"));
        c.DrawLine(22, 46, 14, 56, new Color("#432E52"));
        c.DrawLine(46, 42, 57, 54, new Color("#432E52"));
        c.DrawLine(42, 46, 50, 56, new Color("#432E52"));
        c.DrawLine(17, 34, 6, 26, new Color("#6B4278")); // left pincer
        c.DrawLine(47, 34, 58, 26, new Color("#6B4278")); // right pincer
        // Massive fungal body + tiered bioluminescent spore crown
        c.FillEllipse(32, 38, 16, 13, new Color("#5B3A6B"));
        c.FillEllipse(32, 23, 22, 11, new Color("#84388F"));
        c.FillEllipse(32, 17, 14, 7, new Color("#A64EB5"));
        // Glowing toxic spore nodes & floating clouds
        c.FillEllipse(20, 21, 3, 3, new Color("#B8FF5C"));
        c.FillEllipse(32, 16, 4, 3, new Color("#FF75EA"));
        c.FillEllipse(44, 21, 3, 3, new Color("#B8FF5C"));
        c.FillEllipse(10, 12, 3, 3, new Color("#B8FF5C", 0.85f));
        c.FillEllipse(54, 14, 3, 3, new Color("#FF75EA", 0.85f));
        // Multi-eyed brood face
        c.FillRect(24, 36, 3, 3, new Color("#D4FF66"));
        c.FillRect(30, 35, 4, 4, new Color("#FF5CE1"));
        c.FillRect(37, 36, 3, 3, new Color("#D4FF66"));
        c.ApplyDarkOutline(InkOutline);
        c.ApplyAuraHalo(new Color("#B85CE6"), 0.55f);
        return c.ToTexture();
    }

    private static ImageTexture BuildAegisWarden()
    {
        var c = new PixelCanvas(64, 64);
        c.FillEllipse(32, 57, 22, 4, new Color(0.04f, 0.06f, 0.09f, 0.50f));
        // Heavy Precursor legs & gold-and-slate chassis
        c.FillRect(20, 42, 9, 15, new Color("#3A4659"));
        c.FillRect(35, 42, 9, 15, new Color("#3A4659"));
        c.FillRect(16, 18, 32, 26, new Color("#4A5A70"));
        c.FillRect(20, 21, 24, 20, new Color("#C99E4C")); // gold chest plate
        c.FillRect(10, 18, 9, 16, new Color("#D9B25F")); // left heavy arm
        c.FillRect(45, 18, 9, 16, new Color("#D9B25F")); // right heavy arm
        // Crowned sentinel head + optic visor
        c.FillRect(24, 9, 16, 10, new Color("#3A4659"));
        c.FillRect(26, 12, 12, 3, new Color("#4CF2FF"));
        // Iconic glowing hexagonal cyan Flat Barrier shield held in front!
        c.FillEllipse(23, 36, 14, 15, new Color("#1D8FA8"));
        c.FillEllipse(23, 36, 11, 12, new Color("#38D8F0"));
        c.DrawRing(23, 36, 10, 2, new Color("#B8FCFF"));
        c.FillRect(21, 29, 4, 14, Colors.White);
        c.FillRect(16, 34, 14, 4, Colors.White);
        c.ApplyDarkOutline(InkOutline);
        c.ApplyAuraHalo(new Color("#38D8F0"), 0.70f);
        return c.ToTexture();
    }

    private static ImageTexture BuildHollowArbiter()
    {
        var c = new PixelCanvas(64, 64);
        c.FillEllipse(32, 58, 17, 3, new Color(0.05f, 0.04f, 0.09f, 0.48f));
        // Floating crescent spectral halo behind head
        c.DrawRing(32, 15, 12, 2, new Color("#D8C4FF"));
        // Tall regal silver-obsidian ceremonial robes
        c.DrawTri(32, 16, 15, 56, 49, 56, new Color("#262436"));
        c.DrawTri(32, 20, 21, 55, 43, 55, new Color("#3A3652"));
        c.FillRect(28, 22, 8, 32, new Color("#C8CEDB")); // silver stole
        c.FillRect(30, 24, 4, 28, new Color("#9B6BFF")); // umbral inlay
        // Hood & cracked porcelain mask
        c.FillEllipse(32, 16, 8, 9, new Color("#1E1B2B"));
        c.FillEllipse(32, 16, 6, 7, PorcelainSkin);
        c.DrawLine(33, 10, 35, 20, new Color("#554A6B")); // mask crack
        c.Set(29, 16, new Color("#FF5EA8"));
        c.Set(35, 16, new Color("#5EE8FF"));
        // Drawn twin-edged radiant/umbral duelist blade
        c.DrawLine(44, 34, 58, 8, new Color("#D8F0FF"));
        c.DrawLine(45, 35, 59, 9, new Color("#A675FF"));
        c.FillRect(41, 33, 6, 3, new Color("#E6C068")); // crossguard
        c.ApplyDarkOutline(InkOutline);
        c.ApplyAuraHalo(new Color("#9B6BFF"), 0.65f);
        return c.ToTexture();
    }

    private static ImageTexture BuildPracticeGolem()
    {
        var c = new PixelCanvas(64, 64);
        c.FillEllipse(32, 57, 20, 4, new Color(0.05f, 0.05f, 0.07f, 0.45f));
        // Sturdy timber-and-stone legs & arms
        c.FillRect(21, 44, 8, 13, new Color("#7D6B59"));
        c.FillRect(35, 44, 8, 13, new Color("#7D6B59"));
        c.FillRect(11, 23, 8, 18, new Color("#9C764D"));
        c.FillRect(45, 23, 8, 18, new Color("#9C764D"));
        // Broad stone-and-timber torso
        c.FillRect(19, 20, 26, 25, new Color("#A3835E"));
        c.FillRect(21, 22, 22, 21, new Color("#B8966E"));
        // Painted red & white bullseye training target on chest!
        c.FillEllipse(32, 32, 8, 8, new Color("#D94136"));
        c.FillEllipse(32, 32, 5, 5, new Color("#F5EFE2"));
        c.FillEllipse(32, 32, 2, 2, new Color("#D94136"));
        // Friendly square carved stone head + cyan rune eyes
        c.FillRect(24, 9, 16, 12, new Color("#8A8E96"));
        c.FillRect(26, 11, 12, 8, new Color("#A5AAB3"));
        c.FillRect(28, 14, 3, 2, UiThemeFactory.DraconicAzure);
        c.FillRect(33, 14, 3, 2, UiThemeFactory.DraconicAzure);
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildGenericEnemyFallback(string enemyId)
    {
        var c = new PixelCanvas(40, 40);
        int hash = Math.Abs(StringComparer.Ordinal.GetHashCode(enemyId));
        Color body = Color.FromHsv((hash % 360) / 360.0f, 0.55f, 0.78f);
        c.FillEllipse(20, 24, 11, 10, body);
        c.FillRect(15, 21, 3, 3, Colors.White);
        c.FillRect(22, 21, 3, 3, Colors.White);
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    // =========================================================================
    // 4. World Interactables, NPCs, Mentors & Haven Residents
    // =========================================================================

    public static ImageTexture GetWorldInteractableSprite(string interactableIdOrType)
    {
        string key = $"world|{interactableIdOrType}";
        if (Cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        ImageTexture tex = interactableIdOrType switch
        {
            "campfire" or "camp_alder_hearth" => BuildCampfireSprite(),
            "shrine" or "shrine_stone_bastion" or "obelisk" or "obs_ruins_obelisk_seal" => BuildShrineSprite(),
            "fishing_post" or "fish_hole_alder_bend" => BuildFishingPostSprite(),
            "npc_kipp_barter" or "kipp" => BuildNpcKippSprite(),
            "npc_respec_keeper" or "orlo" => BuildNpcOrloSprite(),
            "mentor_vess" => BuildMentorSprite(new Color("#5478A8"), new Color("#D4A84E"), new Color("#5EE8D8")),
            "mentor_osric" => BuildMentorSprite(new Color("#4E7D4A"), new Color("#C89B54"), new Color("#62C8E8")),
            "mentor_halda" => BuildMentorSprite(new Color("#9E4B38"), new Color("#D4A862"), new Color("#88C462")),
            "resident_bram" => BuildResidentSprite(new Color("#A64B32"), new Color("#D4A862")),
            "resident_tilli" => BuildResidentSprite(new Color("#3B8D86"), new Color("#E6D4A8")),
            "resident_corvo" => BuildResidentSprite(new Color("#5578B8"), new Color("#F2C94C")),
            "resident_sable" => BuildResidentSprite(new Color("#6B4E8A"), new Color("#D99B52")),
            "resident" => BuildResidentSprite(new Color("#5A7A68"), new Color("#D9B26A")),
            "obs_valley_bramble_gate" or "bramble" => BuildPropIcon(new Color("#3E7035"), new Color("#6EB854"), "bramble"),
            "obs_valley_cracked_boulder" or "boulder" => BuildPropIcon(new Color("#7E776B"), new Color("#B5AA98"), "boulder"),
            "obs_valley_locked_cache" or "chest" => BuildPropIcon(new Color("#8C5B32"), new Color("#F2C94C"), "chest"),
            "obs_valley_distant_winch" or "winch" => BuildPropIcon(new Color("#B87B36"), new Color("#FFE082"), "winch"),
            "obs_valley_sunken_pool" or "pool" => BuildPropIcon(new Color("#2A7EB5"), new Color("#7EE8FF"), "pool"),
            "obs_ruins_conduit_relay" or "conduit" => BuildPropIcon(new Color("#4C8E85"), new Color("#38F0E8"), "conduit"),
            "choice_reliquary_seal" or "moral_cradle" => BuildPropIcon(new Color("#4D588A"), new Color("#8EF2FF"), "cradle"),
            "vault_solvayne_echo_01" or "ng_plus_vault" => BuildPropIcon(new Color("#4C2A6E"), new Color("#D48CFF"), "vault"),
            _ when interactableIdOrType.StartsWith("forage", StringComparison.Ordinal) =>
                BuildPropIcon(new Color("#4F9446"), new Color("#F2B84B"), "forage"),
            _ => BuildPropIcon(new Color("#5C7699"), UiThemeFactory.AntiqueGold, "marker")
        };

        Cache[key] = tex;
        return tex;
    }

    private static ImageTexture BuildCampfireSprite()
    {
        var c = new PixelCanvas(32, 32);
        // Stone hearth ring
        c.FillEllipse(16, 25, 11, 5, new Color("#6F737A"));
        c.FillEllipse(16, 25, 8, 3, new Color("#2B231E"));
        // Crossed cedar logs
        c.DrawLine(9, 24, 23, 27, new Color("#7A4928"));
        c.DrawLine(23, 24, 9, 27, new Color("#5E351B"));
        // Layered lively flame
        c.DrawTri(16, 5, 9, 23, 23, 23, new Color("#E85A24"));
        c.DrawTri(16, 10, 11, 23, 21, 23, new Color("#FFA834"));
        c.DrawTri(16, 15, 13, 23, 19, 23, new Color("#FFF09E"));
        // Embers rising
        c.Set(12, 7, new Color("#FFD166"));
        c.Set(21, 9, new Color("#FF8844"));
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildShrineSprite()
    {
        var c = new PixelCanvas(32, 48);
        c.FillEllipse(16, 44, 10, 3, new Color(0.05f, 0.05f, 0.08f, 0.45f));
        // Mossy pedestal & obsidian monolith obelisk
        c.FillRect(8, 36, 16, 8, new Color("#545A63"));
        c.DrawTri(16, 5, 10, 38, 22, 38, new Color("#2E3544"));
        c.FillRect(11, 14, 10, 24, new Color("#3A4459"));
        // Moss accents
        c.FillRect(9, 34, 6, 4, new Color("#4E8F4B"));
        c.FillRect(18, 35, 5, 3, new Color("#3C733A"));
        // Glowing carved dragon rune
        c.FillRect(15, 16, 2, 14, UiThemeFactory.DraconicAzure);
        c.FillRect(12, 20, 8, 2, UiThemeFactory.DraconicAzure);
        c.FillRect(13, 25, 6, 2, new Color("#A8F8FF"));
        c.ApplyDarkOutline(InkOutline);
        c.ApplyAuraHalo(UiThemeFactory.DraconicAzure, 0.55f);
        return c.ToTexture();
    }

    private static ImageTexture BuildFishingPostSprite()
    {
        var c = new PixelCanvas(32, 32);
        // Timber pier post & sign arm
        c.FillRect(11, 8, 4, 21, new Color("#8A5E36"));
        c.FillRect(13, 10, 12, 3, new Color("#A37346"));
        // Fishing line + red/white bobber over blue water ripple
        c.DrawLine(23, 13, 23, 23, new Color("#E6ECF2"));
        c.FillEllipse(23, 24, 3, 3, new Color("#E0463A"));
        c.FillRect(21, 25, 5, 2, Colors.White);
        c.DrawLine(15, 29, 29, 29, new Color("#38A8E8"));
        c.DrawLine(18, 27, 27, 27, new Color("#8EE6FF"));
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildNpcKippSprite()
    {
        var c = new PixelCanvas(32, 48);
        c.FillEllipse(16, 44, 8, 2, new Color(0.05f, 0.05f, 0.08f, 0.42f));
        // Amphibious Pearl-Gill merchant w/ reed hat & barter pack
        c.FillRect(11, 35, 4, 9, new Color("#2D7E7A"));
        c.FillRect(17, 35, 4, 9, new Color("#2D7E7A"));
        c.FillEllipse(16, 29, 8, 8, new Color("#C89E54")); // barter tunic
        c.FillEllipse(23, 29, 4, 6, new Color("#8A5B32")); // pack
        c.FillEllipse(16, 19, 7, 5, new Color("#48B8A8")); // turquoise amphibian head
        c.FillRect(13, 17, 2, 2, new Color("#FFE65E")); // wide frog eyes
        c.FillRect(18, 17, 2, 2, new Color("#FFE65E"));
        // Wide conical woven reed hat
        c.DrawTri(16, 8, 5, 16, 27, 16, new Color("#D4B06A"));
        c.FillRect(12, 23, 8, 2, new Color("#F5F0E4")); // pearl necklace
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildNpcOrloSprite()
    {
        var c = new PixelCanvas(32, 48);
        c.FillEllipse(16, 44, 8, 2, new Color(0.05f, 0.05f, 0.08f, 0.42f));
        c.FillRect(10, 21, 12, 22, new Color("#394868")); // archivist robe
        c.FillRect(13, 22, 6, 20, new Color("#D4A856")); // gold trim
        c.FillRect(12, 11, 8, 9, SkinLight);
        c.FillRect(11, 17, 10, 4, new Color("#E4E8F0")); // silver beard
        c.FillRect(11, 8, 10, 4, new Color("#E4E8F0"));
        c.DrawRing(24, 24, 3, 1, UiThemeFactory.AntiqueGoldBright); // astrolabe
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildMentorSprite(Color robe, Color trim, Color emblem)
    {
        var c = new PixelCanvas(32, 48);
        c.FillEllipse(16, 44, 8, 2, new Color(0.05f, 0.05f, 0.08f, 0.42f));
        c.FillRect(10, 21, 12, 22, robe);
        c.FillRect(12, 22, 8, 20, robe.Lightened(0.18f));
        c.FillRect(10, 20, 12, 4, trim);
        c.FillRect(12, 11, 8, 9, SkinLight);
        c.FillRect(11, 8, 10, 4, trim.Darkened(0.25f));
        c.FillEllipse(16, 28, 3, 3, emblem);
        c.Set(14, 15, InkOutline);
        c.Set(18, 15, InkOutline);
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildResidentSprite(Color outfit, Color trim)
    {
        var c = new PixelCanvas(32, 48);
        c.FillEllipse(16, 44, 7, 2, new Color(0.05f, 0.05f, 0.08f, 0.40f));
        c.FillRect(12, 34, 3, 10, outfit.Darkened(0.35f));
        c.FillRect(17, 34, 3, 10, outfit.Darkened(0.35f));
        c.FillRect(11, 21, 10, 14, outfit);
        c.FillRect(12, 22, 8, 4, trim);
        c.FillRect(12, 12, 8, 8, SkinLight);
        c.FillRect(11, 9, 10, 4, trim.Darkened(0.30f));
        c.Set(14, 16, InkOutline);
        c.Set(18, 16, InkOutline);
        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    private static ImageTexture BuildPropIcon(Color primary, Color accent, string kind)
    {
        var c = new PixelCanvas(32, 32);
        switch (kind)
        {
            case "chest":
                c.FillRect(6, 13, 20, 13, primary);
                c.FillRect(6, 13, 20, 4, primary.Lightened(0.22f));
                c.FillRect(6, 18, 20, 2, accent);
                c.FillRect(14, 16, 4, 5, accent);
                break;
            case "boulder":
                c.FillEllipse(16, 19, 11, 9, primary);
                c.FillEllipse(14, 16, 7, 5, accent);
                c.DrawLine(12, 13, 18, 24, InkOutline);
                c.DrawLine(18, 17, 22, 22, InkOutline);
                break;
            case "bramble":
                c.FillEllipse(16, 18, 11, 9, primary);
                c.DrawLine(7, 22, 25, 12, accent);
                c.DrawLine(8, 13, 24, 24, accent);
                break;
            case "pool":
                c.FillEllipse(16, 20, 12, 7, primary);
                c.DrawRing(16, 20, 7, 1, accent);
                c.Set(16, 18, Colors.White);
                break;
            case "conduit" or "cradle" or "vault":
                c.FillRect(10, 6, 12, 22, primary);
                c.FillEllipse(16, 16, 5, 6, accent);
                c.Set(16, 15, Colors.White);
                break;
            default:
                c.FillEllipse(16, 17, 9, 9, primary);
                c.FillEllipse(16, 16, 4, 4, accent);
                break;
        }

        c.ApplyDarkOutline(InkOutline);
        return c.ToTexture();
    }

    // =========================================================================
    // 5. Yoshikawa-Framed Portrait Cards (96x96)
    // =========================================================================

    /// <summary>
    /// Generates a 96x96 Yoshikawa-framed illustrated portrait card with warm watercolor wash,
    /// ornate antique-gold frame, character bust &amp; expression tone, element badge, and nameplate.
    /// </summary>
    public static ImageTexture GetPortraitCard(HeroDefinition hero, string expression = "neutral")
    {
        ArgumentNullException.ThrowIfNull(hero);
        string expr = NormalizeExpression(expression);
        string key = $"portrait|{hero.Id}|{expr}|{hero.Palette.Primary}|{hero.Palette.Secondary}|{hero.Palette.Accent}";
        if (Cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        Color primary = ParseHex(hero.Palette.Primary, new Color("#3B5B8A"));
        Color secondary = ParseHex(hero.Palette.Secondary, new Color("#D99B52"));
        Color accent = ParseHex(hero.Palette.Accent, new Color("#38D4E8"));
        ElementType badgeElement = hero.FixedElements.Count > 0 ? hero.FixedElements[0] : ElementType.Physical;

        var tex = BuildPortraitCardTexture(hero.Id, hero.Name, primary, secondary, accent, badgeElement, expr);
        Cache[key] = tex;
        return tex;
    }

    public static ImageTexture GetPortraitCard(string actorId, BalanceDatabase? db = null, string expression = "neutral")
    {
        BalanceDatabase? resolvedDb = db ?? GameSession.Instance?.Db;
        string expr = NormalizeExpression(expression);

        if (resolvedDb is not null && resolvedDb.Heroes.TryGetValue(actorId, out HeroDefinition? heroDef))
        {
            return GetPortraitCard(heroDef, expr);
        }

        string key = $"portrait_actor|{actorId}|{expr}";
        if (Cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        (string label, Color primary, Color secondary, Color accent, ElementType elem) = ResolveActorPortraitMetadata(actorId, resolvedDb);
        var tex = BuildPortraitCardTexture(actorId, label, primary, secondary, accent, elem, expr);
        Cache[key] = tex;
        return tex;
    }

    private static ImageTexture BuildPortraitCardTexture(
        string actorId,
        string displayName,
        Color primary,
        Color secondary,
        Color accent,
        ElementType badgeElement,
        string expression)
    {
        var c = new PixelCanvas(96, 96);

        // 1. Warm Yoshikawa watercolor parchment backdrop tinted softly by character palette + expression
        Color washTint = expression switch
        {
            "happy" => accent.Lerp(new Color("#FFE49E"), 0.55f),
            "determined" => primary.Lerp(new Color("#E87A48"), 0.35f),
            "damaged" => new Color("#C84444"),
            "surprised" => new Color("#58D0E8"),
            _ => primary
        };

        for (int y = 0; y < 96; y++)
        {
            for (int x = 0; x < 96; x++)
            {
                float diag = ((x * 0.65f) + (y * 0.95f)) / 150.0f;
                float paperGrain = (((x * 13 + y * 29) & 7) - 3.5f) * 0.005f;
                Color bg = UiThemeFactory.ParchmentLight.Lerp(washTint, Math.Clamp(0.14f + diag * 0.24f, 0.10f, 0.42f));
                bg = new Color(
                    Math.Clamp(bg.R + paperGrain, 0f, 1f),
                    Math.Clamp(bg.G + paperGrain, 0f, 1f),
                    Math.Clamp(bg.B + paperGrain, 0f, 1f),
                    1.0f);
                c.Set(x, y, bg);
            }
        }

        // Soft decorative halo behind portrait bust
        c.FillEllipse(48, 42, 30, 28, new Color(accent, 0.22f));
        c.DrawRing(48, 42, 31, 1, new Color(UiThemeFactory.AntiqueGold, 0.65f));

        // 2. Character Upper-Body Bust Illustration (crisp expressive hi-bit bust)
        DrawPortraitBust(c, actorId, primary, secondary, accent, expression);

        // 3. Top-right Elemental Emblem Badge
        DrawElementBadge(c, 81, 15, badgeElement);

        // 4. Bottom Nameplate Ribbon + Pixel Lettering
        c.FillRect(4, 75, 88, 17, new Color("#1A2030", 0.94f));
        c.FillRect(4, 75, 88, 2, UiThemeFactory.AntiqueGold);
        string shortName = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? displayName;
        if (shortName.Length > 12)
        {
            shortName = shortName[..12];
        }
        DrawPixelTextCentered(c, shortName.ToUpperInvariant(), 48, 81, UiThemeFactory.ParchmentLight);

        // 5. Ornate Yoshikawa Double Frame & Corner Filigree Brackets
        c.DrawRectOutline(0, 0, 96, 96, InkOutline, 2);
        c.DrawRectOutline(2, 2, 92, 92, UiThemeFactory.AntiqueGold, 2);
        c.DrawRectOutline(4, 4, 88, 88, new Color("#5E4826"), 1);
        // Corner gold rivets
        c.FillRect(3, 3, 4, 4, UiThemeFactory.AntiqueGoldBright);
        c.FillRect(89, 3, 4, 4, UiThemeFactory.AntiqueGoldBright);
        c.FillRect(3, 89, 4, 4, UiThemeFactory.AntiqueGoldBright);
        c.FillRect(89, 89, 4, 4, UiThemeFactory.AntiqueGoldBright);

        return c.ToTexture();
    }

    private static void DrawPortraitBust(
        PixelCanvas c, string actorId, Color primary, Color secondary, Color accent, string expression)
    {
        Color pDark = primary.Darkened(0.30f);
        Color pLight = primary.Lightened(0.22f);
        Color sLight = secondary.Lightened(0.20f);
        Color skin = actorId switch
        {
            "hero_nyssa" or "boss_hollow_arbiter" => PorcelainSkin,
            "hero_torin" => primary,
            "npc_kipp_barter" => new Color("#48B8A8"),
            _ => SkinLight
        };
        Color skinShade = actorId switch
        {
            "hero_nyssa" or "boss_hollow_arbiter" => PorcelainShadow,
            "hero_torin" => pDark,
            "npc_kipp_barter" => new Color("#2D7E7A"),
            _ => SkinShadow
        };

        // Back accessories (wings / cape / horns / halo)
        if (actorId == "hero_lyra")
        {
            c.FillEllipse(18, 52, 13, 18, primary);
            c.FillEllipse(78, 52, 13, 18, primary);
            c.FillEllipse(18, 52, 8, 12, Colors.White);
            c.FillEllipse(78, 52, 8, 12, Colors.White);
        }
        else if (actorId == "hero_kael")
        {
            c.FillEllipse(26, 64, 16, 12, pDark); // scarf wave
        }
        else if (actorId == "archon_solvayne" || actorId == "boss_hollow_arbiter")
        {
            c.DrawRing(48, 36, 24, 2, new Color("#D4B8FF"));
        }

        // Shoulders & outfit bust
        c.FillEllipse(48, 74, 28, 18, primary);
        c.FillEllipse(48, 76, 18, 14, secondary);
        c.FillRect(42, 54, 12, 12, skinShade); // neck

        if (actorId == "hero_brenna")
        {
            c.FillEllipse(24, 66, 10, 8, secondary); // heavy pauldrons
            c.FillEllipse(72, 66, 10, 8, secondary);
        }
        else if (actorId == "hero_kael")
        {
            c.FillRect(43, 62, 10, 6, accent); // glowing collar rune
            c.FillRect(45, 64, 6, 2, accent.Lightened(0.35f));
        }
        else if (actorId == "hero_nyssa")
        {
            c.FillEllipse(48, 66, 22, 6, PorcelainSkin); // porcelain collar
            c.FillEllipse(28, 68, 4, 4, accent); // blossoms
            c.FillEllipse(68, 68, 4, 4, accent);
        }

        // Head shape
        c.FillEllipse(48, 38, 16, 18, skin);
        c.FillEllipse(48, 51, 13, 6, skinShade);

        // Character-specific hair / headgear / ears / horns / goggles
        switch (actorId)
        {
            case "hero_kael":
                c.FillEllipse(48, 25, 18, 10, pDark);
                c.DrawTri(32, 26, 36, 14, 44, 24, primary);
                c.DrawTri(42, 23, 49, 12, 56, 23, pLight);
                c.DrawTri(52, 24, 62, 15, 65, 27, primary);
                break;
            case "hero_lyra":
                c.FillEllipse(48, 25, 18, 10, accent);
                c.FillRect(30, 26, 6, 28, accent.Darkened(0.15f));
                c.FillRect(60, 26, 6, 28, accent.Darkened(0.15f));
                c.FillRect(42, 18, 12, 4, accent.Lightened(0.30f)); // sun-gold circlet
                break;
            case "hero_torin":
                c.DrawTri(31, 30, 33, 11, 44, 24, primary);
                c.DrawTri(65, 30, 63, 11, 52, 24, primary);
                c.DrawTri(34, 27, 35, 16, 41, 24, pDark);
                c.DrawTri(62, 27, 61, 16, 55, 24, pDark);
                c.FillRect(35, 36, 4, 2, pDark); // felkin cheek stripes
                c.FillRect(57, 36, 4, 2, pDark);
                break;
            case "hero_brenna":
                c.FillEllipse(48, 25, 18, 10, pDark);
                c.DrawLine(33, 25, 19, 14, sLight);
                c.DrawLine(19, 14, 17, 29, secondary);
                c.DrawLine(63, 25, 77, 14, sLight);
                c.DrawLine(77, 14, 79, 29, secondary);
                c.FillEllipse(48, 15, 7, 4, accent); // jade crest
                break;
            case "hero_juno":
                c.FillEllipse(48, 25, 19, 11, primary);
                c.FillRect(29, 28, 5, 18, pDark);
                c.FillRect(62, 28, 5, 18, pDark);
                // Brass brow goggles!
                c.FillRect(33, 22, 30, 8, accent);
                c.FillEllipse(41, 26, 5, 4, new Color("#8EF4FF"));
                c.FillEllipse(55, 26, 5, 4, new Color("#8EF4FF"));
                break;
            case "hero_nyssa":
                c.FillEllipse(48, 24, 18, 10, pDark);
                c.FillRect(29, 26, 7, 34, primary);
                c.FillRect(60, 26, 7, 34, primary);
                c.FillEllipse(32, 34, 3, 3, accent);
                c.FillEllipse(64, 38, 3, 3, accent);
                break;
            case "npc_kipp_barter":
                c.DrawTri(48, 10, 20, 28, 76, 28, new Color("#D4B06A"));
                break;
            default:
                c.FillEllipse(48, 24, 18, 10, pDark);
                break;
        }

        // Expressive Eyes & Eyebrows
        Color eyeColor = actorId switch
        {
            "hero_lyra" => secondary,
            "hero_torin" => accent,
            "hero_nyssa" => accent,
            "hero_kael" => new Color("#2D6888"),
            _ => new Color("#242430")
        };

        // Eyes
        c.FillRect(38, 37, 5, 5, Colors.White);
        c.FillRect(53, 37, 5, 5, Colors.White);
        c.FillRect(39, 38, 3, 4, eyeColor);
        c.FillRect(54, 38, 3, 4, eyeColor);
        c.Set(39, 38, Colors.White);
        c.Set(54, 38, Colors.White);

        // Expression-driven eyebrows & mouth
        switch (expression)
        {
            case "happy":
                c.DrawLine(37, 33, 43, 32, InkOutline);
                c.DrawLine(53, 32, 59, 33, InkOutline);
                c.DrawLine(43, 48, 48, 51, InkOutline);
                c.DrawLine(48, 51, 53, 48, InkOutline);
                break;
            case "determined":
                c.DrawLine(37, 32, 44, 35, InkOutline);
                c.DrawLine(59, 32, 52, 35, InkOutline);
                c.DrawLine(44, 49, 52, 49, InkOutline);
                break;
            case "surprised":
                c.DrawLine(37, 31, 43, 30, InkOutline);
                c.DrawLine(53, 30, 59, 31, InkOutline);
                c.FillEllipse(48, 49, 3, 3, InkOutline);
                break;
            case "damaged":
                c.DrawLine(37, 35, 43, 32, InkOutline);
                c.DrawLine(53, 32, 59, 35, InkOutline);
                c.DrawLine(44, 50, 48, 48, InkOutline);
                c.DrawLine(48, 48, 52, 50, InkOutline);
                break;
            default: // neutral
                c.DrawLine(37, 34, 43, 34, InkOutline);
                c.DrawLine(53, 34, 59, 34, InkOutline);
                c.DrawLine(44, 49, 51, 49, InkOutline);
                break;
        }
    }

    private static void DrawElementBadge(PixelCanvas c, int cx, int cy, ElementType element)
    {
        Color col = UiThemeFactory.GetElementColor(element);
        c.FillEllipse(cx, cy, 9, 9, new Color("#181E2B", 0.92f));
        c.DrawRing(cx, cy, 8, 1, UiThemeFactory.AntiqueGold);
        c.FillEllipse(cx, cy, 5, 5, col);
        c.FillEllipse(cx - 1, cy - 1, 2, 2, col.Lightened(0.45f));
    }

    private static (string Name, Color Primary, Color Secondary, Color Accent, ElementType Element) ResolveActorPortraitMetadata(
        string actorId, BalanceDatabase? db)
    {
        if (db is not null)
        {
            if (db.Mentors.TryGetValue(actorId, out MentorDefinition? mentor))
            {
                return (mentor.Name, new Color("#4F6C94"), new Color("#D4A84E"), UiThemeFactory.DraconicAzure, ElementType.Radiant);
            }

            if (db.Npcs.TryGetValue(actorId, out NpcDefinition? npc))
            {
                return (npc.Name, new Color("#48B8A8"), new Color("#D4B06A"), new Color("#FFE65E"), ElementType.Water);
            }

            if (db.HavenResidents.TryGetValue(actorId, out HavenResidentDefinition? res))
            {
                return (res.Name, new Color("#6D7D62"), new Color("#D4A862"), UiThemeFactory.AntiqueGold, ElementType.Earth);
            }

            if (db.Enemies.TryGetValue(actorId, out EnemyDefinition? enemy))
            {
                return (enemy.Name, new Color("#5B3A6B"), new Color("#C8CEDB"), new Color("#A675FF"), ElementType.Umbral);
            }
        }

        return actorId switch
        {
            "archon_solvayne" => ("Solvayne", new Color("#423062"), new Color("#D4D8E4"), new Color("#B47AFF"), ElementType.Umbral),
            "hero_kael" => ("Kael", new Color("#3B5B8A"), new Color("#D99B52"), new Color("#38D4E8"), ElementType.Physical),
            "hero_lyra" => ("Lyra", new Color("#E8ECF2"), new Color("#4C88C4"), new Color("#F2C94C"), ElementType.Wind),
            "hero_torin" => ("Torin", new Color("#C87D44"), new Color("#3D6B4F"), new Color("#F0B45B"), ElementType.Wind),
            "hero_brenna" => ("Brenna", new Color("#A84A32"), new Color("#D4A76A"), new Color("#68A357"), ElementType.Earth),
            "hero_juno" => ("Juno", new Color("#B8432E"), new Color("#5B4B49"), new Color("#FF9E3D"), ElementType.Fire),
            "hero_nyssa" => ("Nyssa", new Color("#2F7A70"), new Color("#E6DFD1"), new Color("#9B6BFF"), ElementType.Water),
            _ => (actorId, new Color("#4A5D7A"), new Color("#B89E68"), UiThemeFactory.DraconicAzure, ElementType.NonElemental)
        };
    }

    private static (Color Primary, Color Secondary, Color Accent) GetFallbackHeroPalette(string heroId) => heroId switch
    {
        "hero_kael" => (new Color("#3B5B8A"), new Color("#D99B52"), new Color("#38D4E8")),
        "hero_lyra" => (new Color("#E8ECF2"), new Color("#4C88C4"), new Color("#F2C94C")),
        "hero_torin" => (new Color("#C87D44"), new Color("#3D6B4F"), new Color("#F0B45B")),
        "hero_brenna" => (new Color("#A84A32"), new Color("#D4A76A"), new Color("#68A357")),
        "hero_juno" => (new Color("#B8432E"), new Color("#5B4B49"), new Color("#FF9E3D")),
        "hero_nyssa" => (new Color("#2F7A70"), new Color("#E6DFD1"), new Color("#9B6BFF")),
        _ => (new Color("#3B5B8A"), new Color("#D99B52"), new Color("#38D4E8"))
    };

    private static string NormalizeExpression(string? expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return "neutral";
        }

        return expression.Trim().ToLowerInvariant() switch
        {
            "happy" or "warm" or "smile" => "happy",
            "determined" or "fierce" or "angry" or "battle" => "determined",
            "surprised" or "shock" => "surprised",
            "damaged" or "hurt" or "sad" => "damaged",
            _ => "neutral"
        };
    }

    private static Color ParseHex(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        try
        {
            return new Color(hex);
        }
        catch
        {
            return fallback;
        }
    }

    // Minimal 3x5 uppercase pixel bitmap font for Portrait Card nameplates
    private static void DrawPixelTextCentered(PixelCanvas c, string text, int centerX, int topY, Color color)
    {
        int totalWidth = (text.Length * 4) - 1;
        int startX = centerX - (totalWidth / 2);
        for (int i = 0; i < text.Length; i++)
        {
            int gx = startX + (i * 4);
            ushort mask = GetGlyph3x5(text[i]);
            for (int row = 0; row < 5; row++)
            {
                for (int col = 0; col < 3; col++)
                {
                    int bit = 14 - ((row * 3) + col);
                    if (((mask >> bit) & 1) != 0)
                    {
                        c.Set(gx + col, topY + row, color);
                    }
                }
            }
        }
    }

    private static ushort GetGlyph3x5(char ch) => ch switch
    {
        'A' => 0b010_101_111_101_101,
        'B' => 0b110_101_110_101_110,
        'C' => 0b011_100_100_100_011,
        'D' => 0b110_101_101_101_110,
        'E' => 0b111_100_110_100_111,
        'F' => 0b111_100_110_100_100,
        'G' => 0b011_100_101_101_011,
        'H' => 0b101_101_111_101_101,
        'I' => 0b111_010_010_010_111,
        'J' => 0b001_001_001_101_010,
        'K' => 0b101_101_110_101_101,
        'L' => 0b100_100_100_100_111,
        'M' => 0b101_111_111_101_101,
        'N' => 0b110_101_101_101_101,
        'O' => 0b010_101_101_101_010,
        'P' => 0b110_101_110_100_100,
        'Q' => 0b010_101_101_111_011,
        'R' => 0b110_101_110_101_101,
        'S' => 0b011_100_010_001_110,
        'T' => 0b111_010_010_010_010,
        'U' => 0b101_101_101_101_111,
        'V' => 0b101_101_101_101_010,
        'W' => 0b101_101_111_111_101,
        'X' => 0b101_101_010_101_101,
        'Y' => 0b101_101_010_010_010,
        'Z' => 0b111_001_010_100_111,
        '-' => 0b000_000_111_000_000,
        _ => 0
    };

    // =========================================================================
    // Internal Hi-Bit Pixel Canvas Helper
    // =========================================================================

    private sealed class PixelCanvas
    {
        private readonly int _w;
        private readonly int _h;
        private readonly Color[] _pixels;

        public PixelCanvas(int width, int height)
        {
            _w = width;
            _h = height;
            _pixels = new Color[width * height];
            for (int i = 0; i < _pixels.Length; i++)
            {
                _pixels[i] = Colors.Transparent;
            }
        }

        public void Set(int x, int y, Color col)
        {
            if (x < 0 || y < 0 || x >= _w || y >= _h)
            {
                return;
            }

            if (col.A >= 0.999f)
            {
                _pixels[(y * _w) + x] = col;
                return;
            }

            if (col.A <= 0.001f)
            {
                return;
            }

            Color dst = _pixels[(y * _w) + x];
            float outA = col.A + (dst.A * (1.0f - col.A));
            if (outA <= 0.001f)
            {
                return;
            }

            float r = ((col.R * col.A) + (dst.R * dst.A * (1.0f - col.A))) / outA;
            float g = ((col.G * col.A) + (dst.G * dst.A * (1.0f - col.A))) / outA;
            float b = ((col.B * col.A) + (dst.B * dst.A * (1.0f - col.A))) / outA;
            _pixels[(y * _w) + x] = new Color(r, g, b, outA);
        }

        public void FillRect(int x, int y, int w, int h, Color col)
        {
            for (int yy = y; yy < y + h; yy++)
            {
                for (int xx = x; xx < x + w; xx++)
                {
                    Set(xx, yy, col);
                }
            }
        }

        public void DrawRectOutline(int x, int y, int w, int h, Color col, int thickness)
        {
            FillRect(x, y, w, thickness, col);
            FillRect(x, y + h - thickness, w, thickness, col);
            FillRect(x, y, thickness, h, col);
            FillRect(x + w - thickness, y, thickness, h, col);
        }

        public void FillEllipse(int cx, int cy, int rx, int ry, Color col)
        {
            if (rx <= 0 || ry <= 0)
            {
                return;
            }

            float invRx2 = 1.0f / (rx * rx);
            float invRy2 = 1.0f / (ry * ry);
            for (int dy = -ry; dy <= ry; dy++)
            {
                for (int dx = -rx; dx <= rx; dx++)
                {
                    if ((dx * dx * invRx2) + (dy * dy * invRy2) <= 1.0f)
                    {
                        Set(cx + dx, cy + dy, col);
                    }
                }
            }
        }

        public void DrawRing(int cx, int cy, int radius, int thickness, Color col)
        {
            float outer2 = (radius + 0.4f) * (radius + 0.4f);
            float inner = Math.Max(0.0f, radius - thickness);
            float inner2 = inner * inner;
            for (int dy = -radius - 1; dy <= radius + 1; dy++)
            {
                for (int dx = -radius - 1; dx <= radius + 1; dx++)
                {
                    float d2 = (dx * dx) + (dy * dy);
                    if (d2 <= outer2 && d2 >= inner2)
                    {
                        Set(cx + dx, cy + dy, col);
                    }
                }
            }
        }

        public void DrawLine(int x0, int y0, int x1, int y1, Color col)
        {
            int dx = Math.Abs(x1 - x0);
            int sx = x0 < x1 ? 1 : -1;
            int dy = -Math.Abs(y1 - y0);
            int sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            while (true)
            {
                Set(x0, y0, col);
                if (x0 == x1 && y0 == y1)
                {
                    break;
                }

                int e2 = 2 * err;
                if (e2 >= dy)
                {
                    err += dy;
                    x0 += sx;
                }

                if (e2 <= dx)
                {
                    err += dx;
                    y0 += sy;
                }
            }
        }

        public void DrawTri(int x0, int y0, int x1, int y1, int x2, int y2, Color col)
        {
            int minX = Math.Clamp(Math.Min(x0, Math.Min(x1, x2)), 0, _w - 1);
            int maxX = Math.Clamp(Math.Max(x0, Math.Max(x1, x2)), 0, _w - 1);
            int minY = Math.Clamp(Math.Min(y0, Math.Min(y1, y2)), 0, _h - 1);
            int maxY = Math.Clamp(Math.Max(y0, Math.Max(y1, y2)), 0, _h - 1);

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    int w0 = EdgeFunc(x1, y1, x2, y2, x, y);
                    int w1 = EdgeFunc(x2, y2, x0, y0, x, y);
                    int w2 = EdgeFunc(x0, y0, x1, y1, x, y);
                    if ((w0 >= 0 && w1 >= 0 && w2 >= 0) || (w0 <= 0 && w1 <= 0 && w2 <= 0))
                    {
                        Set(x, y, col);
                    }
                }
            }
        }

        public void ApplyDarkOutline(Color outlineColor)
        {
            bool[] opaque = new bool[_w * _h];
            for (int i = 0; i < _pixels.Length; i++)
            {
                opaque[i] = _pixels[i].A >= 0.85f;
            }

            for (int y = 0; y < _h; y++)
            {
                for (int x = 0; x < _w; x++)
                {
                    int idx = (y * _w) + x;
                    if (opaque[idx])
                    {
                        continue;
                    }

                    bool touches =
                        (x > 0 && opaque[idx - 1]) ||
                        (x + 1 < _w && opaque[idx + 1]) ||
                        (y > 0 && opaque[idx - _w]) ||
                        (y + 1 < _h && opaque[idx + _w]);

                    if (touches)
                    {
                        _pixels[idx] = outlineColor;
                    }
                }
            }
        }

        public void ApplyAuraHalo(Color auraColor, float strength)
        {
            if (strength <= 0.01f)
            {
                return;
            }

            bool[] solid = new bool[_w * _h];
            for (int i = 0; i < _pixels.Length; i++)
            {
                solid[i] = _pixels[i].A >= 0.80f;
            }

            Color auraPx = new Color(auraColor.R, auraColor.G, auraColor.B, Math.Clamp(strength, 0.25f, 0.92f));
            for (int y = 1; y < _h - 1; y++)
            {
                for (int x = 1; x < _w - 1; x++)
                {
                    int idx = (y * _w) + x;
                    if (solid[idx])
                    {
                        continue;
                    }

                    bool adjacent =
                        solid[idx - 1] || solid[idx + 1] || solid[idx - _w] || solid[idx + _w];

                    // Subtle crisp pixel-dithered aura perimeter
                    if (adjacent && ((x + y) & 1) == 0)
                    {
                        _pixels[idx] = auraPx;
                    }
                }
            }
        }

        public ImageTexture ToTexture()
        {
            byte[] rgba = new byte[_w * _h * 4];
            for (int i = 0; i < _pixels.Length; i++)
            {
                Color p = _pixels[i];
                int o = i * 4;
                rgba[o] = (byte)Math.Clamp((int)Math.Round(p.R * 255.0f), 0, 255);
                rgba[o + 1] = (byte)Math.Clamp((int)Math.Round(p.G * 255.0f), 0, 255);
                rgba[o + 2] = (byte)Math.Clamp((int)Math.Round(p.B * 255.0f), 0, 255);
                rgba[o + 3] = (byte)Math.Clamp((int)Math.Round(p.A * 255.0f), 0, 255);
            }

            using var img = Image.CreateFromData(_w, _h, useMipmaps: false, Image.Format.Rgba8, rgba);
            return ImageTexture.CreateFromImage(img);
        }

        private static int EdgeFunc(int ax, int ay, int bx, int by, int cx, int cy) =>
            ((cx - ax) * (by - ay)) - ((cy - ay) * (bx - ax));
    }
}
