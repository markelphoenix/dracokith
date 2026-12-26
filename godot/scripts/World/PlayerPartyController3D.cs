using Dracokith.App;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.World;

/// <summary>
/// 2.5D isometric player party controller with Minute-1 free sprint (zero encounter penalty),
/// instant 1..6 hero field leader hot-swapping (<c>Q/X/L1/R1</c>),
/// simple Field-Strike (<c>F/LeftClick/X</c>) with visual arc slash, and seamless companion
/// auto-step visuals on context interact (<c>E/Enter/Space/A</c>).
/// </summary>
public partial class PlayerPartyController3D : CharacterBody3D
{
    private const float WalkSpeed = 7.4f;
    private const float SprintMultiplier = 1.55f;
    private const float Gravity = 24.0f;
    private const float StrikeCooldownSeconds = 0.36f;
    private const float StrikeVisualDuration = 0.22f;

    private MeshInstance3D _leaderBillboard = null!;
    private ShaderMaterial _leaderMaterial = null!;
    private MeshInstance3D _footRing = null!;
    private StandardMaterial3D _footRingMat = null!;
    private Node3D _strikeArcPivot = null!;
    private MeshInstance3D _strikeArcMesh = null!;
    private StandardMaterial3D _strikeArcMat = null!;
    private Label3D _leaderVerbBadge = null!;
    private MeshInstance3D _companionStepBillboard = null!;
    private ShaderMaterial _companionStepMat = null!;
    private Label3D _companionStepLabel = null!;

    private Vector3 _facingDirection = new(0.0f, 0.0f, -1.0f);
    private float _walkAnimPhase;
    private float _strikeCooldown;
    private float _strikeVisualTimer;
    private float _verbBadgeTimer;
    private float _companionStepTimer;
    private string _displayedHeroId = string.Empty;

    /// <summary>
    /// Controls whether player movement and exploration actions are currently enabled.
    /// </summary>
    public bool InputActive { get; set; } = true;

    /// <summary>
    /// Optional XZ walkable clamp bounds enforced by the active zone diorama.
    /// </summary>
    public Rect2 WalkableBounds { get; set; } = new(-50.0f, -50.0f, 100.0f, 100.0f);

    /// <summary>
    /// Reference to the zone's isometric camera for screen-aligned planar movement.
    /// </summary>
    public IsometricCamera3D? FollowCamera { get; set; }

    /// <summary>
    /// Current unit facing vector on the XZ ground plane.
    /// </summary>
    public Vector3 FacingDirection => _facingDirection;

    /// <summary>
    /// Callback invoked when the player triggers a Field-Strike (<c>field_action</c>).
    /// </summary>
    public Action<Vector3, Vector3>? OnFieldStrike { get; set; }

    /// <summary>
    /// Callback invoked when the player triggers Context Interact (<c>interact</c>).
    /// </summary>
    public Action? OnInteractPressed { get; set; }

    /// <summary>
    /// Callback invoked after the active field leader is hot-swapped.
    /// </summary>
    public Action<HeroDefinition>? OnFieldLeaderChanged { get; set; }

