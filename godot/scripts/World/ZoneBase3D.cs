using Dracokith.App;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.World;
using Godot;

namespace Dracokith.World;

/// <summary>
/// Shared 2.5D isometric world zone base class implementing the locked integration contract
/// for <c>MainController</c> (<see cref="ZoneId"/>, <see cref="SpawnAt"/>, <see cref="SetInputActive"/>,
/// <see cref="RefreshWorldState"/>, <see cref="GetPlayerPosition"/>) plus shared 2.5D greybox diorama
/// builders, foreground wall dither cutout registration, Field-Strike ambush / Instant Field-Clear
/// resolution, and zero-backtrack companion auto-step interactions.
/// </summary>
public abstract partial class ZoneBase3D : Node3D
{
    private readonly Dictionary<string, Vector3> _spawnPoints = new(StringComparer.Ordinal);
    private readonly List<RoamingEnemy3D> _roamingEnemies = [];
    private readonly List<InteractableNode3D> _interactables = [];
    private readonly List<StoryTriggerArea3D> _storyTriggers = [];
    private readonly List<FloatingPopup3D> _activePopups = [];

    private InteractableNode3D? _highlightedInteractable;
    private string? _pendingSpawnPoint;
    private bool _isBuilt;
    private bool _stateSignalConnected;
    private float _encounterGraceTimer = 1.25f;

    private sealed class FloatingPopup3D
    {
        public Label3D Label { get; init; } = null!;
        public float TimeRemaining { get; set; }
    }

    // =========================================================================
    // LOCKED INTEGRATION CONTRACT (MUST MATCH MainController EXACTLY)
    // =========================================================================

    public abstract string ZoneId { get; }

    public virtual void SpawnAt(string spawnPointId)
    {
        if (!_isBuilt)
        {
            _pendingSpawnPoint = spawnPointId;
            return;
        }

        Vector3 target = ResolveSpawnPoint(spawnPointId);
        Player.GlobalPosition = target;
        Player.Velocity = Vector3.Zero;
        Camera.SnapToTarget();
        _encounterGraceTimer = 1.40f;

        GameSession? session = GameSession.Instance;
        if (session is { IsInitialized: true })
        {
            session.State.ActiveZoneId = ZoneId;
            session.State.PlayerPosition = new Vec3(target.X, target.Y, target.Z);
            session.State.WorldSlice.VisitedZoneIds.Add(ZoneId);
        }

        RefreshWorldState();
    }

    public virtual void SetInputActive(bool active)
    {
        InputActive = active;

        if (Player is not null && GodotObject.IsInstanceValid(Player))
        {
            Player.InputActive = active;
        }

        if (Hud is not null && GodotObject.IsInstanceValid(Hud))
        {
            Hud.SetHudVisible(active);
        }

        if (active)
        {
            _encounterGraceTimer = 1.40f;
            RefreshWorldState();
        }
    }

    public virtual void RefreshWorldState()
    {
        if (!_isBuilt)
        {
            return;
        }

        for (int i = 0; i < _roamingEnemies.Count; i++)
        {
            if (GodotObject.IsInstanceValid(_roamingEnemies[i]))
            {
                _roamingEnemies[i].RefreshFromSession();
            }
        }

        for (int i = 0; i < _storyTriggers.Count; i++)
        {
            if (GodotObject.IsInstanceValid(_storyTriggers[i]))
            {
                _storyTriggers[i].RefreshFromSession();
            }
        }

        if (Player is not null && GodotObject.IsInstanceValid(Player))
        {
            Player.SyncActiveLeaderVisual(showBadge: false);
        }

        OnRefreshZoneState();

        if (Hud is not null && GodotObject.IsInstanceValid(Hud))
        {
            Hud.Refresh();
        }
    }

    public Vector3 GetPlayerPosition()
    {
        if (Player is not null && GodotObject.IsInstanceValid(Player))
        {
            return Player.GlobalPosition;
        }

        return Vector3.Zero;
    }

    // =========================================================================
    // Exposed Zone Components & Metadata
    // =========================================================================

    protected abstract string ZoneDisplayName { get; }

    protected abstract string ZoneRegisterSubtitle { get; }

    protected virtual Rect2 ZoneWalkableBounds => new(-40.0f, -40.0f, 80.0f, 80.0f);

    public bool InputActive { get; protected set; } = true;

    public Node3D GeometryRoot { get; private set; } = null!;

    public Node3D EnemiesRoot { get; private set; } = null!;

    public Node3D InteractablesRoot { get; private set; } = null!;

    public Node3D StoryTriggersRoot { get; private set; } = null!;

    public IsometricCamera3D Camera { get; private set; } = null!;

    public PlayerPartyController3D Player { get; private set; } = null!;

    public ExplorationHud Hud { get; private set; } = null!;

    public IReadOnlyList<RoamingEnemy3D> RoamingEnemies => _roamingEnemies;

    public IReadOnlyList<InteractableNode3D> Interactables => _interactables;

    public IReadOnlyList<StoryTriggerArea3D> StoryTriggers => _storyTriggers;

    public StoryTriggerArea3D? FindStoryTrigger(string beatId)
    {
        for (int i = 0; i < _storyTriggers.Count; i++)
        {
            if (string.Equals(_storyTriggers[i].BeatId, beatId, StringComparison.Ordinal))
            {
                return _storyTriggers[i];
            }
        }

        return null;
    }

    public InteractableNode3D? FindInteractable(string interactableId)
    {
        for (int i = 0; i < _interactables.Count; i++)
        {
            if (string.Equals(_interactables[i].InteractableId, interactableId, StringComparison.Ordinal))
            {
                return _interactables[i];
            }
        }

        return null;
    }

