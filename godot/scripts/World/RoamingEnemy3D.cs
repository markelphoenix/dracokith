using Dracokith.App;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.World;

/// <summary>
/// Visible roaming encounter patrol or boss guardian in 2.5D space (zero invisible step-RNG,
/// zero field traps/stealth bait). Shows patrol movement, red aggro ring when spotting the party,
/// green <c>INSTANT CLEAR</c> tag when &gt;= 8 levels below average party level, and triggers
/// standard battle on body contact or Opening EX / Instant Field-Clear when struck!
/// </summary>
public partial class RoamingEnemy3D : Node3D
{
    private readonly List<Vector3> _waypoints = [];
    private MeshInstance3D _leadSpriteMesh = null!;
    private ShaderMaterial _leadSpriteMat = null!;
    private MeshInstance3D? _flankerSpriteMesh;
    private ShaderMaterial? _flankerSpriteMat;
    private MeshInstance3D _aggroRing = null!;
    private StandardMaterial3D _aggroRingMat = null!;
    private Label3D _badgeLabel = null!;

    private int _currentWaypointIndex;
    private float _bobTime;
    private float _despawnTimer;
    private float _flashTimer;
    private bool _isDespawning;
    private bool _isAggro;
    private bool _canInstantClear;
    private bool _isSealedByObstacle;
    private float _spriteHalfHeight = 0.78f;

    public string PackId { get; private set; } = string.Empty;

    public string PackDisplayName { get; private set; } = string.Empty;

    public string LeadEnemyId { get; private set; } = string.Empty;

    public int PackLevel { get; private set; } = 1;

    public bool IsBoss { get; private set; }

    public string? RequiredObstacleId { get; private set; }

    public string? DespawnWhenBeatCompletedId { get; private set; }

    public bool StoryCampaignOnly { get; private set; }

    public float PatrolSpeed { get; set; } = 2.15f;

    public float ChaseSpeed { get; set; } = 3.55f;

    public float AggroRadius { get; set; } = 6.2f;

    public float ContactRadius { get; set; } = 1.35f;

    public bool IsDefeated { get; private set; }

    public bool IsActiveInWorld => Visible && !IsDefeated && !_isDespawning && !_isSealedByObstacle;

    public bool CanBeFieldStruck => Visible && !IsDefeated && !_isDespawning && !_isSealedByObstacle;

    public void Configure(
        string packId,
        Vector3 homePosition,
        Vector3[]? patrolOffsets = null,
        string? requiredObstacleId = null,
        string? despawnWhenBeatCompletedId = null,
        bool storyCampaignOnly = false,
        float? aggroRadiusOverride = null)
    {
        PackId = packId;
        RequiredObstacleId = requiredObstacleId;
        DespawnWhenBeatCompletedId = despawnWhenBeatCompletedId;
        StoryCampaignOnly = storyCampaignOnly;
        Position = homePosition;
        Name = $"RoamingPack_{packId}";

        ResolvePackMetadata();

        _waypoints.Clear();
        if (patrolOffsets is { Length: > 0 })
        {
            for (int i = 0; i < patrolOffsets.Length; i++)
            {
                _waypoints.Add(homePosition + patrolOffsets[i]);
            }
        }
        else
        {
            _waypoints.Add(homePosition);
        }

        if (IsBoss)
        {
            PatrolSpeed = 0.85f;
            ChaseSpeed = 2.10f;
            AggroRadius = 5.4f;
            ContactRadius = 2.05f;
        }

        if (aggroRadiusOverride.HasValue)
        {
            AggroRadius = aggroRadiusOverride.Value;
        }

        BuildVisuals();
        RefreshFromSession();
    }

