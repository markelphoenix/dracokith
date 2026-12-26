using Dracokith.App;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// 2.5D isometric billboard combat actor (<see cref="Node3D"/>) for heroes (3 Front / 3 Back lanes),
/// live-swapping Dragon/Hybrid forms, enemies, bosses, and the Hearthward Practice Golem.
/// Drives <c>billboard_sprite_25d.gdshader</c> Strain aura pulses, Bond-partner merge stepping,
/// Flat Barrier rings, Boss charge telegraphs, kinetic lunge/recoil feedback, and floating popups.
/// </summary>
public partial class CombatBillboardActor3D : Node3D
{
    private sealed class FloatingPopupEntry
    {
        public Label3D Label { get; init; } = null!;
        public Vector3 Velocity { get; init; }
        public float Elapsed { get; set; }
        public float Duration { get; init; }
        public Color BaseColor { get; init; }
    }

    private const float HeroQuadWidth = 1.08f;
    private const float HeroQuadHeight = 1.62f;
    private const float DragonQuadSize = 2.48f;
    private const float StandardEnemyQuadSize = 1.62f;
    private const float BossEnemyQuadSize = 2.62f;

    private readonly List<FloatingPopupEntry> _activePopups = [];

    private MeshInstance3D _spriteMesh = null!;
    private QuadMesh _quadMesh = null!;
    private ShaderMaterial _billboardMaterial = null!;
    private MeshInstance3D _groundRing = null!;
    private StandardMaterial3D _groundRingMaterial = null!;
    private MeshInstance3D _barrierRing = null!;
    private StandardMaterial3D _barrierMaterial = null!;
    private MeshInstance3D _chargeRing = null!;
    private StandardMaterial3D _chargeMaterial = null!;
    private Label3D _urgentCalloutLabel = null!;
    private Node3D _popupRoot = null!;

    private bool _nodesBuilt;
    private string _lastSpriteKey = string.Empty;
    private Vector3 _targetPosition;
    private Vector3 _lungeOffset;
    private Vector3 _recoilOffset;
    private float _lungeTimer;
    private float _lungeDuration;
    private Vector3 _lungePeakVector;
    private float _recoilTimer;
    private float _recoilDuration;
    private float _flashTimer;
    private float _flashDuration;
    private Color _flashColor = Colors.White;
    private float _transformBurstTimer;
    private float _transformBurstDuration;
    private float _idleBobPhase;
    private float _baseScale = 1.0f;
    private bool _isAlive = true;
    private bool _isBackRow;
    private bool _isSwapSource;
    private bool _isHovered;
    private bool _isAllyTarget;
    private bool _hasBaselineAura;

    public string ActorId { get; private set; } = string.Empty;
    public string DefinitionId { get; private set; } = string.Empty;
    public bool IsPlayer { get; private set; }
    public bool IsBossOrGolem { get; private set; }
    public int SlotOrEnemyIndex { get; private set; }
    public Vector3 HomePosition { get; private set; }
    public bool IsDragonVisual { get; private set; }
    public bool HasFlatBarrierVisual { get; private set; }
    public bool IsMergedVisual { get; private set; }
    public bool IsTargetSelected { get; private set; }
    public bool IsActiveCommandActor { get; private set; }
    public bool IsAliveVisual => _isAlive;
    public float WorldWidth => _nodesBuilt ? _quadMesh.Size.X * _baseScale : HeroQuadWidth;
    public float WorldHeight => _nodesBuilt ? _quadMesh.Size.Y * _baseScale : HeroQuadHeight;
    public Vector3 WorldFeetPosition => GlobalPosition;
    public Vector3 WorldCenterPosition =>
        GlobalPosition + new Vector3(0.0f, _nodesBuilt ? _quadMesh.Size.Y * 0.5f : HeroQuadHeight * 0.5f, 0.0f)
        + _lungeOffset + _recoilOffset;
    public Vector3 WorldHeadPosition =>
        GlobalPosition + new Vector3(0.0f, (_nodesBuilt ? _quadMesh.Size.Y * 0.5f * (1.0f + _baseScale) : HeroQuadHeight) + 0.14f, 0.0f)
        + _lungeOffset + _recoilOffset;