    public RoamingEnemy3D? FindRoamingPack(string packId)
    {
        for (int i = 0; i < _roamingEnemies.Count; i++)
        {
            if (string.Equals(_roamingEnemies[i].PackId, packId, StringComparison.Ordinal))
            {
                return _roamingEnemies[i];
            }
        }

        return null;
    }

    public override void _Ready()
    {
        GeometryRoot = new Node3D { Name = "Geometry" };
        AddChild(GeometryRoot);

        EnemiesRoot = new Node3D { Name = "RoamingEnemies" };
        AddChild(EnemiesRoot);

        InteractablesRoot = new Node3D { Name = "Interactables" };
        AddChild(InteractablesRoot);

        StoryTriggersRoot = new Node3D { Name = "StoryTriggers" };
        AddChild(StoryTriggersRoot);

        Camera = new IsometricCamera3D { Name = "IsometricCamera" };
        AddChild(Camera);

        Player = new PlayerPartyController3D
        {
            Name = "PlayerParty",
            FollowCamera = Camera,
            WalkableBounds = ZoneWalkableBounds,
            InputActive = InputActive
        };
        Player.OnFieldStrike = HandleFieldStrike;
        Player.OnInteractPressed = HandleInteractPressed;
        Player.OnFieldLeaderChanged = _ => Hud.Refresh();
        AddChild(Player);

        Camera.FollowTarget = Player;

        Hud = new ExplorationHud
        {
            Name = "ExplorationHud",
            OnCampOrMapClicked = OpenCampOrMapShortcut,
            OnCodexMentorsClicked = OpenCodexMentorsShortcut,
            OnWorldMapClicked = OpenWorldMapShortcut,
            OnCycleLeaderClicked = () =>
            {
                if (InputActive &&
                    GameSession.Instance is { IsInitialized: true } session &&
                    session.State.Party.Heroes.Count > 1)
                {
                    session.CycleFieldLeader(1);
                    ProceduralAudioEngine.Instance?.PlayUiMove();
                    Player.SyncActiveLeaderVisual(showBadge: true);
                    Hud.Refresh();
                }
            }
        };
        AddChild(Hud);
        Hud.SetZoneHeader(ZoneId, ZoneDisplayName, ZoneRegisterSubtitle);
        Hud.SetHudVisible(InputActive);

        RegisterSpawnPoint("default", Vector3.Zero);
        RegisterSpawnPoint(ZoneId, Vector3.Zero);

        BuildZoneGeometryAndEntities();
        _isBuilt = true;

        GameSession? session = GameSession.Instance;
        if (session is not null && !_stateSignalConnected)
        {
            session.StateChanged += OnSessionStateChanged;
            _stateSignalConnected = true;
        }

        string initialSpawn = _pendingSpawnPoint ?? "default";
        _pendingSpawnPoint = null;
        SpawnAt(initialSpawn);
    }