    public override void _Ready()
    {
        Name = "PlayerParty";

        var collider = new CollisionShape3D
        {
            Name = "BodyCollider",
            Shape = new CapsuleShape3D
            {
                Radius = 0.42f,
                Height = 1.40f
            },
            Position = new Vector3(0.0f, 0.72f, 0.0f)
        };
        AddChild(collider);

        BuildVisuals();
        SyncActiveLeaderVisual(showBadge: false);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!InputActive)
        {
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.CycleLeaderPrev))
        {
            CycleLeader(-1);
            GetViewport()?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.CycleLeaderNext))
        {
            CycleLeader(1);
            GetViewport()?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.Interact))
        {
            OnInteractPressed?.Invoke();
            GetViewport()?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.FieldAction))
        {
            // Prevent left-clicks over interactive HUD controls from also swinging a Field-Strike.
            if (@event is InputEventMouseButton && GetViewport()?.GuiGetHoveredControl() is Button)
            {
                return;
            }

            TriggerFieldStrike();
            GetViewport()?.SetInputAsHandled();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)Math.Clamp(delta, 0.0, 0.1);

        if (_strikeCooldown > 0.0f)
        {
            _strikeCooldown = Math.Max(0.0f, _strikeCooldown - dt);
        }

        UpdateVisualTimers(dt);

        if (!InputActive)
        {
            Velocity = new Vector3(0.0f, Velocity.Y, 0.0f);
            if (!IsOnFloor())
            {
                Velocity = new Vector3(0.0f, Velocity.Y - (Gravity * dt), 0.0f);
                MoveAndSlide();
            }
            return;
        }

        Vector2 rawInput = Input.GetVector(
            GameSession.InputActions.MoveLeft,
            GameSession.InputActions.MoveRight,
            GameSession.InputActions.MoveUp,
            GameSession.InputActions.MoveDown);

        (Vector3 camFwd, Vector3 camRight) = FollowCamera is not null && GodotObject.IsInstanceValid(FollowCamera)
            ? FollowCamera.GetPlanarMovementBasis()
            : (new Vector3(0.0f, 0.0f, -1.0f), new Vector3(1.0f, 0.0f, 0.0f));

        Vector3 moveDir = (camRight * rawInput.X) + (camFwd * (-rawInput.Y));
        bool isMoving = moveDir.LengthSquared() > 0.002f;
        bool isSprinting = Input.IsActionPressed(GameSession.InputActions.Sprint);
        float speed = WalkSpeed * (isSprinting ? SprintMultiplier : 1.0f);

        Vector3 vel = Velocity;
        if (isMoving)
        {
            moveDir = moveDir.Normalized();
            _facingDirection = moveDir;
            vel.X = moveDir.X * speed;
            vel.Z = moveDir.Z * speed;

            if (Math.Abs(rawInput.X) > 0.05f)
            {
                _leaderMaterial.SetShaderParameter("flip_h", rawInput.X < 0.0f);
            }

            _walkAnimPhase += dt * (isSprinting ? 14.5f : 9.5f);
            float hop = Math.Abs(Mathf.Sin(_walkAnimPhase)) * (isSprinting ? 0.16f : 0.10f);
            _leaderBillboard.Position = new Vector3(0.0f, 1.04f + hop, 0.0f);
        }
        else
        {
            vel.X = Mathf.MoveToward(vel.X, 0.0f, WalkSpeed * 8.0f * dt);
            vel.Z = Mathf.MoveToward(vel.Z, 0.0f, WalkSpeed * 8.0f * dt);
            _leaderBillboard.Position = _leaderBillboard.Position.Lerp(new Vector3(0.0f, 1.04f, 0.0f), Math.Clamp(dt * 12.0f, 0.0f, 1.0f));
        }

        vel.Y = IsOnFloor() ? -0.25f : (vel.Y - (Gravity * dt));
        Velocity = vel;
        MoveAndSlide();

        // Keep player safely inside the diorama bounds.
        Vector3 clamped = GlobalPosition;
        clamped.X = Math.Clamp(clamped.X, WalkableBounds.Position.X, WalkableBounds.End.X);
        clamped.Z = Math.Clamp(clamped.Z, WalkableBounds.Position.Y, WalkableBounds.End.Y);
        if (clamped.Y < -4.0f)
        {
            clamped.Y = 0.25f;
        }

        GlobalPosition = clamped;

        // Keep GameSession.State.PlayerPosition synchronized for instant snapshots.
        GameSession? session = GameSession.Instance;
        if (session is { IsInitialized: true })
        {
            session.State.PlayerPosition = new Vec3(GlobalPosition.X, GlobalPosition.Y, GlobalPosition.Z);
        }
    }

    /// <summary>
    /// Refreshes the visible billboard sprite, accent ring, and Strain glow to match
    /// <see cref="GameSession.ActiveFieldLeader"/>.
    /// </summary>
    public void SyncActiveLeaderVisual(bool showBadge = false)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        HeroDefinition def = session.ActiveFieldLeaderDefinition;
        bool changed = !string.Equals(_displayedHeroId, def.Id, StringComparison.Ordinal);
        _displayedHeroId = def.Id;

        Texture2D heroTex = ProceduralSpriteFactory.GetHeroSprite(def);
        Color accent = ParsePaletteColor(def.Palette.Accent, UiThemeFactory.DraconicAzure);

        _leaderMaterial.SetShaderParameter("albedo_texture", heroTex);
        _leaderMaterial.SetShaderParameter("aura_color", accent);

        float strainRatio = Math.Clamp(session.State.Party.DelveLingeringStrain / 100.0f, 0.0f, 1.0f);
        _leaderMaterial.SetShaderParameter("strain_ratio", def.Id == "hero_kael" ? strainRatio * 0.65f : 0.0f);

        _footRingMat.AlbedoColor = new Color(accent, 0.72f);
        _footRingMat.Emission = accent;
        _strikeArcMat.AlbedoColor = new Color(accent.Lightened(0.25f), 0.92f);
        _strikeArcMat.Emission = accent;

        if (showBadge || changed)
        {
            string shortName = def.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? def.Name;
            string shortVerb = FormatShortVerbName(def.FieldVerbName);
            _leaderVerbBadge.Text = $"{shortName} • {shortVerb}";
            _leaderVerbBadge.Modulate = accent.Lightened(0.32f);
            _leaderVerbBadge.Visible = true;
            _verbBadgeTimer = 2.1f;
        }
    }

    /// <summary>
    /// Briefly steps the matching companion's 3D billboard beside the leader when auto-resolving
    /// a field-verb obstacle, forage node, or Aspect Shrine (zero Camp backtracking!).
    /// </summary>
    public void PlayCompanionAutoStep(string? heroId, string? verbLabel = null)
    {
        if (string.IsNullOrWhiteSpace(heroId))
        {
            return;
        }

        GameSession? session = GameSession.Instance;
        HeroDefinition? def = session is { IsInitialized: true } && session.Db.Heroes.TryGetValue(heroId, out HeroDefinition? found)
            ? found
            : null;

        Color accent = def is not null
            ? ParsePaletteColor(def.Palette.Accent, UiThemeFactory.AntiqueGoldBright)
            : UiThemeFactory.AntiqueGoldBright;

        // If the required hero is already the active leader, pulse the leader's slash & badge.
        if (string.Equals(heroId, _displayedHeroId, StringComparison.Ordinal))
        {
            PlayStrikeArcOnly(accent);
            _leaderVerbBadge.Text = $"{def?.Name.Split(' ')[0] ?? "Leader"} • {verbLabel ?? FormatShortVerbName(def?.FieldVerbName ?? "")}!";
            _leaderVerbBadge.Modulate = accent.Lightened(0.35f);
            _leaderVerbBadge.Visible = true;
            _verbBadgeTimer = 1.9f;
            return;
        }

        Texture2D companionTex = def is not null
            ? ProceduralSpriteFactory.GetHeroSprite(def)
            : ProceduralSpriteFactory.GetHeroSprite(heroId);

        _companionStepMat.SetShaderParameter("albedo_texture", companionTex);
        _companionStepMat.SetShaderParameter("aura_color", accent);
        _companionStepMat.SetShaderParameter("aura_strength", 0.95f);

        Vector3 rightOfFacing = _facingDirection.Cross(Vector3.Up).Normalized();
        if (rightOfFacing.LengthSquared() < 0.01f)
        {
            rightOfFacing = Vector3.Right;
        }

        Vector3 stepOffset = (_facingDirection * 0.95f) + (rightOfFacing * 0.85f);
        _companionStepBillboard.Position = new Vector3(stepOffset.X, 1.04f, stepOffset.Z);
        _companionStepBillboard.Visible = true;

        string firstName = def?.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? heroId;
        string shortVerb = !string.IsNullOrWhiteSpace(verbLabel)
            ? verbLabel
            : FormatShortVerbName(def?.FieldVerbName ?? "Field Verb");
        _companionStepLabel.Text = $"{firstName} • {shortVerb}!";
        _companionStepLabel.Modulate = accent.Lightened(0.35f);
        _companionStepLabel.Position = new Vector3(stepOffset.X, 2.38f, stepOffset.Z);
        _companionStepLabel.Visible = true;

        _companionStepTimer = 1.35f;
        PlayStrikeArcOnly(accent);
    }

    /// <summary>
    /// Programmatically triggers the simple Field-Strike action (also callable by smoke tests).
    /// </summary>
    public void TriggerFieldStrike()
    {
        if (_strikeCooldown > 0.0f)
        {
            return;
        }

        _strikeCooldown = StrikeCooldownSeconds;
        ProceduralAudioEngine.Instance?.PlayFieldStrike();

        Color accent = UiThemeFactory.DraconicAzure;
        GameSession? session = GameSession.Instance;
        if (session is { IsInitialized: true })
        {
            accent = ParsePaletteColor(session.ActiveFieldLeaderDefinition.Palette.Accent, UiThemeFactory.DraconicAzure);
        }

        PlayStrikeArcOnly(accent);
        OnFieldStrike?.Invoke(GlobalPosition, _facingDirection);
    }

    private void CycleLeader(int delta)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized || session.State.Party.Heroes.Count <= 1)
        {
            return;
        }

        HeroRuntimeState? next = session.CycleFieldLeader(delta);
        if (next is null)
        {
            return;
        }

        ProceduralAudioEngine.Instance?.PlayUiMove();
        SyncActiveLeaderVisual(showBadge: true);
        OnFieldLeaderChanged?.Invoke(session.ActiveFieldLeaderDefinition);
    }

    private void PlayStrikeArcOnly(Color accent)
    {
        _strikeVisualTimer = StrikeVisualDuration;
        _strikeArcMat.AlbedoColor = new Color(accent.Lightened(0.25f), 0.92f);
        _strikeArcMat.Emission = accent;
        _strikeArcPivot.Visible = true;

        float baseYaw = Mathf.Atan2(_facingDirection.X, _facingDirection.Z);
        _strikeArcPivot.Rotation = new Vector3(0.0f, baseYaw - 0.85f, 0.0f);
    }

    private void UpdateVisualTimers(float dt)
    {
        if (_strikeVisualTimer > 0.0f)
        {
            _strikeVisualTimer = Math.Max(0.0f, _strikeVisualTimer - dt);
            float progress = 1.0f - (_strikeVisualTimer / StrikeVisualDuration);
            float baseYaw = Mathf.Atan2(_facingDirection.X, _facingDirection.Z);
            _strikeArcPivot.Rotation = new Vector3(0.0f, baseYaw - 0.85f + (progress * 1.75f), 0.0f);
            float fade = 1.0f - (progress * 0.85f);
            _strikeArcMat.AlbedoColor = new Color(_strikeArcMat.Emission.Lightened(0.25f), fade);

            if (_strikeVisualTimer <= 0.0f)
            {
                _strikeArcPivot.Visible = false;
            }
        }

        if (_verbBadgeTimer > 0.0f)
        {
            _verbBadgeTimer = Math.Max(0.0f, _verbBadgeTimer - dt);
            if (_verbBadgeTimer <= 0.0f)
            {
                _leaderVerbBadge.Visible = false;
            }
        }

        if (_companionStepTimer > 0.0f)
        {
            _companionStepTimer = Math.Max(0.0f, _companionStepTimer - dt);
            if (_companionStepTimer <= 0.0f)
            {
                _companionStepBillboard.Visible = false;
                _companionStepLabel.Visible = false;
            }
        }
    }

    private void BuildVisuals()
    {
        Texture2D initialTex = ProceduralSpriteFactory.GetHeroSprite("hero_kael");
        _leaderMaterial = ProceduralSpriteFactory.CreateBillboardMaterial(
            initialTex,
            auraColor: UiThemeFactory.DraconicAzure,
            auraStrength: 0.16f,
            spherical: false);

        _leaderBillboard = new MeshInstance3D
        {
            Name = "LeaderBillboard",
            Mesh = new QuadMesh { Size = new Vector2(1.36f, 2.04f) },
            MaterialOverride = _leaderMaterial,
            Position = new Vector3(0.0f, 1.04f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_leaderBillboard);

        // Ground leader accent ring
        _footRingMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(UiThemeFactory.DraconicAzure, 0.72f),
            EmissionEnabled = true,
            Emission = UiThemeFactory.DraconicAzure,
            EmissionEnergyMultiplier = 0.85f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        _footRing = new MeshInstance3D
        {
            Name = "LeaderFootRing",
            Mesh = new TorusMesh
            {
                InnerRadius = 0.56f,
                OuterRadius = 0.72f,
                Rings = 20,
                RingSegments = 8
            },
            MaterialOverride = _footRingMat,
            Position = new Vector3(0.0f, 0.05f, 0.0f),
            Scale = new Vector3(1.0f, 0.14f, 1.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_footRing);

        // Field-Strike glowing crescent arc slash
        _strikeArcPivot = new Node3D
        {
            Name = "StrikeArcPivot",
            Position = new Vector3(0.0f, 0.95f, 0.0f),
            Visible = false
        };
        AddChild(_strikeArcPivot);

        _strikeArcMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(UiThemeFactory.DraconicAzure, 0.92f),
            EmissionEnabled = true,
            Emission = UiThemeFactory.DraconicAzure,
            EmissionEnergyMultiplier = 2.4f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        _strikeArcMesh = new MeshInstance3D
        {
            Name = "StrikeSlashBlade",
            Mesh = new BoxMesh { Size = new Vector3(0.28f, 0.14f, 1.85f) },
            MaterialOverride = _strikeArcMat,
            Position = new Vector3(0.0f, 0.0f, 1.25f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _strikeArcPivot.AddChild(_strikeArcMesh);

        var strikeCross = new MeshInstance3D
        {
            Name = "StrikeSlashTip",
            Mesh = new BoxMesh { Size = new Vector3(1.15f, 0.10f, 0.34f) },
            MaterialOverride = _strikeArcMat,
            Position = new Vector3(0.0f, 0.0f, 2.05f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _strikeArcPivot.AddChild(strikeCross);

        // Floating hero/verb hot-swap badge
        _leaderVerbBadge = new Label3D
        {
            Name = "LeaderVerbBadge",
            Position = new Vector3(0.0f, 2.48f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 26,
            OutlineSize = 9,
            PixelSize = 0.0088f,
            OutlineModulate = new Color("#0F131C"),
            NoDepthTest = true,
            Visible = false
        };
        AddChild(_leaderVerbBadge);

        // Auto-step companion billboard (briefly steps beside leader when triggering another hero's verb)
        _companionStepMat = ProceduralSpriteFactory.CreateBillboardMaterial(
            initialTex,
            auraColor: UiThemeFactory.AntiqueGoldBright,
            auraStrength: 0.9f,
            spherical: false);

        _companionStepBillboard = new MeshInstance3D
        {
            Name = "CompanionAutoStepBillboard",
            Mesh = new QuadMesh { Size = new Vector2(1.30f, 1.95f) },
            MaterialOverride = _companionStepMat,
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_companionStepBillboard);

        _companionStepLabel = new Label3D
        {
            Name = "CompanionAutoStepLabel",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 24,
            OutlineSize = 8,
            PixelSize = 0.0085f,
            OutlineModulate = new Color("#10121A"),
            NoDepthTest = true,
            Visible = false
        };
        AddChild(_companionStepLabel);
    }

    public static string FormatShortVerbName(string fullVerbName)
    {
        if (string.IsNullOrWhiteSpace(fullVerbName))
        {
            return "Field Verb";
        }

        int slashIdx = fullVerbName.IndexOf('/');
        return slashIdx > 0 ? fullVerbName[..slashIdx].Trim() : fullVerbName.Trim();
    }

    private static Color ParsePaletteColor(string? hex, Color fallback)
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
}