    public override void _Ready()
    {
        EnsureVisualNodes();
    }

    public override void _ExitTree()
    {
        ClearPopups();
    }

    public override void _Process(double delta)
    {
        if (!_nodesBuilt)
        {
            return;
        }

        float dt = (float)Math.Clamp(delta, 0.0, 0.1);
        _idleBobPhase += dt * (IsDragonVisual ? 2.4f : 2.9f);

        // Smooth home/merge interpolation
        Position = Position.Lerp(_targetPosition, Math.Clamp(dt * 11.0f, 0.0f, 1.0f));

        // Kinetic lunge animation (snappy forward rush + spring return)
        if (_lungeTimer > 0.0f && _lungeDuration > 0.001f)
        {
            _lungeTimer = Math.Max(0.0f, _lungeTimer - dt);
            float t = 1.0f - (_lungeTimer / _lungeDuration);
            float arch = t < 0.42f
                ? Mathf.Ease(t / 0.42f, 0.45f)
                : 1.0f - Mathf.Ease((t - 0.42f) / 0.58f, 1.8f);
            _lungeOffset = _lungePeakVector * arch;
            _lungeOffset.Y += MathF.Sin(t * MathF.PI) * 0.24f;
        }
        else
        {
            _lungeOffset = Vector3.Zero;
        }

        // Recoil shake feedback
        if (_recoilTimer > 0.0f && _recoilDuration > 0.001f)
        {
            _recoilTimer = Math.Max(0.0f, _recoilTimer - dt);
            float progress = _recoilTimer / _recoilDuration;
            float jitter = MathF.Sin(progress * 34.0f) * 0.14f * progress;
            float pushDir = IsPlayer ? 1.0f : -1.0f;
            _recoilOffset = new Vector3((pushDir * 0.22f * progress) + jitter, 0.0f, 0.0f);
        }
        else
        {
            _recoilOffset = Vector3.Zero;
        }

        // Hit / transform flash decay
        if (_flashTimer > 0.0f && _flashDuration > 0.001f)
        {
            _flashTimer = Math.Max(0.0f, _flashTimer - dt);
            float ratio = Math.Clamp(_flashTimer / _flashDuration, 0.0f, 1.0f);
            _billboardMaterial.SetShaderParameter("flash_color", _flashColor);
            _billboardMaterial.SetShaderParameter("flash_amount", ratio * 0.92f);
        }
        else
        {
            _billboardMaterial.SetShaderParameter("flash_amount", 0.0f);
        }

        // Transform burst swell
        float burstScale = 1.0f;
        if (_transformBurstTimer > 0.0f && _transformBurstDuration > 0.001f)
        {
            _transformBurstTimer = Math.Max(0.0f, _transformBurstTimer - dt);
            float t = 1.0f - (_transformBurstTimer / _transformBurstDuration);
            burstScale = 1.0f + (MathF.Sin(t * MathF.PI) * 0.28f);
        }

        float idleY = (_isAlive && !IsMergedVisual)
            ? MathF.Sin(_idleBobPhase) * (IsDragonVisual ? 0.06f : 0.03f)
            : 0.0f;

        float quadH = _quadMesh.Size.Y;
        _spriteMesh.Position = new Vector3(0.0f, (quadH * 0.5f) + idleY, 0.0f) + _lungeOffset + _recoilOffset;
        float finalScale = _baseScale * burstScale;
        _spriteMesh.Scale = new Vector3(finalScale, finalScale, finalScale);

        // Rotate glowing Flat Barrier ring when active
        if (_barrierRing.Visible)
        {
            _barrierRing.RotateY(dt * 1.45f);
            float pulse = 0.86f + (0.14f * MathF.Sin(_idleBobPhase * 2.1f));
            _barrierMaterial.EmissionEnergyMultiplier = 1.75f * pulse;
        }

        // Pulse Boss ultimate telegraph ring when active
        if (_chargeRing.Visible)
        {
            _chargeRing.RotateY(-dt * 2.3f);
            float pulse = 0.75f + (0.25f * MathF.Sin(_idleBobPhase * 3.8f));
            _chargeMaterial.EmissionEnergyMultiplier = 2.4f * pulse;
            _chargeRing.Scale = Vector3.One * (0.94f + (0.12f * pulse));
        }

        // Pulse ground ring on active command actor, selected target, swap source, or hover
        if (IsActiveCommandActor || IsTargetSelected || _isSwapSource || _isHovered)
        {
            float ringPulse = 0.94f + (0.09f * MathF.Sin(_idleBobPhase * 3.0f));
            _groundRing.Scale = new Vector3(ringPulse, 1.0f, ringPulse);
        }
        else
        {
            _groundRing.Scale = Vector3.One;
        }

        // Update floating damage/heal/status popups with crisp 0.12s pop-in scale ease
        for (int i = _activePopups.Count - 1; i >= 0; i--)
        {
            FloatingPopupEntry entry = _activePopups[i];
            if (!GodotObject.IsInstanceValid(entry.Label))
            {
                _activePopups.RemoveAt(i);
                continue;
            }

            entry.Elapsed += dt;
            if (entry.Elapsed >= entry.Duration)
            {
                entry.Label.QueueFree();
                _activePopups.RemoveAt(i);
                continue;
            }

            entry.Label.Position += entry.Velocity * dt;
            float popT = Math.Clamp(entry.Elapsed / 0.12f, 0.0f, 1.0f);
            float popScale = popT < 1.0f
                ? 0.65f + (0.45f * Mathf.Ease(popT, 0.35f)) - (0.10f * popT)
                : 1.0f;
            entry.Label.Scale = new Vector3(popScale, popScale, popScale);

            float fadeStart = entry.Duration * 0.58f;
            float alpha = entry.Elapsed <= fadeStart
                ? 1.0f
                : Math.Clamp(1.0f - ((entry.Elapsed - fadeStart) / Math.Max(0.01f, entry.Duration - fadeStart)), 0.0f, 1.0f);
            entry.Label.Modulate = new Color(entry.BaseColor.R, entry.BaseColor.G, entry.BaseColor.B, alpha);
            entry.Label.OutlineModulate = new Color(0.06f, 0.05f, 0.08f, alpha * 0.95f);
        }
    }