    public void UpdateBehavior(double delta, Vector3 playerPosition, bool allowMovementAndAggro, Action<RoamingEnemy3D> onPlayerContact)
    {
        float dt = (float)Math.Clamp(delta, 0.0, 0.1);
        _bobTime += dt;

        if (_isDespawning)
        {
            _despawnTimer -= dt;
            float t = Math.Clamp(_despawnTimer / 0.35f, 0.0f, 1.0f);
            Scale = Vector3.One * Math.Max(0.01f, t * 1.25f);
            _leadSpriteMat.SetShaderParameter("flash_amount", 1.0f);
            if (_despawnTimer <= 0.0f)
            {
                _isDespawning = false;
                IsDefeated = true;
                Visible = false;
                Scale = Vector3.One;
            }
            return;
        }

        if (!Visible || IsDefeated)
        {
            return;
        }

        if (_flashTimer > 0.0f)
        {
            _flashTimer = Math.Max(0.0f, _flashTimer - dt);
            _leadSpriteMat.SetShaderParameter("flash_amount", _flashTimer > 0.0f ? 0.85f : 0.0f);
        }

        // Gentle idle bob
        float bobAmp = IsBoss ? 0.07f : 0.11f;
        float bobSpeed = _isAggro ? 7.5f : 3.4f;
        float bob = Math.Abs(Mathf.Sin(_bobTime * bobSpeed)) * bobAmp;
        _leadSpriteMesh.Position = new Vector3(0.0f, _spriteHalfHeight + bob, 0.0f);

        if (_flankerSpriteMesh is not null)
        {
            float flankBob = Math.Abs(Mathf.Sin((_bobTime * bobSpeed) + 1.4f)) * (bobAmp * 0.85f);
            _flankerSpriteMesh.Position = new Vector3(0.82f, (_spriteHalfHeight * 0.82f) + flankBob, -0.45f);
        }

        if (!allowMovementAndAggro || _isSealedByObstacle)
        {
            UpdateRingVisual(dt, false);
            return;
        }

        Vector3 toPlayer = playerPosition - GlobalPosition;
        toPlayer.Y = 0.0f;
        float distToPlayer = toPlayer.Length();

        bool playerSpotted = distToPlayer <= AggroRadius;
        _isAggro = playerSpotted;

        if (playerSpotted)
        {
            if (distToPlayer > 0.05f)
            {
                Vector3 dir = toPlayer / distToPlayer;
                // Weak instant-clear mobs hop timidly in place or slow-advance so the player can easily field-strike them!
                float speed = _canInstantClear ? (PatrolSpeed * 0.45f) : ChaseSpeed;
                GlobalPosition += dir * speed * dt;
                _leadSpriteMat.SetShaderParameter("flip_h", dir.X > 0.0f);
            }

            if (distToPlayer <= ContactRadius)
            {
                onPlayerContact(this);
                return;
            }
        }
        else if (_waypoints.Count > 1)
        {
            Vector3 targetWp = _waypoints[_currentWaypointIndex];
            Vector3 toWp = targetWp - Position;
            toWp.Y = 0.0f;
            float wpDist = toWp.Length();
            if (wpDist < 0.35f)
            {
                _currentWaypointIndex = (_currentWaypointIndex + 1) % _waypoints.Count;
            }
            else
            {
                Vector3 moveDir = toWp / wpDist;
                Position += moveDir * PatrolSpeed * dt;
                _leadSpriteMat.SetShaderParameter("flip_h", moveDir.X > 0.0f);
            }
        }

        UpdateRingVisual(dt, playerSpotted);
    }

    public void RefreshFromSession()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        bool hiddenByProgression =
            (StoryCampaignOnly && session.State.Progression.StartMode == GameStartMode.VerticalSliceSandbox) ||
            (!string.IsNullOrWhiteSpace(DespawnWhenBeatCompletedId) &&
             session.State.Progression.IsBeatCompleted(DespawnWhenBeatCompletedId));

        IsDefeated = session.State.WorldSlice.DefeatedPackIds.Contains(PackId) || hiddenByProgression;
        _canInstantClear = !IsDefeated && session.CanInstantFieldClear(PackId);
        _isSealedByObstacle = !string.IsNullOrWhiteSpace(RequiredObstacleId) &&
                              !session.State.WorldSlice.ClearedObstacleIds.Contains(RequiredObstacleId);

        Visible = !IsDefeated;
        Scale = Vector3.One;
        _isDespawning = false;