    public override void _ExitTree()
    {
        GameSession? session = GameSession.Instance;
        if (session is not null && _stateSignalConnected && GodotObject.IsInstanceValid(session))
        {
            session.StateChanged -= OnSessionStateChanged;
            _stateSignalConnected = false;
        }

        Camera?.ClearDitherWallMaterials();
        _activePopups.Clear();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!InputActive)
        {
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.OpenCampMenu))
        {
            OpenCampOrMapShortcut();
            GetViewport()?.SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(GameSession.InputActions.OpenCodexMenu))
        {
            OpenCodexMentorsShortcut();
            GetViewport()?.SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (!_isBuilt)
        {
            return;
        }

        float dt = (float)Math.Clamp(delta, 0.0, 0.1);
        if (_encounterGraceTimer > 0.0f)
        {
            _encounterGraceTimer = Math.Max(0.0f, _encounterGraceTimer - dt);
        }

        UpdateFloatingPopups(dt);
        UpdateProximityInteractable();

        Vector3 playerPos = Player.GlobalPosition;
        bool allowAggro = InputActive && _encounterGraceTimer <= 0.0f;
        for (int i = 0; i < _roamingEnemies.Count; i++)
        {
            RoamingEnemy3D enemy = _roamingEnemies[i];
            if (GodotObject.IsInstanceValid(enemy))
            {
                enemy.UpdateBehavior(delta, playerPos, allowAggro, HandleEnemyBodyContact);
            }
        }
    }

    protected abstract void BuildZoneGeometryAndEntities();

    protected virtual void OnRefreshZoneState()
    {
    }

    // =========================================================================
    // Spawn & Navigation Helpers
    // =========================================================================

    protected void RegisterSpawnPoint(string spawnId, Vector3 worldPos)
    {
        if (!string.IsNullOrWhiteSpace(spawnId))
        {
            _spawnPoints[spawnId] = worldPos;
        }
    }

    protected virtual Vector3 ResolveSpawnPoint(string spawnPointId)
    {
        if (!string.IsNullOrWhiteSpace(spawnPointId))
        {
            if (_spawnPoints.TryGetValue(spawnPointId, out Vector3 exact))
            {
                return exact;
            }

            if (string.Equals(spawnPointId, "snapshot_restore", StringComparison.Ordinal) &&
                GameSession.Instance is { IsInitialized: true } session)
            {
                Vec3 saved = session.State.PlayerPosition;
                return ClampToBounds(new Vector3(saved.X, Math.Max(0.0f, saved.Y), saved.Z));
            }
        }

        if (_spawnPoints.TryGetValue("default", out Vector3 fallback))
        {
            return fallback;
        }

        return Vector3.Zero;
    }

    private Vector3 ClampToBounds(Vector3 pos)
    {
        return new Vector3(
            Math.Clamp(pos.X, ZoneWalkableBounds.Position.X, ZoneWalkableBounds.End.X),
            pos.Y,
            Math.Clamp(pos.Z, ZoneWalkableBounds.Position.Y, ZoneWalkableBounds.End.Y));
    }

    private void OnSessionStateChanged()
    {
        RefreshWorldState();
    }

    private void OpenCampOrMapShortcut()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        if (string.Equals(ZoneId, MicroContinentEngine.ValleyZoneId, StringComparison.Ordinal))
        {
            if (!session.HasFeature(CanonicalFeatureFlags.CampfireLoops))
            {
                ProceduralAudioEngine.Instance?.PlayUiCancel();
                session.ShowToast("Alderbrook Sanctuary Hearth opens once Lyra joins your party!");
                return;
            }

            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            session.RequestOverlay("campfire", "camp_alder_hearth");
        }
        else
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            session.RequestOverlay("world_map", ZoneId);
        }
    }

    private void OpenCodexMentorsShortcut()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        if (!session.HasFeature(CanonicalFeatureFlags.ScanCodex) &&
            !session.HasFeature(CanonicalFeatureFlags.MentorsCodex))
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            session.ShowToast("The Party Skill Codex opens once Torin joins your party!");
            return;
        }

        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        session.RequestOverlay("codex_mentor", "codex");
    }

    private void OpenWorldMapShortcut()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        session.RequestOverlay("world_map", ZoneId);
    }

    // =========================================================================
    // Field-Strike, Instant Field-Clear, Ambush EX & Auto-Step Interactions
    // =========================================================================

    private void HandleFieldStrike(Vector3 origin, Vector3 facingDir)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        RoamingEnemy3D? targetEnemy = FindBestFieldStrikeTarget(origin, facingDir);
        if (targetEnemy is not null)
        {
            Camera.AddImpactShake(0.45f);
            if (session.CanInstantFieldClear(targetEnemy.PackId))
            {
                InstantFieldClearResult res = session.TryInstantFieldClear(targetEnemy.PackId);
                if (res.Cleared)
                {
                    ProceduralAudioEngine.Instance?.PlayHit(crit: true);
                    ProceduralAudioEngine.Instance?.PlayComboChime(3);
                    targetEnemy.PlayInstantClearDespawn();

                    string drops = res.DroppedItemIds.Count > 0
                        ? $" • Drop: {FormatItemDisplayName(res.DroppedItemIds[0])}"
                        : string.Empty;
                    string toast = $"★ INSTANT FIELD-CLEAR! {targetEnemy.PackDisplayName}: +{res.ExpAwardedPerHero} EXP/hero, +{res.GoldAwarded}z, +1 Haven Tick{drops}";
                    session.ShowToast(toast);
                    SpawnFloatingWorldPopup(
                        targetEnemy.GlobalPosition + new Vector3(0.0f, 1.9f, 0.0f),
                        $"★ INSTANT CLEAR!\n+{res.ExpAwardedPerHero} EXP • +1 Haven Tick",
                        UiThemeFactory.AntiqueGoldBright);
                    Hud.Refresh();
                    session.EvaluateAndTriggerStoryBeats(StoryBeatTriggerType.OnPackDefeated, targetEnemy.PackId);
                    return;
                }
            }

            ProceduralAudioEngine.Instance?.PlayHit(crit: true);
            targetEnemy.PlayHitFlash();
            _encounterGraceTimer = 2.0f;
            session.ShowToast($"AMBUSH EX! Opening EX Turn vs {targetEnemy.PackDisplayName}!");
            session.RequestBattle(targetEnemy.PackId, isAmbushEx: true);
            return;
        }

        // Ergonomic bonus: Field-striking right next to an obstacle/forage node resolves it seamlessly too!
        if (_highlightedInteractable is not null &&
            _highlightedInteractable.IsEnabled &&
            _highlightedInteractable.Kind is InteractableKind.FieldObstacle or InteractableKind.ForageNode or InteractableKind.AspectShrine)
        {
            _highlightedInteractable.TriggerInteract();
        }
    }

    private RoamingEnemy3D? FindBestFieldStrikeTarget(Vector3 origin, Vector3 facingDir)
    {
        RoamingEnemy3D? best = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < _roamingEnemies.Count; i++)
        {
            RoamingEnemy3D enemy = _roamingEnemies[i];
            if (!GodotObject.IsInstanceValid(enemy) || !enemy.CanBeFieldStruck)
            {
                continue;
            }

            Vector3 delta = enemy.GlobalPosition - origin;
            delta.Y = 0.0f;
            float dist = delta.Length();
            float maxReach = enemy.IsBoss ? 4.4f : 3.6f;
            if (dist > maxReach)
            {
                continue;
            }

            // Generous close-range sweep plus forward cone check.
            bool inCone = dist <= 2.1f || (dist > 0.01f && (delta / dist).Dot(facingDir) >= 0.05f);
            if (!inCone)
            {
                continue;
            }

            if (dist < bestScore)
            {
                bestScore = dist;
                best = enemy;
            }
        }

        return best;
    }

    private void HandleEnemyBodyContact(RoamingEnemy3D enemy)
    {
        if (!InputActive || _encounterGraceTimer > 0.0f || !enemy.IsActiveInWorld)
        {
            return;
        }

        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        _encounterGraceTimer = 2.0f;
        ProceduralAudioEngine.Instance?.PlayHit(crit: false);
        session.ShowToast($"Encountered {enemy.PackDisplayName}!");
        session.RequestBattle(enemy.PackId, isAmbushEx: false);
    }

    private void HandleInteractPressed()
    {
        if (_highlightedInteractable is not null &&
            GodotObject.IsInstanceValid(_highlightedInteractable) &&
            _highlightedInteractable.IsEnabled)
        {
            _highlightedInteractable.TriggerInteract();
        }
    }

    private void UpdateProximityInteractable()
    {
        Vector3 playerPos = Player.GlobalPosition;
        InteractableNode3D? nearest = null;
        float nearestDistSq = float.MaxValue;

        for (int i = 0; i < _interactables.Count; i++)
        {
            InteractableNode3D node = _interactables[i];
            if (!GodotObject.IsInstanceValid(node) || !node.Visible || !node.IsEnabled)
            {
                continue;
            }

            Vector3 diff = node.GlobalPosition - playerPos;
            diff.Y = 0.0f;
            float radius = node.InteractionRadius;
            float distSq = diff.LengthSquared();
            if (distSq <= radius * radius && distSq < nearestDistSq)
            {
                nearestDistSq = distSq;
                nearest = node;
            }
        }

        if (!ReferenceEquals(_highlightedInteractable, nearest))
        {
            if (_highlightedInteractable is not null && GodotObject.IsInstanceValid(_highlightedInteractable))
            {
                _highlightedInteractable.SetHighlighted(false);
            }

            _highlightedInteractable = nearest;

            if (_highlightedInteractable is not null)
            {
                _highlightedInteractable.SetHighlighted(true);
            }
        }

        Hud.SetContextPrompt(_highlightedInteractable is not null ? _highlightedInteractable.FormatHudPrompt() : null);
    }

    // =========================================================================
    // Shared Core Gameplay Resolution Helpers (Zero-Backtrack Auto-Step!)
    // =========================================================================

    protected void ResolveFieldObstacleInteraction(string obstacleId, InteractableNode3D node)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        ObstacleResolutionResult res = session.TryResolveObstacle(obstacleId);
        if (!res.Success)
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            if (session.Db.FieldObstacles.TryGetValue(obstacleId, out FieldObstacleDefinition? def))
            {
                var missingVerbs = new List<string>();
                for (int i = 0; i < def.RequiredVerbIds.Count; i++)
                {
                    if (HuntingForagingEngine.FindHeroWithFieldVerb(session.State, session.Db, def.RequiredVerbIds[i]) is null)
                    {
                        missingVerbs.Add(def.RequiredVerbIds[i]);
                    }
                }

                if (missingVerbs.Count > 0)
                {
                    string hint = BuildWarmMissingCompanionHint(obstacleId, missingVerbs);
                    session.ShowToast(hint);
                    SpawnFloatingWorldPopup(
                        node.GlobalPosition + new Vector3(0.0f, 2.0f, 0.0f),
                        "Needs an ally's skill...",
                        UiThemeFactory.AntiqueGoldBright);
                    return;
                }
            }

            session.ShowToast(res.Error ?? $"Cannot clear {obstacleId}.");
            return;
        }

        if (res.AlreadyCleared)
        {
            session.ShowToast($"{node.DisplayTitle} is already cleared.");
            return;
        }

        string leadHeroId = res.ParticipatingHeroIds.Count > 0 ? res.ParticipatingHeroIds[0] : session.ActiveFieldLeader.HeroId;
        Player.PlayCompanionAutoStep(leadHeroId);
        Camera.AddImpactShake(0.35f);
        ProceduralAudioEngine.Instance?.PlayUiConfirm();
        ProceduralAudioEngine.Instance?.PlayComboChime(2);

        string heroNames = string.Join(" & ", res.ParticipatingHeroIds.Select(FormatHeroShortName));
        string rewardText = res.RewardItemIds.Count > 0
            ? $" Found: {string.Join(", ", res.RewardItemIds.Distinct().Select(id => $"{FormatItemDisplayName(id)} ×{res.RewardItemIds.Count(x => x == id)}"))}"
            : string.Empty;
        string tickText = res.HavenTick is not null ? " (+1 Haven Tick!)" : string.Empty;

        session.ShowToast($"{heroNames} cleared {node.DisplayTitle}!{rewardText}{tickText}");
        SpawnFloatingWorldPopup(
            node.GlobalPosition + new Vector3(0.0f, 2.0f, 0.0f),
            $"{heroNames} Cleared!{(res.HavenTick is not null ? "\n+1 Haven Tick" : "")}",
            UiThemeFactory.AntiqueGoldBright);

        RefreshWorldState();
        session.EvaluateAndTriggerStoryBeats(StoryBeatTriggerType.OnObstacleCleared, obstacleId);
    }

    protected void ResolveForageInteraction(string forageId, InteractableNode3D node)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        ForageGatherResult res = session.GatherForageNode(forageId);
        if (!res.Success)
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            if (!session.State.WorldSlice.LootedForageNodeIds.Contains(forageId) &&
                session.Db.ForageNodes.TryGetValue(forageId, out ForageNodeDefinition? forageDef) &&
                !string.IsNullOrWhiteSpace(forageDef.RequiredVerbId) &&
                HuntingForagingEngine.FindHeroWithFieldVerb(session.State, session.Db, forageDef.RequiredVerbId) is null)
            {
                string hint = BuildWarmMissingCompanionHint(forageId, [forageDef.RequiredVerbId]);
                session.ShowToast(hint);
                SpawnFloatingWorldPopup(
                    node.GlobalPosition + new Vector3(0.0f, 1.8f, 0.0f),
                    "Needs an ally's skill...",
                    UiThemeFactory.AntiqueGoldBright);
                return;
            }

            session.ShowToast(res.Error ?? "Already gathered (refreshes at Camp or zone re-entry).");
            return;
        }

        Player.PlayCompanionAutoStep(res.ExecutingHeroId);
        ProceduralAudioEngine.Instance?.PlayUiConfirm();

        string heroName = FormatHeroShortName(res.ExecutingHeroId ?? session.ActiveFieldLeader.HeroId);
        string itemName = FormatItemDisplayName(res.ReagentId);
        session.ShowToast($"{heroName} gathered {itemName} ×{res.QuantityGained}!");
        SpawnFloatingWorldPopup(
            node.GlobalPosition + new Vector3(0.0f, 1.8f, 0.0f),
            $"+{res.QuantityGained} {itemName}",
            new Color("#82F08C"));

        RefreshWorldState();
    }

    protected void ResolveAspectShrineInteraction(string shrineId, InteractableNode3D node)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        AspectShrineResult res = session.TryUnlockAspectShrine(shrineId);
        if (!res.Success)
        {
            ProceduralAudioEngine.Instance?.PlayUiCancel();
            session.ShowToast(res.Error ?? "Could not awaken shrine.");
            return;
        }

        if (res.AlreadyLooted)
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            session.ShowToast("Monolith of Anchor & Stone already awakened (Stone Affinity & Anchor Catalyst unlocked!).");
            return;
        }

        Player.PlayCompanionAutoStep(res.ExecutingHeroId ?? "hero_kael", "Resonance Cut");
        Camera.AddImpactShake(0.50f);
        ProceduralAudioEngine.Instance?.PlayDragonTransform();

        string aspectNames = res.NewlyUnlockedAspectIds.Count > 0
            ? string.Join(" & ", res.NewlyUnlockedAspectIds.Select(FormatAspectDisplayName))
            : "Stone Affinity & Anchor Catalyst";
        session.ShowToast($"★ Hidden Aspect Shrine Awakened! Unlocked {aspectNames} (+1 Haven Tick)!");
        SpawnFloatingWorldPopup(
            node.GlobalPosition + new Vector3(0.0f, 2.6f, 0.0f),
            $"★ UNLOCKED:\n{aspectNames}!",
            UiThemeFactory.DraconicAzure);

        RefreshWorldState();
        session.EvaluateAndTriggerStoryBeats(StoryBeatTriggerType.OnShrineLooted, shrineId);
    }

    protected void InteractWithMentor(string mentorId)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        if (!session.HasFeature(CanonicalFeatureFlags.MentorsCodex))
        {
            ProceduralAudioEngine.Instance?.PlayUiMove();
            session.ShowToast(BuildEarlyMentorGreeting(mentorId));
            return;
        }

        bool newlyUnlocked = MentorEngine.UnlockMentor(session.State, session.Db, mentorId);
        if (newlyUnlocked)
        {
            session.NotifyStateChanged();
            string mName = session.Db.Mentors.TryGetValue(mentorId, out MentorDefinition? m) ? m.Name : mentorId;
            session.ShowToast($"★ Mentor Unlocked: {mName}! Inspect feats & 10-level growth previews.");
            ProceduralAudioEngine.Instance?.PlayComboChime(4);
        }
        else
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
        }

        session.RequestOverlay("codex_mentor", mentorId);
    }

    protected static string BuildEarlyMentorGreeting(string mentorId) => mentorId switch
    {
        "mentor_osric" => "Old Osric Fin: \"Easy there, lad — the river fish are biting and I'm still sketching field notes. Gather a fuller crew on the trail and swing back for apprenticeship!\"",
        "mentor_vess" => "Vessira the Coiled: \"Studying the Reliquary spirals already? Rally a proper warband along the western road first, then return when you're ready for real drills.\"",
        "mentor_halda" => "Halda Stone-Beam: \"Hearthward's stonework comes first, Dragon-Kin! Meet Brenna on the western road and I'll gladly take your band as apprentices.\"",
        _ => "Kael: \"They look like a seasoned mentor — let's gather more companions along the valley trail before asking to apprentice.\""
    };

    protected bool PartyHasAllVerbs(IReadOnlyList<string> verbIds)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return false;
        }

        for (int i = 0; i < verbIds.Count; i++)
        {
            if (HuntingForagingEngine.FindHeroWithFieldVerb(session.State, session.Db, verbIds[i]) is null)
            {
                return false;
            }
        }

        return true;
    }

    protected string BuildObstaclePromptHint(FieldObstacleDefinition? def)
    {
        if (def is null || def.RequiredVerbIds.Count == 0)
        {
            return string.Empty;
        }

        return PartyHasAllVerbs(def.RequiredVerbIds)
            ? FormatVerbHintForVerbs(def.RequiredVerbIds)
            : "Inspect — Needs an ally's field skill";
    }

    protected string BuildForagePromptHint(ForageNodeDefinition? def)
    {
        if (def is null || string.IsNullOrWhiteSpace(def.RequiredVerbId))
        {
            return string.Empty;
        }

        string[] verbs = [def.RequiredVerbId];
        return PartyHasAllVerbs(verbs)
            ? FormatVerbHintForVerbs(verbs)
            : "Inspect — Needs an ally's field skill";
    }

    protected static string BuildWarmMissingCompanionHint(string targetId, IReadOnlyList<string> missingVerbIds)
    {
        switch (targetId)
        {
            case "obs_valley_locked_cache":
                return "Kael: \"That weathered lock needs quick paws and a sharp pick — Torin's just up the ridge with his Pick Lock.\"";
            case "obs_valley_cliff_chasm":
                return "Kael: \"Too wide to leap alone. Someone who rides the wind with Updraft Glide could carry us across this chasm.\"";
            case "obs_valley_cracked_boulder":
                return "Kael: \"Collapsed limestone — my saber won't budge it. We'll need Brenna's Heavy Push from the western road.\"";
            case "obs_valley_distant_winch":
                return "Kael: \"The brass drawbridge latch is clean across the river. A sharpshooter with a carbine and Trick Shot could ping it from here.\"";
            case "obs_valley_sunken_pool":
                return "Kael: \"Something glints deep beneath the cascade... we'll need Nyssa's Aquatic Dive to reach the basin floor.\"";
            case "obs_ruins_conduit_relay":
                return "Kael: \"The high prism relay is out of saber reach — Juno's carbine Trick Shot could trigger it from here.\"";
            case "obs_ruins_flooded_sluice":
                if (missingVerbIds.Count >= 2)
                {
                    return "Kael: \"This flooded bulkhead needs Nyssa's Aquatic Dive to vent the submerged valve and Brenna's Heavy Push to force the steel.\"";
                }

                break;
            case "forage_sun_hare":
                return "Kael: \"Too quick on foot! Juno's Trick Shot with her carbine could tag that darting Sun-Hare cleanly.\"";
            case "forage_truffle_patch":
                return "Kael: \"Ember-pepper roots are buried beneath the moss — Torin's Track Scent would sniff them right out.\"";
            case "forage_orchard_tree":
                return "Kael: \"Those ripe orchard berries are way up in the branches — Brenna's Heavy Push could shake them loose.\"";
            case "forage_dew_spring":
                return "Kael: \"Fresh sunleaf fronds grow beneath the waterline — Nyssa's Aquatic Dive could harvest them cleanly.\"";
        }

        string firstVerb = missingVerbIds.Count > 0 ? missingVerbIds[0] : string.Empty;
        return firstVerb switch
        {
            "verb_blade_slash" => "Kael: \"I can carve straight through this with my Dracokith Saber — Blade Slash will clear the way.\"",
            "verb_pick_lock" => "Kael: \"Tricky tracks and a stubborn latch — Torin's Pick Lock and Track Scent would make short work of this.\"",
            "verb_updraft_glide" => "Kael: \"The updrafts here are fierce. Lyra's Updraft Glide could carry us right across.\"",
            "verb_heavy_push" => "Kael: \"Way too heavy to budge alone. Brenna's Heavy Push could move or smash right through this.\"",
            "verb_trick_shot" => "Kael: \"Just out of reach! Juno's Copper-Coil Carbine and Trick Shot could tag that mark cleanly.\"",
            "verb_aquatic_dive" => "Kael: \"Something shimmers beneath the waterline — Nyssa's Aquatic Dive could reach what's hidden below.\"",
            _ => "Kael: \"I can't handle this alone yet — one of our future companions will have the right field skill for it.\""
        };
    }

    protected string FormatVerbHintForVerbs(IReadOnlyList<string> verbIds)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized || verbIds.Count == 0)
        {
            return string.Empty;
        }

        var parts = new List<string>(verbIds.Count);
        for (int i = 0; i < verbIds.Count; i++)
        {
            string? heroId = HuntingForagingEngine.FindHeroWithFieldVerb(session.State, session.Db, verbIds[i]);
            if (heroId is not null && session.Db.Heroes.TryGetValue(heroId, out HeroDefinition? def))
            {
                string first = def.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? def.Name;
                string verb = PlayerPartyController3D.FormatShortVerbName(def.FieldVerbName);
                parts.Add($"{first} ({verb})");
            }
        }

        return string.Join(" + ", parts);
    }

    protected string FormatHeroShortName(string heroId)
    {
        GameSession? session = GameSession.Instance;
        if (session is { IsInitialized: true } && session.Db.Heroes.TryGetValue(heroId, out HeroDefinition? def))
        {
            return def.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? def.Name;
        }

        return heroId;
    }

    protected string FormatItemDisplayName(string itemId)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return itemId;
        }

        if (session.Db.Reagents.TryGetValue(itemId, out ReagentDefinition? r)) return r.Name;
        if (session.Db.Consumables.TryGetValue(itemId, out ConsumableDefinition? c)) return c.Name;
        if (session.Db.Equipment.TryGetValue(itemId, out EquipmentDefinition? e)) return e.Name;
        if (session.Db.FishingLures.TryGetValue(itemId, out FishingLureDefinition? l)) return l.Name;
        if (session.Db.FishingRods.TryGetValue(itemId, out FishingRodDefinition? rod)) return rod.Name;
        if (session.Db.FishSpecies.TryGetValue(itemId, out FishSpeciesDefinition? f)) return f.Name;
        return itemId;
    }

    protected string FormatAspectDisplayName(string aspectId)
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return aspectId;
        }

        if (session.Db.Affinities.TryGetValue(aspectId, out AffinityDefinition? a)) return a.Name;
        if (session.Db.Catalysts.TryGetValue(aspectId, out CatalystDefinition? c)) return c.Name;
        if (session.Db.Chassis.TryGetValue(aspectId, out ChassisDefinition? ch)) return ch.Name;
        return aspectId;
    }

    protected void SpawnFloatingWorldPopup(Vector3 worldPos, string text, Color color)
    {
        var label = new Label3D
        {
            Name = "FloatingWorldPopup",
            Text = text,
            Position = worldPos,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 30,
            OutlineSize = 10,
            PixelSize = 0.0095f,
            Modulate = color,
            OutlineModulate = new Color("#0E1118"),
            NoDepthTest = true
        };
        AddChild(label);
        _activePopups.Add(new FloatingPopup3D
        {
            Label = label,
            TimeRemaining = 1.45f
        });
    }

    private void UpdateFloatingPopups(float dt)
    {
        for (int i = _activePopups.Count - 1; i >= 0; i--)
        {
            FloatingPopup3D popup = _activePopups[i];
            if (!GodotObject.IsInstanceValid(popup.Label))
            {
                _activePopups.RemoveAt(i);
                continue;
            }

            popup.TimeRemaining -= dt;
            popup.Label.Position += new Vector3(0.0f, dt * 1.15f, 0.0f);
            float alpha = Math.Clamp(popup.TimeRemaining / 0.45f, 0.0f, 1.0f);
            Color cur = popup.Label.Modulate;
            popup.Label.Modulate = new Color(cur.R, cur.G, cur.B, alpha);

            if (popup.TimeRemaining <= 0.0f)
            {
                popup.Label.QueueFree();
                _activePopups.RemoveAt(i);
            }
        }
    }

    // =========================================================================
    // Entity Registration & Stylized 2.5D Diorama Builder Helpers
    // =========================================================================

    protected RoamingEnemy3D AddRoamingPack(
        string packId,
        Vector3 homePosition,
        Vector3[]? patrolOffsets = null,
        string? requiredObstacleId = null,
        string? despawnWhenBeatCompletedId = null,
        bool storyCampaignOnly = false,
        float? aggroRadiusOverride = null)
    {
        var enemy = new RoamingEnemy3D();
        EnemiesRoot.AddChild(enemy);
        enemy.Configure(
            packId,
            homePosition,
            patrolOffsets,
            requiredObstacleId,
            despawnWhenBeatCompletedId,
            storyCampaignOnly,
            aggroRadiusOverride);
        _roamingEnemies.Add(enemy);
        return enemy;
    }

    protected StoryTriggerArea3D AddStoryTrigger(
        string beatId,
        StoryBeatTriggerType triggerType,
        string triggerTargetId,
        Vector3 position,
        float triggerRadius = 2.4f)
    {
        var trigger = new StoryTriggerArea3D();
        StoryTriggersRoot.AddChild(trigger);
        trigger.Configure(beatId, triggerType, triggerTargetId, position, triggerRadius);
        _storyTriggers.Add(trigger);
        return trigger;
    }

    protected InteractableNode3D AddInteractable(
        string id,
        InteractableKind kind,
        Vector3 position,
        string displayTitle,
        string actionLabel,
        string? spriteKey,
        Color accentColor,
        Action<InteractableNode3D> onInteract,
        string heroVerbHint = "",
        string? requiredVerbId = null,
        float radius = 3.2f,
        Vector2? billboardSize = null,
        bool showBillboard = true)
    {
        var node = new InteractableNode3D
        {
            Position = position,
            OnInteract = onInteract
        };
        InteractablesRoot.AddChild(node);
        node.Configure(
            id,
            kind,
            displayTitle,
            actionLabel,
            spriteKey,
            accentColor,
            heroVerbHint,
            requiredVerbId,
            radius,
            billboardSize,
            showBillboard);
        _interactables.Add(node);
        return node;
    }

    protected void SetupZoneLighting(
        Color skyTop,
        Color skyHorizon,
        Color groundHorizon,
        Color ambientColor,
        float ambientEnergy,
        Color sunColor,
        float sunEnergy,
        Vector3 sunRotationDeg,
        bool fogEnabled,
        Color fogColor,
        float fogDensity)
    {
        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = skyTop,
            SkyHorizonColor = skyHorizon,
            GroundBottomColor = groundHorizon.Darkened(0.35f),
            GroundHorizonColor = groundHorizon
        };

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat },
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = ambientColor,
            AmbientLightEnergy = ambientEnergy,
            FogEnabled = fogEnabled,
            FogLightColor = fogColor,
            FogDensity = fogDensity
        };

        var worldEnv = new WorldEnvironment
        {
            Name = "WorldEnvironment",
            Environment = env
        };
        GeometryRoot.AddChild(worldEnv);

        var sun = new DirectionalLight3D
        {
            Name = "SunLight",
            LightColor = sunColor,
            LightEnergy = sunEnergy,
            ShadowEnabled = false,
            RotationDegrees = sunRotationDeg
        };
        GeometryRoot.AddChild(sun);
    }

    protected StaticBody3D CreateSolidBox(
        Node3D parent,
        string name,
        Vector3 centerPosition,
        Vector3 size,
        Color color,
        bool withCollision = true,
        float roughness = 0.88f,
        float metallic = 0.0f,
        Color? emission = null,
        float emissionEnergy = 0.0f,
        float yawDegrees = 0.0f)
    {
        var body = new StaticBody3D
        {
            Name = name,
            Position = centerPosition,
            RotationDegrees = new Vector3(0.0f, yawDegrees, 0.0f)
        };
        parent.AddChild(body);

        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = roughness,
            Metallic = metallic
        };

        if (emission.HasValue && emissionEnergy > 0.0f)
        {
            mat.EmissionEnabled = true;
            mat.Emission = emission.Value;
            mat.EmissionEnergyMultiplier = emissionEnergy;
        }

        var mesh = new MeshInstance3D
        {
            Name = "Mesh",
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = mat
        };
        body.AddChild(mesh);

        if (withCollision)
        {
            var col = new CollisionShape3D
            {
                Name = "Collision",
                Shape = new BoxShape3D { Size = size }
            };
            body.AddChild(col);
        }

        return body;
    }

    /// <summary>
    /// Creates a foreground wall or pillar using <c>wall_dither_cutout.gdshader</c> and registers its
    /// material with <see cref="IsometricCamera3D"/> so the party is never occluded behind walls!
    /// </summary>
    protected StaticBody3D CreateDitherCutoutWall(
        Node3D parent,
        string name,
        Vector3 centerPosition,
        Vector3 size,
        Color albedoColor,
        float cutoutRadius = 3.2f,
        float roughness = 0.84f,
        bool withCollision = true,
        float yawDegrees = 0.0f)
    {
        var body = new StaticBody3D
        {
            Name = name,
            Position = centerPosition,
            RotationDegrees = new Vector3(0.0f, yawDegrees, 0.0f)
        };
        parent.AddChild(body);

        ShaderMaterial wallMat = ProceduralSpriteFactory.CreateWallDitherMaterial(albedoColor, cutoutRadius, roughness);
        Camera.RegisterDitherWallMaterial(wallMat);

        var mesh = new MeshInstance3D
        {
            Name = "DitherWallMesh",
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = wallMat
        };
        body.AddChild(mesh);

        if (withCollision)
        {
            var col = new CollisionShape3D
            {
                Name = "Collision",
                Shape = new BoxShape3D { Size = size }
            };
            body.AddChild(col);
        }

        return body;
    }

    protected MeshInstance3D CreateDecorativeSlab(
        Node3D parent,
        string name,
        Vector3 centerPosition,
        Vector3 size,
        Color color,
        float roughness = 0.90f,
        Color? emission = null,
        float emissionEnergy = 0.0f,
        float yawDegrees = 0.0f)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = roughness
        };

        if (emission.HasValue && emissionEnergy > 0.0f)
        {
            mat.EmissionEnabled = true;
            mat.Emission = emission.Value;
            mat.EmissionEnergyMultiplier = emissionEnergy;
        }

        var mesh = new MeshInstance3D
        {
            Name = name,
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = mat,
            Position = centerPosition,
            RotationDegrees = new Vector3(0.0f, yawDegrees, 0.0f)
        };
        parent.AddChild(mesh);
        return mesh;
    }

    protected MeshInstance3D CreateWaterSurface(
        Node3D parent,
        string name,
        Vector3 centerPosition,
        Vector2 size,
        Color waterColor)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(waterColor, 0.86f),
            Roughness = 0.18f,
            Metallic = 0.12f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = waterColor.Lightened(0.18f),
            EmissionEnergyMultiplier = 0.22f
        };

        var mesh = new MeshInstance3D
        {
            Name = name,
            Mesh = new BoxMesh { Size = new Vector3(size.X, 0.12f, size.Y) },
            MaterialOverride = mat,
            Position = centerPosition
        };
        parent.AddChild(mesh);
        return mesh;
    }

    protected Node3D CreateStylizedTree(
        Node3D parent,
        string name,
        Vector3 groundPos,
        Color trunkColor,
        Color foliageColor,
        float scale = 1.0f,
        bool ditherFoliage = false)
    {
        var tree = new Node3D
        {
            Name = name,
            Position = groundPos
        };
        parent.AddChild(tree);

        var trunkMat = new StandardMaterial3D { AlbedoColor = trunkColor, Roughness = 0.92f };
        var trunk = new MeshInstance3D
        {
            Mesh = new CylinderMesh
            {
                TopRadius = 0.22f * scale,
                BottomRadius = 0.34f * scale,
                Height = 2.0f * scale,
                RadialSegments = 8
            },
            MaterialOverride = trunkMat,
            Position = new Vector3(0.0f, 1.0f * scale, 0.0f)
        };
        tree.AddChild(trunk);

        Material crownMat;
        if (ditherFoliage)
        {
            ShaderMaterial dither = ProceduralSpriteFactory.CreateWallDitherMaterial(foliageColor, cutoutRadius: 2.8f, roughness: 0.85f);
            Camera.RegisterDitherWallMaterial(dither);
            crownMat = dither;
        }
        else
        {
            crownMat = new StandardMaterial3D { AlbedoColor = foliageColor, Roughness = 0.86f };
        }

        var lowerCrown = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1.35f * scale, Height = 2.1f * scale, RadialSegments = 10, Rings = 6 },
            MaterialOverride = crownMat,
            Position = new Vector3(0.0f, 2.55f * scale, 0.0f)
        };
        tree.AddChild(lowerCrown);

        var upperCrown = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.95f * scale, Height = 1.5f * scale, RadialSegments = 10, Rings = 6 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = foliageColor.Lightened(0.14f), Roughness = 0.84f },
            Position = new Vector3(0.25f * scale, 3.45f * scale, -0.15f * scale)
        };
        tree.AddChild(upperCrown);

        return tree;
    }

    protected OmniLight3D CreateWarmLight(Node3D parent, string name, Vector3 pos, Color color, float energy, float range)
    {
        var light = new OmniLight3D
        {
            Name = name,
            Position = pos,
            LightColor = color,
            LightEnergy = energy,
            OmniRange = range,
            ShadowEnabled = false
        };
        parent.AddChild(light);
        return light;
    }
}