    public void Initialize(
        CombatantState combatant,
        Vector3 homePos,
        bool isBossOrGolem,
        BalanceDatabase db,
        CombatState combat)
    {
        ArgumentNullException.ThrowIfNull(combatant);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(combat);

        EnsureVisualNodes();

        ActorId = combatant.Id;
        DefinitionId = combatant.DefinitionId;
        IsPlayer = combatant.IsPlayer;
        IsBossOrGolem = isBossOrGolem;
        SlotOrEnemyIndex = combatant.SlotIndex;
        HomePosition = homePos;
        _targetPosition = homePos;
        Position = homePos;
        _idleBobPhase = (combatant.SlotIndex * 1.13f) + (IsPlayer ? 0.0f : 2.1f);
        _lastSpriteKey = string.Empty;

        SyncFromState(combatant, combat, db, homePos, mergeAnchorWorldPos: null, immediatePosition: true);
    }

    public void SyncFromState(
        CombatantState combatant,
        CombatState combat,
        BalanceDatabase db,
        Vector3 targetHomePos,
        Vector3? mergeAnchorWorldPos = null,
        bool immediatePosition = false)
    {
        ArgumentNullException.ThrowIfNull(combatant);
        ArgumentNullException.ThrowIfNull(combat);
        ArgumentNullException.ThrowIfNull(db);

        EnsureVisualNodes();

        SlotOrEnemyIndex = combatant.SlotIndex;
        HomePosition = targetHomePos;
        _isAlive = combatant.IsAlive;
        _isBackRow = combatant.IsPlayer && combatant.IsBackRow;
        IsMergedVisual = combatant.IsPlayer && combatant.IsMerged;
        IsDragonVisual = combatant.IsPlayer && combatant.IsDragon && combat.Dragon.IsActive;
        HasFlatBarrierVisual = !combatant.IsPlayer && combatant.IsAlive && combatant.FlatBarrierValue > 0;

        // Compute target world position (Bond partner steps toward Kael and fades when merged)
        if (IsMergedVisual && mergeAnchorWorldPos.HasValue)
        {
            _targetPosition = targetHomePos.Lerp(mergeAnchorWorldPos.Value, 0.58f) + new Vector3(0.0f, 0.12f, -0.15f);
        }
        else
        {
            _targetPosition = targetHomePos;
        }

        if (immediatePosition)
        {
            Position = _targetPosition;
        }

        // Resolve crisp pixel sprite & quad dimensions
        UpdateSpriteTextureAndSize(combatant, combat, db);

        // Configure tint, opacity, facing, and StrainBand aura pulse
        // Note: billboard_sprite_25d.gdshader uses alpha_scissor_threshold = 0.5, so visible ghosts keep alpha >= 0.55.
        Color tint;
        if (!_isAlive)
        {
            tint = new Color(0.34f, 0.32f, 0.38f, 0.60f);
        }
        else if (IsMergedVisual)
        {
            tint = new Color(0.45f, 0.82f, 1.0f, 0.58f);
        }
        else if (_isBackRow)
        {
            tint = new Color(0.76f, 0.80f, 0.90f, 0.94f);
        }
        else
        {
            tint = Colors.White;
        }

        _billboardMaterial.SetShaderParameter("tint_color", tint);
        _billboardMaterial.SetShaderParameter("flip_h", !IsPlayer);

        // Scale back-row heroes slightly smaller and merged Bond partners compactly stepping into Kael
        _baseScale = IsPlayer
            ? (!_isAlive ? 0.80f : (IsMergedVisual ? 0.62f : (IsDragonVisual ? 1.08f : (_isBackRow ? 0.84f : 1.0f))))
            : (!_isAlive ? 0.78f : 1.0f);

        // Frame-0 sprite quad sync so analytic 3D raycast picking and 2D reticle projection are exact before _Process runs
        _spriteMesh.Position = new Vector3(0.0f, _quadMesh.Size.Y * 0.5f, 0.0f) + _lungeOffset + _recoilOffset;
        _spriteMesh.Scale = new Vector3(_baseScale, _baseScale, _baseScale);

        // Aura intensity and color: dynamic StrainBand pulse on Dragon Kael, subtle tether/status aura on others
        _hasBaselineAura = true;
        if (IsDragonVisual && _isAlive)
        {
            StrainBand band = combat.CurrentStrainBand;
            Color auraCol = UiThemeFactory.GetStrainBandColor(band);
            float strainRatio = Math.Clamp(combat.ActiveStrain / 100.0f, 0.0f, 1.0f);
            (float auraStrength, float pulseSpeed) = band switch
            {
                StrainBand.Harmonic => (0.48f, 2.6f),
                StrainBand.ResonantOverdrive => (1.28f, 4.8f),
                StrainBand.FeralBrink => (2.15f, 8.2f),
                StrainBand.OverburnBacklash => (2.85f, 11.0f),
                _ => (0.48f, 2.6f)
            };

            _billboardMaterial.SetShaderParameter("aura_color", auraCol);
            _billboardMaterial.SetShaderParameter("aura_strength", auraStrength);
            _billboardMaterial.SetShaderParameter("aura_pulse_speed", pulseSpeed);
            _billboardMaterial.SetShaderParameter("strain_ratio", strainRatio);
        }
        else if (combatant.IsPlayer && _isAlive && combatant.HasStatus(StatusId.StatusTethered))
        {
            _billboardMaterial.SetShaderParameter("aura_color", UiThemeFactory.DraconicAzure);
            _billboardMaterial.SetShaderParameter("aura_strength", 0.55f);
            _billboardMaterial.SetShaderParameter("aura_pulse_speed", 3.2f);
            _billboardMaterial.SetShaderParameter("strain_ratio", 0.0f);
        }
        else if (!combatant.IsPlayer && _isAlive && combatant.IsChargingUltimate)
        {
            _billboardMaterial.SetShaderParameter("aura_color", UiThemeFactory.StrainOverburn);
            _billboardMaterial.SetShaderParameter("aura_strength", 1.75f);
            _billboardMaterial.SetShaderParameter("aura_pulse_speed", 7.5f);
            _billboardMaterial.SetShaderParameter("strain_ratio", 0.7f);
        }
        else if (!combatant.IsPlayer && _isAlive && combatant.HasStatus(StatusId.StatusDisrupted))
        {
            _billboardMaterial.SetShaderParameter("aura_color", UiThemeFactory.AntiqueGoldBright);
            _billboardMaterial.SetShaderParameter("aura_strength", 1.1f);
            _billboardMaterial.SetShaderParameter("aura_pulse_speed", 6.0f);
            _billboardMaterial.SetShaderParameter("strain_ratio", 0.25f);
        }
        else
        {
            _hasBaselineAura = false;
            ApplySelectionAuraIfEligible();
        }

        // Glowing Flat Barrier Ring (Boss 2 Aegis-Warden 95/130 & Practice Golem Flat Barrier 100)
        _barrierRing.Visible = HasFlatBarrierVisual;
        if (HasFlatBarrierVisual)
        {
            float radiusScale = IsBossOrGolem ? 1.48f : 1.05f;
            _barrierRing.Scale = new Vector3(radiusScale, 1.0f, radiusScale);
            _barrierRing.Position = new Vector3(0.0f, _quadMesh.Size.Y * 0.45f, 0.0f);
        }

        // Boss Telegraph Charge Ring
        _chargeRing.Visible = !combatant.IsPlayer && _isAlive && combatant.IsChargingUltimate;
        if (_chargeRing.Visible)
        {
            _chargeRing.Position = new Vector3(0.0f, 0.14f, 0.0f);
        }

        UpdateGroundRingColor();
        UpdateUrgentCallout(combatant);
    }