        if (_badgeLabel is not null)
        {
            if (_isSealedByObstacle)
            {
                _badgeLabel.Text = $"{PackDisplayName}\n[Lv {PackLevel} • SEALED]";
                _badgeLabel.Modulate = UiThemeFactory.DraconicAzure;
            }
            else if (_canInstantClear)
            {
                _badgeLabel.Text = $"{PackDisplayName} (Lv {PackLevel})\n[INSTANT CLEAR • F]";
                _badgeLabel.Modulate = new Color("#59F08A");
            }
            else if (IsBoss)
            {
                _badgeLabel.Text = $"★ BOSS • {PackDisplayName}\nLv {PackLevel} • Strike [F] for EX Ambush";
                _badgeLabel.Modulate = new Color("#FF9E54");
            }
            else
            {
                _badgeLabel.Text = $"{PackDisplayName}\nLv {PackLevel}";
                _badgeLabel.Modulate = UiThemeFactory.ParchmentLight;
            }
        }

        if (_leadSpriteMat is not null)
        {
            if (_isSealedByObstacle)
            {
                _leadSpriteMat.SetShaderParameter("aura_color", UiThemeFactory.DraconicAzure);
                _leadSpriteMat.SetShaderParameter("aura_strength", 0.55f);
            }
            else if (_canInstantClear)
            {
                _leadSpriteMat.SetShaderParameter("aura_color", new Color("#49E87A"));
                _leadSpriteMat.SetShaderParameter("aura_strength", 0.50f);
            }
            else if (IsBoss)
            {
                _leadSpriteMat.SetShaderParameter("aura_color", new Color("#FF5940"));
                _leadSpriteMat.SetShaderParameter("aura_strength", 0.72f);
            }
            else
            {
                _leadSpriteMat.SetShaderParameter("aura_color", new Color("#F2A849"));
                _leadSpriteMat.SetShaderParameter("aura_strength", 0.14f);
            }
        }
    }

    public void PlayHitFlash()
    {
        _flashTimer = 0.18f;
        _leadSpriteMat.SetShaderParameter("flash_color", Colors.White);
        _leadSpriteMat.SetShaderParameter("flash_amount", 0.90f);
    }

    public void PlayInstantClearDespawn()
    {
        _isDespawning = true;
        _despawnTimer = 0.35f;
        _leadSpriteMat.SetShaderParameter("flash_color", UiThemeFactory.AntiqueGoldBright);
        _leadSpriteMat.SetShaderParameter("flash_amount", 1.0f);
        if (_flankerSpriteMat is not null)
        {
            _flankerSpriteMat.SetShaderParameter("flash_color", UiThemeFactory.AntiqueGoldBright);
            _flankerSpriteMat.SetShaderParameter("flash_amount", 1.0f);
        }
    }

    private void ResolvePackMetadata()
    {
        GameSession? session = GameSession.Instance;
        if (session is { IsInitialized: true } &&
            session.Db.EncounterPacks.TryGetValue(PackId, out EncounterPackDefinition? pack))
        {
            PackDisplayName = !string.IsNullOrWhiteSpace(pack.Name) ? pack.Name : PackId;
            PackLevel = pack.PackLevel;
            IsBoss = pack.IsBossEncounter;
            LeadEnemyId = pack.EnemyIds.Count > 0 ? pack.EnemyIds[0] : "enemy_meadow_slime";
            return;
        }

        PackDisplayName = PackId;
        LeadEnemyId = "enemy_meadow_slime";
    }

    private void BuildVisuals()
    {
        Texture2D leadTex = ProceduralSpriteFactory.GetEnemySprite(LeadEnemyId);
        float spriteScale = IsBoss ? 2.55f : 1.50f;
        _spriteHalfHeight = (spriteScale * 0.5f) + 0.06f;

        _leadSpriteMat = ProceduralSpriteFactory.CreateBillboardMaterial(
            leadTex,
            auraColor: IsBoss ? new Color("#FF5940") : UiThemeFactory.AntiqueGold,
            auraStrength: IsBoss ? 0.65f : 0.15f,
            spherical: false);

        _leadSpriteMesh = new MeshInstance3D
        {
            Name = "LeadEnemyBillboard",
            Mesh = new QuadMesh { Size = new Vector2(spriteScale, spriteScale) },
            MaterialOverride = _leadSpriteMat,
            Position = new Vector3(0.0f, _spriteHalfHeight, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_leadSpriteMesh);

        // Add subtle second pack member silhouette for multi-enemy non-boss packs so patrols feel alive!
        GameSession? session = GameSession.Instance;
        if (!IsBoss &&
            session is { IsInitialized: true } &&
            session.Db.EncounterPacks.TryGetValue(PackId, out EncounterPackDefinition? pack) &&
            pack.EnemyIds.Count > 1)
        {
            string flankerId = pack.EnemyIds[^1];
            Texture2D flankTex = ProceduralSpriteFactory.GetEnemySprite(flankerId);
            _flankerSpriteMat = ProceduralSpriteFactory.CreateBillboardMaterial(
                flankTex,
                auraColor: UiThemeFactory.AntiqueGold,
                auraStrength: 0.08f,
                spherical: false);

            float flankSize = spriteScale * 0.78f;
            _flankerSpriteMesh = new MeshInstance3D
            {
                Name = "FlankerEnemyBillboard",
                Mesh = new QuadMesh { Size = new Vector2(flankSize, flankSize) },
                MaterialOverride = _flankerSpriteMat,
                Position = new Vector3(0.82f, (flankSize * 0.5f) + 0.04f, -0.45f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_flankerSpriteMesh);
        }

        // Ground aggro / instant-clear ring
        _aggroRingMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.95f, 0.35f, 0.25f, 0.45f),
            EmissionEnabled = true,
            Emission = new Color(0.95f, 0.25f, 0.20f),
            EmissionEnergyMultiplier = 0.8f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        float ringRadius = IsBoss ? 1.85f : 1.05f;
        _aggroRing = new MeshInstance3D
        {
            Name = "AggroRing",
            Mesh = new TorusMesh
            {
                InnerRadius = ringRadius - 0.16f,
                OuterRadius = ringRadius,
                Rings = 24,
                RingSegments = 8
            },
            MaterialOverride = _aggroRingMat,
            Position = new Vector3(0.0f, 0.05f, 0.0f),
            Scale = new Vector3(1.0f, 0.14f, 1.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_aggroRing);

        // Floating pack name + Lv / INSTANT CLEAR badge
        _badgeLabel = new Label3D
        {
            Name = "PackBadge",
            Position = new Vector3(0.0f, spriteScale + 0.55f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = IsBoss ? 28 : 23,
            OutlineSize = 9,
            PixelSize = 0.0088f,
            NoDepthTest = false,
            OutlineModulate = new Color("#10121A")
        };
        AddChild(_badgeLabel);
    }

    private void UpdateRingVisual(float dt, bool spotted)
    {
        _ = dt;
        float pulse = 0.5f + (0.5f * Mathf.Sin(_bobTime * (spotted ? 8.5f : 2.6f)));
        Color col;
        float alpha;
        float scale;

        if (_isSealedByObstacle)
        {
            col = UiThemeFactory.DraconicAzure;
            alpha = 0.40f;
            scale = 1.0f;
        }
        else if (_canInstantClear)
        {
            col = new Color("#49E87A");
            alpha = spotted ? 0.85f : 0.55f;
            scale = 1.0f + (0.08f * pulse);
        }
        else if (spotted)
        {
            col = new Color("#FF3B30");
            alpha = 0.92f;
            scale = 1.12f + (0.14f * pulse);
        }
        else
        {
            col = IsBoss ? new Color("#E8603C") : new Color("#C89B54");
            alpha = IsBoss ? 0.62f : 0.32f;
            scale = 0.96f + (0.04f * pulse);
        }

        _aggroRingMat.AlbedoColor = new Color(col, alpha);
        _aggroRingMat.Emission = col;
        _aggroRingMat.EmissionEnergyMultiplier = spotted ? (1.8f + (0.8f * pulse)) : 0.55f;
        _aggroRing.Scale = new Vector3(scale, 0.14f, scale);
    }
}
