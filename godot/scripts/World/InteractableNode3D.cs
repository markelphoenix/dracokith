using Dracokith.App;
using Godot;

namespace Dracokith.World;

/// <summary>
/// Semantic category for a 3D world interactable node inside Sunspire Reach.
/// </summary>
public enum InteractableKind
{
    FieldObstacle,
    ForageNode,
    AspectShrine,
    Campfire,
    FishingHole,
    BarterNpc,
    MentorNpc,
    HavenPlot,
    HavenResident,
    SanctuaryInn,
    ArenaPost,
    MoralChoice,
    NgPlusVault,
    ZoneGate,
    WorldMapBoard,
    CompanionRecruitNpc
}

/// <summary>
/// Data-driven 2.5D world interactable displaying a crisp hi-bit billboard sprite (or custom 3D prop),
/// pulsing proximity highlight ring, and floating context prompt showing auto-stepped companion verbs.
/// </summary>
public partial class InteractableNode3D : Node3D
{
    private MeshInstance3D? _billboardMesh;
    private ShaderMaterial? _billboardMat;
    private MeshInstance3D? _highlightRing;
    private StandardMaterial3D? _ringMat;
    private Label3D? _worldTitleLabel;
    private Label3D? _promptLabel;
    private float _pulseTime;
    private bool _isHighlighted;
    private Color _baseAccentColor = UiThemeFactory.AntiqueGold;
    private Vector2 _billboardSize = new(1.35f, 1.35f);
    private string _defaultActionLabel = "Interact";

    public string InteractableId { get; private set; } = string.Empty;

    public InteractableKind Kind { get; private set; }

    public string DisplayTitle { get; private set; } = string.Empty;

    public string ActionLabel { get; private set; } = "Interact";

    public string HeroVerbHint { get; private set; } = string.Empty;

    public string? RequiredVerbId { get; private set; }

    public float InteractionRadius { get; set; } = 3.1f;

    public bool IsEnabled { get; set; } = true;

    public bool IsResolved { get; private set; }

    public Action<InteractableNode3D>? OnInteract { get; set; }

    /// <summary>
    /// Optional 3D prop container toggled/swapped when obstacles clear or Haven plots upgrade.
    /// </summary>
    public Node3D PropContainer { get; private set; } = null!;

    public void Configure(
        string interactableId,
        InteractableKind kind,
        string displayTitle,
        string actionLabel,
        string? spriteKey,
        Color accentColor,
        string heroVerbHint = "",
        string? requiredVerbId = null,
        float interactionRadius = 3.1f,
        Vector2? billboardSize = null,
        bool showBillboard = true)
    {
        InteractableId = interactableId;
        Kind = kind;
        DisplayTitle = displayTitle;
        _defaultActionLabel = string.IsNullOrWhiteSpace(actionLabel) ? "Interact" : actionLabel;
        ActionLabel = _defaultActionLabel;
        HeroVerbHint = heroVerbHint;
        RequiredVerbId = requiredVerbId;
        InteractionRadius = interactionRadius;
        _baseAccentColor = accentColor;
        _billboardSize = billboardSize ?? DetermineDefaultSize(kind);

        Name = $"Interactable_{interactableId}";

        PropContainer = new Node3D { Name = "Props" };
        AddChild(PropContainer);

        BuildHighlightRing(accentColor);

        if (showBillboard && !string.IsNullOrWhiteSpace(spriteKey))
        {
            Texture2D tex = ResolveSpriteTexture(spriteKey);
            BuildBillboard(tex, accentColor);
        }

        BuildLabels();
        UpdateLabelText();
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        _pulseTime += (float)delta;

        if (_highlightRing is not null && _ringMat is not null)
        {
            float pulse = 0.5f + (0.5f * Mathf.Sin(_pulseTime * (_isHighlighted ? 6.0f : 2.2f)));
            float scale = _isHighlighted ? (1.06f + (0.10f * pulse)) : (0.94f + (0.04f * pulse));
            _highlightRing.Scale = new Vector3(scale, 1.0f, scale);
            Color col = _isHighlighted ? _baseAccentColor.Lightened(0.28f) : _baseAccentColor;
            _ringMat.AlbedoColor = new Color(col, _isHighlighted ? 0.92f : 0.34f);
            _ringMat.EmissionEnergyMultiplier = _isHighlighted ? (1.4f + (0.6f * pulse)) : 0.35f;
        }

        if (_billboardMesh is not null && Kind is InteractableKind.AspectShrine or InteractableKind.MoralChoice or InteractableKind.NgPlusVault)
        {
            float bob = Mathf.Sin(_pulseTime * 2.4f) * 0.08f;
            _billboardMesh.Position = new Vector3(0.0f, (_billboardSize.Y * 0.5f) + 0.10f + bob, 0.0f);
        }
        else if (_billboardMesh is not null && Kind == InteractableKind.CompanionRecruitNpc)
        {
            float bob = Mathf.Sin(_pulseTime * 3.0f) * 0.05f;
            _billboardMesh.Position = new Vector3(0.0f, (_billboardSize.Y * 0.5f) + 0.04f + bob, 0.0f);
        }
    }