    public void SetHighlights(
        bool isActiveCommand,
        bool isTargetSelected,
        bool isSwapSource,
        bool isHovered = false,
        bool isAllyTarget = false)
    {
        IsActiveCommandActor = isActiveCommand;
        IsTargetSelected = isTargetSelected;
        _isSwapSource = isSwapSource;
        _isHovered = isHovered;
        _isAllyTarget = isAllyTarget;
        UpdateGroundRingColor();
        ApplySelectionAuraIfEligible();
    }

    public void PlayLunge(Vector3 targetWorldPos, float speedMult = 1.0f)
    {
        float spd = Math.Max(0.5f, speedMult);
        Vector3 dir = targetWorldPos - Position;
        dir.Y = 0.0f;
        float dist = dir.Length();
        if (dist > 0.01f)
        {
            dir /= dist;
        }
        else
        {
            dir = IsPlayer ? Vector3.Left : Vector3.Right;
        }

        _lungePeakVector = dir * Math.Min(1.35f, Math.Max(0.65f, dist * 0.26f));
        _lungeDuration = 0.34f / spd;
        _lungeTimer = _lungeDuration;
    }

    public void PlayRecoilAndFlash(Color flashColor, float speedMult = 1.0f)
    {
        float spd = Math.Max(0.5f, speedMult);
        _flashColor = flashColor;
        _flashDuration = 0.24f / spd;
        _flashTimer = _flashDuration;
        _recoilDuration = 0.26f / spd;
        _recoilTimer = _recoilDuration;
    }

    public void PlayTransformBurst(Color auraColor, float speedMult = 1.0f)
    {
        float spd = Math.Max(0.5f, speedMult);
        _flashColor = auraColor.Lightened(0.35f);
        _flashDuration = 0.45f / spd;
        _flashTimer = _flashDuration;
        _transformBurstDuration = 0.48f / spd;
        _transformBurstTimer = _transformBurstDuration;
    }

    public void SpawnFloatingText(string text, Color color, bool isLarge = false, float verticalOffset = 0.0f)
    {
        if (!_nodesBuilt || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        float baseY = (_quadMesh.Size.Y * _baseScale) + 0.45f + verticalOffset;
        float spreadX = ((_activePopups.Count % 3) - 1) * 0.26f;

        var lbl = new Label3D
        {
            Text = text,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = isLarge ? 42 : 30,
            OutlineSize = isLarge ? 10 : 7,
            PixelSize = 0.0095f,
            Modulate = color,
            OutlineModulate = new Color(0.06f, 0.05f, 0.08f, 0.96f),
            Position = new Vector3(spreadX, baseY, 0.0f)
        };
        _popupRoot.AddChild(lbl);

        _activePopups.Add(new FloatingPopupEntry
        {
            Label = lbl,
            Velocity = new Vector3(spreadX * 0.25f, isLarge ? 1.15f : 0.92f, 0.0f),
            Elapsed = 0.0f,
            Duration = isLarge ? 1.25f : 0.95f,
            BaseColor = color
        });
    }

    public void ClearPopups()
    {
        for (int i = 0; i < _activePopups.Count; i++)
        {
            Label3D lbl = _activePopups[i].Label;
            if (GodotObject.IsInstanceValid(lbl) && !lbl.IsQueuedForDeletion())
            {
                lbl.GetParent()?.RemoveChild(lbl);
                lbl.Free();
            }
        }

        _activePopups.Clear();
    }

    private void EnsureVisualNodes()
    {
        if (_nodesBuilt)
        {
            return;
        }

        _quadMesh = new QuadMesh
        {
            Size = new Vector2(HeroQuadWidth, HeroQuadHeight)
        };

        ImageTexture fallbackTex = ProceduralSpriteFactory.GetHeroSprite("hero_kael");
        _billboardMaterial = ProceduralSpriteFactory.CreateBillboardMaterial(fallbackTex);

        _spriteMesh = new MeshInstance3D
        {
            Name = "BillboardQuad",
            Mesh = _quadMesh,
            MaterialOverride = _billboardMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        AddChild(_spriteMesh);

        // Tactical ground ring
        _groundRingMaterial = new StandardMaterial3D
        {
            AlbedoColor = UiThemeFactory.AntiqueGold,
            EmissionEnabled = true,
            Emission = UiThemeFactory.AntiqueGold,
            EmissionEnergyMultiplier = 0.9f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.4f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        _groundRing = new MeshInstance3D
        {
            Name = "GroundLaneRing",
            Mesh = new TorusMesh
            {
                InnerRadius = 0.56f,
                OuterRadius = 0.68f,
                Rings = 24,
                RingSegments = 12
            },
            MaterialOverride = _groundRingMaterial,
            Position = new Vector3(0.0f, 0.03f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_groundRing);

        // Glowing Flat Barrier Ring for armored bosses & Practice Golem Barrier mode
        _barrierMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(UiThemeFactory.AntiqueGoldBright, 0.85f),
            EmissionEnabled = true,
            Emission = new Color("#5CE6FF"),
            EmissionEnergyMultiplier = 1.75f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.2f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        _barrierRing = new MeshInstance3D
        {
            Name = "FlatBarrierRing",
            Mesh = new TorusMesh
            {
                InnerRadius = 0.84f,
                OuterRadius = 0.96f,
                Rings = 6,
                RingSegments = 10
            },
            MaterialOverride = _barrierMaterial,
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_barrierRing);

        // Telegraph charge aura ring for bosses charging an ultimate
        _chargeMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(UiThemeFactory.StrainOverburn, 0.90f),
            EmissionEnabled = true,
            Emission = UiThemeFactory.StrainOverburn,
            EmissionEnergyMultiplier = 2.2f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.2f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        _chargeRing = new MeshInstance3D
        {
            Name = "ChargeTelegraphRing",
            Mesh = new TorusMesh
            {
                InnerRadius = 1.02f,
                OuterRadius = 1.18f,
                Rings = 20,
                RingSegments = 10
            },
            MaterialOverride = _chargeMaterial,
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_chargeRing);

        // Urgent-only minimal world-space callout (hidden on all idle/normal actors)
        _urgentCalloutLabel = new Label3D
        {
            Name = "UrgentCalloutLabel",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 24,
            OutlineSize = 7,
            PixelSize = 0.0085f,
            Modulate = UiThemeFactory.AntiqueGoldBright,
            OutlineModulate = new Color(0.05f, 0.05f, 0.09f, 0.96f),
            Visible = false
        };
        AddChild(_urgentCalloutLabel);

        _popupRoot = new Node3D { Name = "FloatingPopups" };
        AddChild(_popupRoot);

        _nodesBuilt = true;
    }

    private void UpdateSpriteTextureAndSize(CombatantState combatant, CombatState combat, BalanceDatabase db)
    {
        string spriteKey;
        ImageTexture tex;
        Vector2 quadSize;

        if (combatant.IsPlayer)
        {
            if (IsDragonVisual)
            {
                string chassisId = combat.Dragon.ChassisId ?? "chassis_whelp";
                string affId = combat.Dragon.AffinityId ?? string.Empty;
                string catId = combat.Dragon.CatalystId ?? string.Empty;
                string partnerId = combat.Dragon.BondPartnerId ?? string.Empty;
                spriteKey = $"dragon|{chassisId}|{affId}|{catId}|{partnerId}";
                quadSize = new Vector2(DragonQuadSize, DragonQuadSize);

                if (!string.Equals(_lastSpriteKey, spriteKey, StringComparison.Ordinal))
                {
                    ChassisDefinition chassis = db.Chassis.TryGetValue(chassisId, out ChassisDefinition? ch)
                        ? ch
                        : db.Chassis.Values.First();
                    AffinityDefinition? affinity = !string.IsNullOrWhiteSpace(affId) && db.Affinities.TryGetValue(affId, out AffinityDefinition? af)
                        ? af
                        : null;
                    CatalystDefinition? catalyst = !string.IsNullOrWhiteSpace(catId) && db.Catalysts.TryGetValue(catId, out CatalystDefinition? ca)
                        ? ca
                        : null;
                    AllyHybridDefinition? hybrid = AspectLoomEngine.GetActiveHybrid(db, combat);

                    tex = ProceduralSpriteFactory.GetDragonSprite(chassis, affinity, catalyst, hybrid);
                    _billboardMaterial.SetShaderParameter("albedo_texture", tex);
                    _lastSpriteKey = spriteKey;
                }
            }
            else
            {
                spriteKey = $"hero|{combatant.DefinitionId}";
                quadSize = new Vector2(HeroQuadWidth, HeroQuadHeight);

                if (!string.Equals(_lastSpriteKey, spriteKey, StringComparison.Ordinal))
                {
                    tex = ProceduralSpriteFactory.GetHeroSprite(combatant.DefinitionId, db);
                    _billboardMaterial.SetShaderParameter("albedo_texture", tex);
                    _lastSpriteKey = spriteKey;
                }
            }
        }
        else
        {
            spriteKey = $"enemy|{combatant.DefinitionId}";
            float sz = IsBossOrGolem ? BossEnemyQuadSize : StandardEnemyQuadSize;
            quadSize = new Vector2(sz, sz);

            if (!string.Equals(_lastSpriteKey, spriteKey, StringComparison.Ordinal))
            {
                tex = ProceduralSpriteFactory.GetEnemySprite(combatant.DefinitionId);
                _billboardMaterial.SetShaderParameter("albedo_texture", tex);
                _lastSpriteKey = spriteKey;
            }
        }

        _quadMesh.Size = quadSize;
        float ringScale = (IsDragonVisual || IsBossOrGolem) ? 1.48f : (_isBackRow ? 0.86f : 1.0f);
        if (_groundRing.Mesh is TorusMesh torus)
        {
            torus.InnerRadius = 0.54f * ringScale;
            torus.OuterRadius = 0.66f * ringScale;
        }
    }

    private void ApplySelectionAuraIfEligible()
    {
        if (!_nodesBuilt || _hasBaselineAura)
        {
            return;
        }

        if (_isAlive && IsTargetSelected)
        {
            Color rimCol = _isAllyTarget ? UiThemeFactory.HpGreen : UiThemeFactory.AntiqueGoldBright;
            _billboardMaterial.SetShaderParameter("aura_color", rimCol);
            _billboardMaterial.SetShaderParameter("aura_strength", 0.45f);
            _billboardMaterial.SetShaderParameter("aura_pulse_speed", 4.0f);
            _billboardMaterial.SetShaderParameter("strain_ratio", 0.0f);
        }
        else if (_isAlive && _isHovered)
        {
            _billboardMaterial.SetShaderParameter("aura_color", UiThemeFactory.DraconicAzure);
            _billboardMaterial.SetShaderParameter("aura_strength", 0.30f);
            _billboardMaterial.SetShaderParameter("aura_pulse_speed", 3.2f);
            _billboardMaterial.SetShaderParameter("strain_ratio", 0.0f);
        }
        else
        {
            _billboardMaterial.SetShaderParameter("aura_color", UiThemeFactory.DraconicAzure);
            _billboardMaterial.SetShaderParameter("aura_strength", 0.0f);
            _billboardMaterial.SetShaderParameter("aura_pulse_speed", 3.0f);
            _billboardMaterial.SetShaderParameter("strain_ratio", 0.0f);
        }
    }

    private void UpdateGroundRingColor()
    {
        if (!_nodesBuilt)
        {
            return;
        }

        Color col;
        float emissionEnergy;

        if (!_isAlive)
        {
            col = new Color(0.26f, 0.26f, 0.32f, 0.20f);
            emissionEnergy = 0.08f;
        }
        else if (_isSwapSource)
        {
            col = new Color(UiThemeFactory.DraconicAzure, 0.95f);
            emissionEnergy = 2.0f;
        }
        else if (IsTargetSelected)
        {
            col = _isAllyTarget
                ? new Color(UiThemeFactory.HpGreen, 0.95f)
                : new Color(UiThemeFactory.StrainFeral, 0.95f);
            emissionEnergy = 2.15f;
        }
        else if (IsActiveCommandActor)
        {
            col = new Color(UiThemeFactory.AntiqueGoldBright, 0.95f);
            emissionEnergy = 2.1f;
        }
        else if (_isHovered)
        {
            col = new Color(UiThemeFactory.DraconicAzure, 0.78f);
            emissionEnergy = 1.4f;
        }
        else if (IsPlayer)
        {
            col = _isBackRow
                ? new Color(UiThemeFactory.DraconicAzure, 0.26f)
                : new Color(UiThemeFactory.AntiqueGold, 0.32f);
            emissionEnergy = _isBackRow ? 0.35f : 0.45f;
        }
        else
        {
            col = new Color(new Color("#C44D4D"), 0.28f);
            emissionEnergy = 0.40f;
        }

        _groundRingMaterial.AlbedoColor = col;
        _groundRingMaterial.Emission = new Color(col.R, col.G, col.B, 1.0f);
        _groundRingMaterial.EmissionEnergyMultiplier = emissionEnergy;
    }

    private void UpdateUrgentCallout(CombatantState combatant)
    {
        float topY = (_quadMesh.Size.Y * 0.5f * (1.0f + _baseScale)) + 0.24f;
        _urgentCalloutLabel.Position = new Vector3(0.0f, topY, 0.0f);

        if (!_isAlive)
        {
            _urgentCalloutLabel.Visible = false;
            return;
        }

        if (combatant.IsPlayer)
        {
            if (IsMergedVisual)
            {
                _urgentCalloutLabel.Text = "MERGED";
                _urgentCalloutLabel.Modulate = UiThemeFactory.DraconicAzure;
                _urgentCalloutLabel.Visible = true;
            }
            else
            {
                _urgentCalloutLabel.Visible = false;
            }
        }
        else
        {
            if (combatant.IsChargingUltimate)
            {
                _urgentCalloutLabel.Text = "⚠ CHARGING!";
                _urgentCalloutLabel.Modulate = UiThemeFactory.StrainFeral;
                _urgentCalloutLabel.Visible = true;
            }
            else if (combatant.HasStatus(StatusId.StatusDisrupted))
            {
                _urgentCalloutLabel.Text = "STAGGERED";
                _urgentCalloutLabel.Modulate = UiThemeFactory.AntiqueGoldBright;
                _urgentCalloutLabel.Visible = true;
            }
            else
            {
                _urgentCalloutLabel.Visible = false;
            }
        }
    }
}