    public void SetHighlighted(bool highlighted)
    {
        if (_isHighlighted == highlighted)
        {
            return;
        }

        _isHighlighted = highlighted;
        if (_promptLabel is not null)
        {
            _promptLabel.Visible = highlighted && IsEnabled;
        }

        if (_billboardMat is not null)
        {
            _billboardMat.SetShaderParameter("aura_strength", highlighted ? 0.85f : (IsResolved ? 0.0f : 0.18f));
        }
    }

    public void SetResolvedState(bool resolved, string? resolvedActionLabel = null, bool keepInteractable = false)
    {
        IsResolved = resolved;
        IsEnabled = !resolved || keepInteractable;

        ActionLabel = resolved
            ? (!string.IsNullOrWhiteSpace(resolvedActionLabel) ? resolvedActionLabel : _defaultActionLabel)
            : _defaultActionLabel;

        if (_billboardMat is not null)
        {
            _billboardMat.SetShaderParameter(
                "tint_color",
                resolved && !keepInteractable ? new Color(0.65f, 0.72f, 0.68f, 0.55f) : Colors.White);
            _billboardMat.SetShaderParameter("aura_strength", resolved ? 0.0f : 0.18f);
        }

        if (_highlightRing is not null)
        {
            _highlightRing.Visible = IsEnabled;
        }

        if (!IsEnabled)
        {
            SetHighlighted(false);
        }

        UpdateLabelText();
    }

    public void UpdatePromptText(string? displayTitle = null, string? actionLabel = null, string? heroVerbHint = null)
    {
        if (displayTitle is not null)
        {
            DisplayTitle = displayTitle;
        }

        if (actionLabel is not null)
        {
            ActionLabel = actionLabel;
        }

        if (heroVerbHint is not null)
        {
            HeroVerbHint = heroVerbHint;
        }

        UpdateLabelText();
    }

    public void SetSpriteTexture(Texture2D texture)
    {
        if (_billboardMat is not null)
        {
            _billboardMat.SetShaderParameter("albedo_texture", texture);
        }
    }

    public void SetBillboardVisible(bool visible)
    {
        if (_billboardMesh is not null)
        {
            _billboardMesh.Visible = visible;
        }
    }

    public string FormatHudPrompt()
    {
        if (!string.IsNullOrWhiteSpace(HeroVerbHint))
        {
            bool isAutoStepVerb = Kind is InteractableKind.FieldObstacle or InteractableKind.ForageNode or InteractableKind.AspectShrine &&
                                  !string.IsNullOrWhiteSpace(RequiredVerbId) &&
                                  !HeroVerbHint.StartsWith("Inspect", StringComparison.Ordinal);
            return isAutoStepVerb
                ? $"[E] {ActionLabel}: {DisplayTitle}  •  Auto-Step: {HeroVerbHint}"
                : $"[E] {ActionLabel}: {DisplayTitle}  •  {HeroVerbHint}";
        }

        return $"[E] {ActionLabel}: {DisplayTitle}";
    }

    public void TriggerInteract()
    {
        if (!IsEnabled)
        {
            return;
        }

        OnInteract?.Invoke(this);
    }

    private void BuildHighlightRing(Color accentColor)
    {
        _ringMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(accentColor, 0.35f),
            EmissionEnabled = true,
            Emission = accentColor,
            EmissionEnergyMultiplier = 0.4f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        var ringMesh = new TorusMesh
        {
            InnerRadius = 0.85f,
            OuterRadius = 1.05f,
            Rings = 20,
            RingSegments = 8
        };

        _highlightRing = new MeshInstance3D
        {
            Name = "HighlightRing",
            Mesh = ringMesh,
            MaterialOverride = _ringMat,
            Position = new Vector3(0.0f, 0.05f, 0.0f),
            Scale = new Vector3(1.0f, 0.15f, 1.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_highlightRing);
    }

    private void BuildBillboard(Texture2D texture, Color accentColor)
    {
        _billboardMat = ProceduralSpriteFactory.CreateBillboardMaterial(
            texture,
            auraColor: accentColor,
            auraStrength: 0.18f,
            spherical: false);

        var quad = new QuadMesh
        {
            Size = _billboardSize
        };

        _billboardMesh = new MeshInstance3D
        {
            Name = "SpriteBillboard",
            Mesh = quad,
            MaterialOverride = _billboardMat,
            Position = new Vector3(0.0f, (_billboardSize.Y * 0.5f) + 0.04f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_billboardMesh);
    }

    private void BuildLabels()
    {
        float topY = _billboardSize.Y + 0.55f;

        _worldTitleLabel = new Label3D
        {
            Name = "TitleLabel",
            Position = new Vector3(0.0f, topY, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 24,
            OutlineSize = 8,
            PixelSize = 0.0085f,
            Modulate = UiThemeFactory.ParchmentLight,
            OutlineModulate = new Color("#12151E"),
            NoDepthTest = false
        };
        AddChild(_worldTitleLabel);

        _promptLabel = new Label3D
        {
            Name = "PromptLabel",
            Position = new Vector3(0.0f, topY + 0.42f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 26,
            OutlineSize = 10,
            PixelSize = 0.009f,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            OutlineModulate = new Color("#0E1118"),
            NoDepthTest = true,
            Visible = false
        };
        AddChild(_promptLabel);
    }

    private void UpdateLabelText()
    {
        if (_worldTitleLabel is not null)
        {
            string suffix = IsResolved && Kind is InteractableKind.FieldObstacle or InteractableKind.AspectShrine or InteractableKind.ForageNode
                ? " (Cleared)"
                : string.Empty;
            _worldTitleLabel.Text = $"{DisplayTitle}{suffix}";
            _worldTitleLabel.Modulate = IsResolved && !IsEnabled
                ? new Color(UiThemeFactory.TextMuted, 0.7f)
                : UiThemeFactory.ParchmentLight;
        }

        if (_promptLabel is not null)
        {
            _promptLabel.Text = string.IsNullOrWhiteSpace(HeroVerbHint)
                ? $"[E] {ActionLabel}"
                : $"[E] {ActionLabel}\n{HeroVerbHint}";
        }
    }

    private static Texture2D ResolveSpriteTexture(string spriteKey)
    {
        if (spriteKey.StartsWith("enemy_", StringComparison.Ordinal) ||
            spriteKey.StartsWith("boss_", StringComparison.Ordinal))
        {
            return ProceduralSpriteFactory.GetEnemySprite(spriteKey);
        }

        if (spriteKey.StartsWith("hero_", StringComparison.Ordinal))
        {
            return ProceduralSpriteFactory.GetHeroSprite(spriteKey);
        }

        return ProceduralSpriteFactory.GetWorldInteractableSprite(spriteKey);
    }

    private static Vector2 DetermineDefaultSize(InteractableKind kind) => kind switch
    {
        InteractableKind.CompanionRecruitNpc => new Vector2(1.36f, 2.04f),
        InteractableKind.MentorNpc or InteractableKind.BarterNpc or InteractableKind.HavenResident => new Vector2(1.30f, 1.95f),
        InteractableKind.AspectShrine => new Vector2(1.60f, 2.40f),
        InteractableKind.ArenaPost => new Vector2(2.15f, 2.15f),
        InteractableKind.Campfire => new Vector2(1.45f, 1.45f),
        InteractableKind.MoralChoice or InteractableKind.NgPlusVault => new Vector2(1.55f, 1.85f),
        _ => new Vector2(1.30f, 1.30f)
    };
}
