using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.Rng;
using Dracokith.Core.World;
using Godot;

namespace Dracokith.App;

/// <summary>
/// Autoload singleton (<c>/root/GameSession</c>) bridging Godot 4.8 scenes and UIs to pure-C#
/// <c>Dracokith.Core</c> simulation engines, live <c>data/*.json</c> balance tables, deterministic RNG,
/// disk snapshot persistence, and F1 playtest debug actions.
/// </summary>
public partial class GameSession : Node
{
    /// <summary>
    /// Canonical Godot <see cref="InputMap"/> action names configured in <c>project.godot</c>.
    /// </summary>
    public static class InputActions
    {
        public const string MoveUp = "move_up";
        public const string MoveDown = "move_down";
        public const string MoveLeft = "move_left";
        public const string MoveRight = "move_right";
        public const string Interact = "interact";
        public const string FieldAction = "field_action";
        public const string Cancel = "cancel";
        public const string CycleLeaderPrev = "cycle_leader_prev";
        public const string CycleLeaderNext = "cycle_leader_next";
        public const string Sprint = "sprint";
        public const string OpenCampMenu = "open_camp_menu";
        public const string OpenCodexMenu = "open_codex_menu";
        public const string ToggleSpeed = "toggle_speed";
        public const string TogglePlaytestDebug = "toggle_playtest_debug";
    }

    private sealed class SessionRngAdapter : IDeterministicRng
    {
        private readonly GameSession _owner;

        public SessionRngAdapter(GameSession owner)
        {
            _owner = owner;
        }

        public double NextDouble()
        {
            if (_owner.State.UseNeutralRng)
            {
                return _owner.NeutralRng.NextDouble();
            }

            double value = _owner.Rng.NextDouble();
            _owner.State.RngState = _owner.Rng.State;
            return value;
        }

        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (_owner.State.UseNeutralRng)
            {
                return _owner.NeutralRng.NextInt(minInclusive, maxExclusive);
            }

            int value = _owner.Rng.NextInt(minInclusive, maxExclusive);
            _owner.State.RngState = _owner.Rng.State;
            return value;
        }
    }

    public const string SnapshotDirectoryResPath = "user://playtest_snapshots";

    /// <summary>
    /// Active autoload singleton instance (assigned in <see cref="_EnterTree"/>).
    /// </summary>
    public static GameSession Instance { get; private set; } = null!;

    private SessionRngAdapter _rngAdapter = null!;
    private bool _debugChordLatched;

    [Signal]
    public delegate void StateChangedEventHandler();

    [Signal]
    public delegate void ZoneTransitionRequestedEventHandler(string zoneId, string spawnPoint);

    [Signal]
    public delegate void BattleRequestedEventHandler(string encounterPackId, bool isAmbushEx, string practiceGolemMode);

    [Signal]
    public delegate void BattleEndedEventHandler(string outcome);

    [Signal]
    public delegate void OverlayRequestedEventHandler(string overlayId, string contextId);

    [Signal]
    public delegate void ToastMessageEventHandler(string text);

    [Signal]
    public delegate void DatabaseReloadedEventHandler(bool ok, string message);

    [Signal]
    public delegate void StoryBeatRequestedEventHandler(string beatId);

    [Signal]
    public delegate void StoryBeatCompletedEventHandler(string beatId);

    [Signal]
    public delegate void CompanionRecruitedEventHandler(string heroId, int assignedSlotIndex, bool assignedToBackRow);

    [Signal]
    public delegate void ObjectiveChangedEventHandler(int stageIndex, string nextBeatId, string objectiveText);

    [Signal]
    public delegate void SessionResetEventHandler();

    public BalanceDatabase Db { get; private set; } = null!;

    public GameState State { get; private set; } = null!;

    public SplitMix64Rng Rng { get; private set; } = new(SplitMix64Rng.DefaultSeed);

    public NeutralDeterministicRng NeutralRng { get; } = new(0.5);

    public IDeterministicRng ActiveRng => _rngAdapter;

    public CombatEngine Combat { get; private set; } = null!;

    public CombatState? ActiveCombat { get; set; }

    public string LastBattleEncounterPackId { get; private set; } = string.Empty;

    public Func<string, bool>? IsStoryBeatInFlightCheck { get; set; }

    public bool IsStoryBeatInFlight(string beatId) =>
        !string.IsNullOrWhiteSpace(beatId) && (IsStoryBeatInFlightCheck?.Invoke(beatId) ?? false);

    public PlaytestDebugService DebugService { get; private set; } = null!;

    public string DataDirectoryPath { get; private set; } = string.Empty;

    public bool IsInitialized { get; private set; }

    public string LastLoadError { get; private set; } = string.Empty;

    public int CombatSpeedMultiplier => State?.WorldSlice.CombatSpeedMultiplier ?? 1;

    public HeroRuntimeState ActiveFieldLeader
    {
        get
        {
            int count = State.Party.Heroes.Count;
            if (count == 0)
            {
                throw new InvalidOperationException("Party has no heroes initialized.");
            }

            int idx = Math.Clamp(State.ActiveFieldLeaderIndex, 0, count - 1);
            return State.Party.Heroes[idx];
        }
    }

    public HeroDefinition ActiveFieldLeaderDefinition => Db.Heroes[ActiveFieldLeader.HeroId];

    public override void _EnterTree()
    {
        Instance = this;
        _rngAdapter = new SessionRngAdapter(this);
        InitializeSession();
    }

    public override void _Ready()
    {
        if (!IsInitialized)
        {
            InitializeSession();
        }
    }

    public override void _ExitTree()
    {
        if (ReferenceEquals(Instance, this))
        {
            IsStoryBeatInFlightCheck = null;
            ProceduralSpriteFactory.ClearCache();
            UiThemeFactory.ClearCache();
            Instance = null!;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }

    public override void _Process(double delta)
    {
        if (IsInitialized && State is not null)
        {
            State.PlayTimeSeconds += delta;
        }
    }

    public override void _Input(InputEvent @event)
    {
        // Support Joypad L3+R3 (and Select+R3 per Slice Spec §5) chord to toggle the F1 Playtest Overlay.
        if (@event is InputEventJoypadButton joyBtn)
        {
            int device = joyBtn.Device;
            bool l3 = Input.IsJoyButtonPressed(device, JoyButton.LeftStick);
            bool r3 = Input.IsJoyButtonPressed(device, JoyButton.RightStick);
            bool select = Input.IsJoyButtonPressed(device, JoyButton.Back);
            bool chordActive = (l3 && r3) || (select && r3);

            if (chordActive && !_debugChordLatched)
            {
                _debugChordLatched = true;
                Input.ParseInputEvent(new InputEventAction
                {
                    Action = InputActions.TogglePlaytestDebug,
                    Pressed = true,
                    Strength = 1.0f
                });
            }
            else if (!chordActive)
            {
                _debugChordLatched = false;
            }
        }
    }

    private void InitializeSession()
    {
        if (IsInitialized)
        {
            return;
        }

        try
        {
            DataDirectoryPath = ResolveDataDirectory();
            Db = BalanceDataLoader.LoadFromDirectory(DataDirectoryPath);
            DebugService = new PlaytestDebugService(Db);
            State = GameState.CreateStoryCampaignStart(Db, DifficultyPreset.Normal, SplitMix64Rng.DefaultSeed, isNgPlus: false);
            Rng = new SplitMix64Rng(State.RngState);
            Combat = new CombatEngine(Db, _rngAdapter);
            ActiveCombat = null;
            LastBattleEncounterPackId = string.Empty;
            LastLoadError = string.Empty;
            IsInitialized = true;

            GD.Print(
                $"[GameSession] Loaded live Dracokith balance database from '{DataDirectoryPath}': " +
                $"{Db.Heroes.Count} heroes, {Db.Skills.Count} skills, {Db.Chassis.Count} chassis/{Db.Affinities.Count} affinities/{Db.Catalysts.Count} catalysts, " +
                $"{Db.Enemies.Count} enemies, {Db.EncounterPacks.Count} packs, {Db.Mentors.Count} mentors, " +
                $"{Db.HavenPlots.Count} haven plots, {Db.FishSpecies.Count} fish, {Db.Zones.Count} zones, {Db.StoryBeats.Count} story beats.");
        }
        catch (Exception ex)
        {
            LastLoadError = ex.Message;
            IsInitialized = false;
            GD.PushError($"[GameSession] Failed to initialize balance database: {ex.Message}");
        }
    }

    /// <summary>
    /// Resolves the live <c>data/</c> directory relative to <c>res://../data</c>, falling back to
    /// <c>res://data</c> and exported executable paths.
    /// </summary>
    public static string ResolveDataDirectory()
    {
        string[] candidates =
        [
            System.IO.Path.GetFullPath(ProjectSettings.GlobalizePath("res://../data")),
            System.IO.Path.GetFullPath(ProjectSettings.GlobalizePath("res://data")),
            System.IO.Path.GetFullPath(System.IO.Path.Combine(OS.GetExecutablePath().GetBaseDir(), "data")),
            System.IO.Path.GetFullPath(System.IO.Path.Combine(OS.GetExecutablePath().GetBaseDir(), "..", "data"))
        ];

        for (int i = 0; i < candidates.Length; i++)
        {
            string candidate = candidates[i];
            if (System.IO.Directory.Exists(candidate) &&
                System.IO.File.Exists(System.IO.Path.Combine(candidate, BalanceDataLoader.HeroesFileName)))
            {
                return candidate;
            }
        }

        // Walk upward from AppContext.BaseDirectory as a final safety fallback.
        string? dir = AppContext.BaseDirectory;
        for (int depth = 0; depth < 6 && !string.IsNullOrWhiteSpace(dir); depth++)
        {
            string probe = System.IO.Path.Combine(dir, "data");
            if (System.IO.Directory.Exists(probe) &&
                System.IO.File.Exists(System.IO.Path.Combine(probe, BalanceDataLoader.HeroesFileName)))
            {
                return System.IO.Path.GetFullPath(probe);
            }

            dir = System.IO.Directory.GetParent(dir)?.FullName;
        }

        return candidates[0];
    }

    // =========================================================================
    // Signal Emitters & High-Level Navigation Requests
    // =========================================================================

    public void NotifyStateChanged()
    {
        EmitSignal(SignalName.StateChanged);
    }

    public void RequestZoneTransition(string zoneId, string spawnPoint = "")
    {
        EmitSignal(SignalName.ZoneTransitionRequested, zoneId, spawnPoint ?? string.Empty);
    }

    public void RequestBattle(string encounterPackId, bool isAmbushEx = false, string practiceGolemMode = "")
    {
        EmitSignal(SignalName.BattleRequested, encounterPackId, isAmbushEx, practiceGolemMode ?? string.Empty);
    }

    public void NotifyBattleEnded(CombatOutcome outcome)
    {
        string canonical = outcome switch
        {
            CombatOutcome.Victory => "victory",
            CombatOutcome.Defeat => "defeat",
            CombatOutcome.IronboundCollapse => "ironbound_collapse",
            CombatOutcome.Fled => "fled",
            _ => "ongoing"
        };
        NotifyBattleEnded(canonical);
    }

    public void NotifyBattleEnded(string outcome)
    {
        ActiveCombat = null;
        if (State is not null)
        {
            State.RngState = Rng.State;
        }

        EmitSignal(SignalName.BattleEnded, outcome ?? string.Empty);
        EmitSignal(SignalName.StateChanged);
    }

    public void RequestOverlay(string overlayId, string contextId = "")
    {
        EmitSignal(SignalName.OverlayRequested, overlayId, contextId ?? string.Empty);
    }

    public void ShowToast(string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            EmitSignal(SignalName.ToastMessage, text);
        }
    }

    // =========================================================================
    // New Game, Live Balance Hot-Reload & Disk Snapshot Save/Load
    // =========================================================================

    public void StartNewGame(
        DifficultyPreset difficulty = DifficultyPreset.Normal,
        bool ngPlus = false,
        ulong rngSeed = SplitMix64Rng.DefaultSeed,
        GameStartMode startMode = GameStartMode.StoryCampaign)
    {
        State = startMode == GameStartMode.VerticalSliceSandbox
            ? GameState.CreateVerticalSliceDefault(Db, difficulty, rngSeed, ngPlus)
            : GameState.CreateStoryCampaignStart(Db, difficulty, rngSeed, ngPlus);
        Rng = new SplitMix64Rng(State.RngState);
        Combat = new CombatEngine(Db, _rngAdapter);
        ActiveCombat = null;
        LastBattleEncounterPackId = string.Empty;

        EmitSignal(SignalName.SessionReset);
        EmitSignal(SignalName.StateChanged);
        EmitObjectiveChanged();

        string toast = startMode == GameStartMode.VerticalSliceSandbox
            ? (ngPlus
                ? $"Full-Roster Sandbox NG+ started ({difficulty})."
                : $"Full-Roster Sandbox started ({difficulty}).")
            : (ngPlus
                ? $"New Game+ Adventure started ({difficulty})."
                : $"New Adventure started ({difficulty}).");
        ShowToast(toast);
    }

    public void StartNewGamePlusFromCurrent()
    {
        State = MicroContinentEngine.StartNewGamePlus(State, Db);
        Rng = new SplitMix64Rng(State.RngState);
        Combat = new CombatEngine(Db, _rngAdapter);
        ActiveCombat = null;
        LastBattleEncounterPackId = string.Empty;

        EmitSignal(SignalName.SessionReset);
        EmitSignal(SignalName.StateChanged);
        EmitObjectiveChanged();
        RequestZoneTransition(State.ActiveZoneId, "ng_plus_start");
        ShowToast("New Game+ launched! Archon Solvayne's Vault is now unsealed.");
    }

    public BalanceReloadResult HotReloadBalanceData()
    {
        BalanceReloadResult result = DebugService.HotReloadCurrentDatabase(DataDirectoryPath);
        if (result.Success && result.Database is not null)
        {
            Db = result.Database;
            Combat = new CombatEngine(Db, _rngAdapter);
            LastLoadError = string.Empty;

            string okMsg = $"Reloaded 8 data/*.json tables ({Db.Heroes.Count} heroes, {Db.Skills.Count} skills, {Db.Enemies.Count} enemies).";
            EmitSignal(SignalName.DatabaseReloaded, true, okMsg);
            EmitSignal(SignalName.StateChanged);
            ShowToast(okMsg);
            return result;
        }

        string errSummary = result.Errors.Count > 0
            ? string.Join(" | ", result.Errors.Take(3))
            : "Unknown balance data reload error.";
        LastLoadError = errSummary;

        EmitSignal(SignalName.DatabaseReloaded, false, errSummary);
        ShowToast($"Hot-reload failed (kept previous DB): {errSummary}");
        return result;
    }

    public (bool Success, string Message) SaveSnapshotToDisk(string slotName)
    {
        string safeSlot = SanitizeSlotName(slotName);
        if (string.IsNullOrEmpty(safeSlot))
        {
            return (false, "Snapshot slot name cannot be empty.");
        }

        try
        {
            State.RngState = Rng.State;
            string absDir = ProjectSettings.GlobalizePath(SnapshotDirectoryResPath);
            System.IO.Directory.CreateDirectory(absDir);

            string filePath = System.IO.Path.Combine(absDir, $"{safeSlot}.json");
            string json = State.ToJson(indented: true);
            System.IO.File.WriteAllText(filePath, json);
            DebugService.SaveNamedSnapshot(safeSlot, State);

            string msg = $"Saved snapshot '{safeSlot}' ({State.ActiveZoneId}, Strain {State.Party.DelveLingeringStrain}%).";
            ShowToast(msg);
            return (true, filePath);
        }
        catch (Exception ex)
        {
            string err = $"Failed to save snapshot '{safeSlot}': {ex.Message}";
            GD.PushError($"[GameSession] {err}");
            ShowToast(err);
            return (false, err);
        }
    }

    public (bool Success, string Message) LoadSnapshotFromDisk(string slotName)
    {
        string safeSlot = SanitizeSlotName(slotName);
        if (string.IsNullOrEmpty(safeSlot))
        {
            return (false, "Snapshot slot name cannot be empty.");
        }

        try
        {
            string absDir = ProjectSettings.GlobalizePath(SnapshotDirectoryResPath);
            string filePath = System.IO.Path.Combine(absDir, $"{safeSlot}.json");

            GameState? loaded = null;
            if (System.IO.File.Exists(filePath))
            {
                string json = System.IO.File.ReadAllText(filePath);
                loaded = PlaytestDebugService.LoadSnapshot(json);
            }
            else
            {
                loaded = DebugService.LoadNamedSnapshot(safeSlot);
            }

            if (loaded is null)
            {
                string notFound = $"Snapshot slot '{safeSlot}' was not found.";
                ShowToast(notFound);
                return (false, notFound);
            }

            State = loaded;
            Rng.RestoreState(State.RngState);
            ActiveCombat = null;
            LastBattleEncounterPackId = string.Empty;

            string okMsg = $"Loaded snapshot '{safeSlot}' ({State.ActiveZoneId}).";
            EmitSignal(SignalName.SessionReset);
            EmitSignal(SignalName.StateChanged);
            EmitObjectiveChanged();
            RequestZoneTransition(State.ActiveZoneId, "snapshot_restore");
            ShowToast(okMsg);
            return (true, okMsg);
        }
        catch (Exception ex)
        {
            string err = $"Failed to load snapshot '{safeSlot}': {ex.Message}";
            GD.PushError($"[GameSession] {err}");
            ShowToast(err);
            return (false, err);
        }
    }

    public string[] ListSnapshotSlots()
    {
        var slots = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string memSlot in DebugService.GetNamedSnapshotSlots())
        {
            slots.Add(memSlot);
        }

        string absDir = ProjectSettings.GlobalizePath(SnapshotDirectoryResPath);
        if (System.IO.Directory.Exists(absDir))
        {
            foreach (string path in System.IO.Directory.GetFiles(absDir, "*.json"))
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    slots.Add(name);
                }
            }
        }

        return slots.ToArray();
    }

    public bool DeleteSnapshotOnDisk(string slotName)
    {
        string safeSlot = SanitizeSlotName(slotName);
        if (string.IsNullOrEmpty(safeSlot))
        {
            return false;
        }

        bool deleted = DebugService.DeleteNamedSnapshot(safeSlot);
        string absDir = ProjectSettings.GlobalizePath(SnapshotDirectoryResPath);
        string filePath = System.IO.Path.Combine(absDir, $"{safeSlot}.json");
        if (System.IO.File.Exists(filePath))
        {
            System.IO.File.Delete(filePath);
            deleted = true;
        }

        return deleted;
    }

    private static string SanitizeSlotName(string slotName)
    {
        if (string.IsNullOrWhiteSpace(slotName))
        {
            return string.Empty;
        }

        char[] chars = slotName.Trim()
            .Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_')
            .ToArray();
        return new string(chars);
    }

    // =========================================================================
    // Core World, Exploration & Combat Helpers
    // =========================================================================

    public HeroRuntimeState? CycleFieldLeader(int delta = 1)
    {
        HeroRuntimeState? next = MicroContinentEngine.CycleFieldLeader(State, delta);
        if (next is not null)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return next;
    }

    public ZoneTravelResult TravelToZone(
        string zoneId,
        bool viaFastTravelMap = false,
        Vec3? arrivalPosition = null,
        string spawnPoint = "")
    {
        ZoneTravelResult result = MicroContinentEngine.TravelToZone(State, Db, zoneId, viaFastTravelMap, arrivalPosition);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
            RequestZoneTransition(result.CurrentZoneId, spawnPoint);
        }
        else if (!string.IsNullOrWhiteSpace(result.Error))
        {
            ShowToast(result.Error);
        }

        return result;
    }

    public ZoneTravelResult UseCampFastBeacon()
    {
        ZoneTravelResult result = MicroContinentEngine.UseCampFastBeacon(State, Db);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
            RequestZoneTransition(result.CurrentZoneId, "camp_beacon");
            ShowToast($"Camp Fast-Beacon -> {Db.Zones[result.CurrentZoneId].Name}");
        }
        else if (!string.IsNullOrWhiteSpace(result.Error))
        {
            ShowToast(result.Error);
        }

        return result;
    }

    public ObstacleResolutionResult TryResolveObstacle(string obstacleId)
    {
        ObstacleResolutionResult result = MicroContinentEngine.TryResolveObstacle(State, Db, obstacleId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public AspectShrineResult TryUnlockAspectShrine(string shrineId)
    {
        AspectShrineResult result = MicroContinentEngine.TryUnlockAspectShrine(State, Db, shrineId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public bool CanInstantFieldClear(string packId) =>
        MicroContinentEngine.CanInstantFieldClear(State, Db, packId);

    public InstantFieldClearResult TryInstantFieldClear(string packId)
    {
        InstantFieldClearResult result = MicroContinentEngine.TryInstantFieldClear(State, Db, packId, ActiveRng);
        if (result.Cleared)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public RestResult RestAtCamp()
    {
        RestResult result = MicroContinentEngine.RestAtCamp(State, Db);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"Campfire Grounding complete! HP/AP restored; Delve Strain purged ({result.PreviousDelveStrain}% -> 0%).");
        return result;
    }

    public RestResult RestAtInn()
    {
        RestResult result = MicroContinentEngine.RestAtInn(State, Db);
        EmitSignal(SignalName.StateChanged);
        ShowToast("Sanctuary Rest complete! Full HP/AP restored and KO Exhaustion cleared.");
        return result;
    }

    public MoralChoiceResult SelectMoralChoice(string choiceId, string optionId)
    {
        MoralChoiceResult result = MicroContinentEngine.SelectMoralChoice(State, Db, choiceId, optionId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public EndingSummary EvaluateEndingSummary() =>
        MicroContinentEngine.EvaluateEndingSummary(State, Db);

    public NgPlusVaultResult TryAccessNgPlusVault(string vaultId)
    {
        NgPlusVaultResult result = MicroContinentEngine.TryAccessNgPlusVault(State, Db, vaultId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public CombatState StartCombat(
        string encounterPackId,
        bool isAmbushEx = false,
        string? practiceGolemModeOverride = null)
    {
        CombatState combat = Combat.StartBattle(State, encounterPackId, isAmbushEx, practiceGolemModeOverride);
        ActiveCombat = combat;
        LastBattleEncounterPackId = encounterPackId ?? string.Empty;
        EmitSignal(SignalName.StateChanged);
        return combat;
    }

    public HeroCombatStatSnapshot GetHeroCombatSnapshot(string heroId)
    {
        HeroRuntimeState hero = State.Party.GetHero(heroId)
            ?? throw new KeyNotFoundException($"Hero '{heroId}' was not found in active party.");
        CombatantState? live = ActiveCombat is not null ? HeroStatCalculator.FindHeroCombatant(ActiveCombat, heroId) : null;
        return HeroStatCalculator.ComputeCombatSnapshot(Db, State, hero, ActiveCombat, live);
    }

    /// <summary>
    /// Previews any 3-Slot Aspect Loom splice (in combat or out-of-combat in the Campfire Aspect Codex).
    /// </summary>
    public AspectSplicePreview PreviewAspectSplice(
        string chassisId,
        string? affinityId = null,
        string? catalystId = null,
        string? bondPartnerHeroId = null,
        CombatState? combatOverride = null)
    {
        CombatState previewCombat = combatOverride ?? ActiveCombat ?? BuildNonMutatingPreviewCombatState();
        return AspectLoomEngine.PreviewSplice(Db, State, previewCombat, chassisId, affinityId, catalystId, bondPartnerHeroId);
    }

    private CombatState BuildNonMutatingPreviewCombatState()
    {
        int[] frontCopy = [PartyState.EmptySlot, PartyState.EmptySlot, PartyState.EmptySlot];
        int[] backCopy = [PartyState.EmptySlot, PartyState.EmptySlot, PartyState.EmptySlot];

        int frontLen = Math.Min(PartyState.SlotsPerRow, State.Party.FrontIndices.Length);
        for (int s = 0; s < frontLen; s++)
        {
            int idx = State.Party.FrontIndices[s];
            frontCopy[s] = idx >= 0 && idx < State.Party.Heroes.Count ? idx : PartyState.EmptySlot;
        }

        int backLen = Math.Min(PartyState.SlotsPerRow, State.Party.BackIndices.Length);
        for (int b = 0; b < backLen; b++)
        {
            int idx = State.Party.BackIndices[b];
            backCopy[b] = idx >= 0 && idx < State.Party.Heroes.Count ? idx : PartyState.EmptySlot;
        }

        var preview = new CombatState
        {
            EncounterPackId = "preview",
            ZoneId = State.ActiveZoneId,
            DifficultyPreset = State.DifficultyPreset,
            ActiveFormation = State.Party.ActiveFormation,
            ActiveMealId = State.Party.ActiveMealId,
            FrontIndices = frontCopy,
            BackIndices = backCopy,
            ActiveStrain = State.Party.DelveLingeringStrain,
            AllowReserveLanes = State.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes),
            AllowElementalCombos = State.Progression.HasFeature(CanonicalFeatureFlags.ElementalCombos),
            AllowKithResonance = State.Progression.HasFeature(CanonicalFeatureFlags.KithResonance)
        };

        var slotByPartyIdx = new Dictionary<int, int>();
        for (int s = 0; s < preview.FrontIndices.Length; s++)
        {
            int partyIdx = preview.FrontIndices[s];
            if (partyIdx >= 0 && partyIdx < State.Party.Heroes.Count)
            {
                slotByPartyIdx[partyIdx] = s;
            }
        }

        for (int b = 0; b < preview.BackIndices.Length; b++)
        {
            int partyIdx = preview.BackIndices[b];
            if (partyIdx >= 0 && partyIdx < State.Party.Heroes.Count)
            {
                slotByPartyIdx[partyIdx] = b + 3;
            }
        }

        for (int i = 0; i < State.Party.Heroes.Count; i++)
        {
            HeroRuntimeState hero = State.Party.Heroes[i];
            HeroDefinition def = Db.Heroes[hero.HeroId];
            int slot = slotByPartyIdx.TryGetValue(i, out int mapped) ? mapped : i;
            HeroCombatStatSnapshot snap = HeroStatCalculator.ComputeCombatSnapshot(Db, State, hero);
            preview.Heroes.Add(new CombatantState
            {
                Id = def.Id,
                DefinitionId = def.Id,
                DisplayName = def.Name,
                IsPlayer = true,
                SlotIndex = slot,
                Level = hero.Level,
                MaxHp = snap.BaseStats.Hp + snap.EquipmentBonuses.Hp,
                EffectiveMaxHp = snap.HumanEffectiveMaxHp,
                CurrentHp = Math.Max(1, hero.CurrentHp),
                MaxAp = snap.EffectiveMaxAp,
                CurrentAp = Math.Max(0, hero.CurrentAp),
                Pwr = snap.BaseStats.Pwr + snap.EquipmentBonuses.Pwr,
                Def = snap.BaseStats.Def + snap.EquipmentBonuses.Def,
                Int = snap.BaseStats.Int + snap.EquipmentBonuses.Int,
                Mdef = snap.BaseStats.Mdef + snap.EquipmentBonuses.Mdef,
                Agl = snap.BaseStats.Agl + snap.EquipmentBonuses.Agl,
                Lck = snap.BaseStats.Lck + snap.EquipmentBonuses.Lck,
                EquipmentWeight = snap.EffectiveWeight,
                BaseCounterRate = def.BaseCounterRate,
                BackRowCpRate = snap.EffectiveBackRowCpRate
            });
        }

        return preview;
    }

    // =========================================================================
    // Story Progression & Out-of-Combat Party Lineup Helpers
    // =========================================================================

    public bool HasFeature(string featureFlag) =>
        IsInitialized && State is not null && State.Progression.HasFeature(featureFlag);

    public bool IsZoneAccessible(string zoneId) =>
        IsInitialized && State is not null && Db is not null && StoryProgressionEngine.IsZoneAccessible(State, Db, zoneId);

    public StoryObjectiveSummary? GetCurrentObjective() =>
        IsInitialized && State is not null && Db is not null
            ? StoryProgressionEngine.GetCurrentObjective(State, Db)
            : null;

    public void RequestStoryBeat(string beatId)
    {
        if (!string.IsNullOrWhiteSpace(beatId))
        {
            EmitSignal(SignalName.StoryBeatRequested, beatId);
        }
    }

    public IReadOnlyList<StoryBeatDefinition> EvaluateAndTriggerStoryBeats(
        StoryBeatTriggerType triggerType,
        string? targetId = null)
    {
        if (!IsInitialized || State is null || Db is null)
        {
            return [];
        }

        IReadOnlyList<StoryBeatDefinition> pending = StoryProgressionEngine.EvaluatePendingStoryBeats(
            State,
            Db,
            triggerType,
            targetId);
        if (pending.Count > 0)
        {
            EmitSignal(SignalName.StoryBeatRequested, pending[0].Id);
        }

        return pending;
    }

    public StoryBeatCompletionResult CompleteStoryBeat(string beatId)
    {
        StoryBeatCompletionResult result = StoryProgressionEngine.CompleteStoryBeat(State, Db, beatId);
        if (result.Success && !result.AlreadyCompleted)
        {
            SyncActiveCombatProgressionFlags();
            EmitSignal(SignalName.StoryBeatCompleted, beatId);
            if (result.RecruitedHero is { Success: true, AlreadyRecruited: false } recruited)
            {
                EmitSignal(
                    SignalName.CompanionRecruited,
                    recruited.HeroId,
                    recruited.AssignedSlotIndex,
                    recruited.AssignedToBackRow);
            }

            EmitSignal(SignalName.StateChanged);
            EmitObjectiveChanged();
        }

        return result;
    }

    public bool TrySwapOutOfCombatPartySlots(int slotA, int slotB, out string? error)
    {
        error = null;
        if (!IsInitialized || State is null)
        {
            error = "Game session is not initialized.";
            return false;
        }

        if (ActiveCombat is not null)
        {
            error = "Cannot edit party lineup during battle.";
            return false;
        }

        if (slotA == slotB || slotA is < 0 or > 5 || slotB is < 0 or > 5)
        {
            error = "Invalid party slot index.";
            return false;
        }

        State.Party.EnsureSlotArraysNormalized();

        bool touchesBackRow = slotA >= PartyState.SlotsPerRow || slotB >= PartyState.SlotsPerRow;
        if (touchesBackRow &&
            (State.Party.Heroes.Count < 4 || !State.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes)))
        {
            error = "Reserve lanes unlock once a 4th companion joins your party.";
            return false;
        }

        int idxA = GetPartySlotIndex(State.Party, slotA);
        int idxB = GetPartySlotIndex(State.Party, slotB);
        if (idxA == PartyState.EmptySlot && idxB == PartyState.EmptySlot)
        {
            error = "Cannot swap two empty slots.";
            return false;
        }

        // Simulate post-swap Front Row to guarantee the Empty Front-Row Guard.
        int[] simFront = [State.Party.FrontIndices[0], State.Party.FrontIndices[1], State.Party.FrontIndices[2]];
        int[] simBack = [State.Party.BackIndices[0], State.Party.BackIndices[1], State.Party.BackIndices[2]];

        SetSimulatedSlot(simFront, simBack, slotA, idxB);
        SetSimulatedSlot(simFront, simBack, slotB, idxA);

        int occupiedFront = 0;
        int livingFront = 0;
        for (int s = 0; s < PartyState.SlotsPerRow; s++)
        {
            int partyIdx = simFront[s];
            if (partyIdx >= 0 && partyIdx < State.Party.Heroes.Count)
            {
                occupiedFront++;
                if (State.Party.Heroes[partyIdx].CurrentHp > 0)
                {
                    livingFront++;
                }
            }
        }

        bool anyLivingHero = false;
        for (int i = 0; i < State.Party.Heroes.Count; i++)
        {
            if (State.Party.Heroes[i].CurrentHp > 0)
            {
                anyLivingHero = true;
                break;
            }
        }

        if (occupiedFront < 1 || (anyLivingHero && livingFront < 1))
        {
            error = "At least one conscious hero must remain in the Front Row.";
            return false;
        }

        for (int s = 0; s < PartyState.SlotsPerRow; s++)
        {
            State.Party.FrontIndices[s] = simFront[s];
            State.Party.BackIndices[s] = simBack[s];
        }

        State.Party.EnsureSlotArraysNormalized();
        EmitSignal(SignalName.StateChanged);
        return true;
    }

    public bool TrySetOutOfCombatFormation(FormationType formation, out string? error)
    {
        error = null;
        if (!IsInitialized || State is null)
        {
            error = "Game session is not initialized.";
            return false;
        }

        if (ActiveCombat is not null)
        {
            error = "Cannot change out-of-combat formation during battle.";
            return false;
        }

        if (formation != FormationType.Standard)
        {
            if (!State.Progression.HasFeature(CanonicalFeatureFlags.Formations))
            {
                error = "Formations unlock once Lyra joins your party.";
                return false;
            }

            if (State.Party.Heroes.Count < 2)
            {
                error = "Formations require at least 2 heroes in your party.";
                return false;
            }
        }

        State.Party.ActiveFormation = formation;
        EmitSignal(SignalName.StateChanged);
        return true;
    }

    private static int GetPartySlotIndex(PartyState party, int slot) =>
        slot < PartyState.SlotsPerRow
            ? party.FrontIndices[slot]
            : party.BackIndices[slot - PartyState.SlotsPerRow];

    private static void SetSimulatedSlot(int[] front, int[] back, int slot, int value)
    {
        if (slot < PartyState.SlotsPerRow)
        {
            front[slot] = value;
        }
        else
        {
            back[slot - PartyState.SlotsPerRow] = value;
        }
    }

    private void EmitObjectiveChanged()
    {
        StoryObjectiveSummary? obj = GetCurrentObjective();
        if (obj is not null)
        {
            EmitSignal(
                SignalName.ObjectiveChanged,
                obj.CurrentStageIndex,
                obj.NextBeatId ?? string.Empty,
                obj.ObjectiveText ?? string.Empty);
        }
    }

    private void SyncActiveCombatProgressionFlags()
    {
        if (ActiveCombat is null || State is null)
        {
            return;
        }

        ActiveCombat.AllowReserveLanes = State.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes);
        ActiveCombat.AllowElementalCombos = State.Progression.HasFeature(CanonicalFeatureFlags.ElementalCombos);
        ActiveCombat.AllowKithResonance = State.Progression.HasFeature(CanonicalFeatureFlags.KithResonance);
    }

    // =========================================================================
    // Meta-Loops & Progression Thin Wrappers
    // =========================================================================

    public ForageGatherResult GatherForageNode(string nodeId)
    {
        ForageGatherResult result = HuntingForagingEngine.GatherNode(State, Db, nodeId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public int RespawnForageNodes(string? zoneId = null)
    {
        int count = HuntingForagingEngine.RespawnForageNodes(State, Db, zoneId);
        if (count > 0)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return count;
    }

    public CookMealResult CookMeal(string mealId)
    {
        CookMealResult result = CookingEngine.CookMeal(State, Db, mealId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public FishingSession StartFishingSession(string? rodId = null, string? lureId = null) =>
        FishingEngine.StartSession(State, Db, rodId, lureId);

    public FishingBiteResult RollFishingBite(FishingSession session) =>
        FishingEngine.RollBite(session, State, Db, ActiveRng);

    public FishingCatchResult CompleteFishingCatch(FishingSession session)
    {
        FishingCatchResult result = FishingEngine.CompleteCatch(session, State, Db);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public MentorAssignResult AssignMentor(string heroId, string? mentorId)
    {
        MentorAssignResult result = MentorEngine.AssignMentor(State, Db, heroId, mentorId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public RespecResult RespecHeroGrowth(string heroId, string? targetMentorId, bool requireShrineTier2 = true)
    {
        RespecResult result = MentorEngine.RespecHeroGrowth(State, Db, heroId, targetMentorId, requireShrineTier2);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public CodexEquipResult EquipCodexSkill(string heroId, string skillId)
    {
        CodexEquipResult result = SkillCodexEngine.EquipSkill(State, Db, heroId, skillId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public CodexEquipResult UnequipCodexSkill(string heroId, string skillId)
    {
        CodexEquipResult result = SkillCodexEngine.UnequipSkill(State, heroId, skillId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public VignetteResult CompleteBondVignette(string vignetteId)
    {
        VignetteResult result = BondEngine.CompleteVignette(State, Db, vignetteId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public PlotUpgradeStartResult StartHavenPlotUpgrade(string plotId)
    {
        PlotUpgradeStartResult result = HavenEngine.StartPlotUpgrade(State, Db, plotId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public ResidentAssignResult AssignHavenResident(string residentId, string plotId)
    {
        ResidentAssignResult result = HavenEngine.AssignResident(State, Db, residentId, plotId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public PlotPurchaseResult PurchaseHavenStock(string plotId, string itemId, int quantity = 1)
    {
        PlotPurchaseResult result = HavenEngine.PurchasePlotStockItem(State, Db, plotId, itemId, quantity);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    public ForgeCraftResult CraftForgeRecipe(string recipeId)
    {
        ForgeCraftResult result = HavenEngine.CraftForgeRecipe(State, Db, recipeId);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
        }

        return result;
    }

    // =========================================================================
    // PlaytestDebugService Wrappers (Thin F1 Overlay Surface)
    // =========================================================================

    public ZoneTravelResult DebugWarpToPoint(string zoneOrLandmarkId, Vec3? positionOverride = null)
    {
        ZoneTravelResult result = PlaytestDebugService.WarpToPoint(State, Db, zoneOrLandmarkId, positionOverride);
        if (result.Success)
        {
            EmitSignal(SignalName.StateChanged);
            RequestZoneTransition(result.CurrentZoneId, zoneOrLandmarkId);
            ShowToast($"[F1] Warped to {zoneOrLandmarkId} ({result.CurrentZoneId}).");
        }
        else if (!string.IsNullOrWhiteSpace(result.Error))
        {
            ShowToast($"[F1] Warp failed: {result.Error}");
        }

        return result;
    }

    public int DebugSetStrain(int strainPercent)
    {
        int clamped = PlaytestDebugService.SetLingeringStrain(State, strainPercent);
        if (ActiveCombat is not null)
        {
            PlaytestDebugService.SetActiveStrain(ActiveCombat, clamped);
        }

        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Dragon Strain set to {clamped}% ({CombatDomainHelpers.GetStrainBand(clamped)}).");
        return clamped;
    }

    public void DebugFullRestoreParty(bool clearExhaustion = true, bool clearDelveStrain = false)
    {
        PlaytestDebugService.FullRestoreParty(State, Db, clearExhaustion, clearDelveStrain);
        if (ActiveCombat is not null)
        {
            for (int i = 0; i < ActiveCombat.Heroes.Count; i++)
            {
                CombatantState c = ActiveCombat.Heroes[i];
                c.CurrentHp = c.EffectiveMaxHp;
                c.CurrentAp = c.MaxAp;
            }

            if (clearDelveStrain)
            {
                ActiveCombat.ActiveStrain = 0;
            }
        }

        EmitSignal(SignalName.StateChanged);
        ShowToast("[F1] Party HP/AP fully restored.");
    }

    public int DebugUnlockAllAspects()
    {
        int added = PlaytestDebugService.UnlockAllAspects(State, Db);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Unlocked all Aspect Loom components (+{added} new).");
        return added;
    }

    public int DebugUnlockAllMentors()
    {
        int added = PlaytestDebugService.UnlockAllMentors(State, Db);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Unlocked all 3 Mentors (+{added} new).");
        return added;
    }

    public int DebugUnlockAllCodexSkills()
    {
        int added = PlaytestDebugService.UnlockAllCodexSkills(State, Db);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Unlocked all Party Skill Codex skills (+{added} new).");
        return added;
    }

    public void DebugGrantAllMealsAndFishingSupplies(int quantityEach = 5)
    {
        PlaytestDebugService.GrantAllMealsAndFishingSupplies(State, Db, quantityEach);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Granted +{quantityEach} of every reagent, fish, rod, and lure.");
    }

    public int DebugUpgradeAllHavenPlotsToMax()
    {
        int upgraded = PlaytestDebugService.UpgradeAllHavenPlotsToMax(State, Db);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Upgraded all Haven plots to Tier 2 ({upgraded} upgraded).");
        return upgraded;
    }

    public HavenTickResult DebugAddHavenTicks(int ticks)
    {
        HavenTickResult result = PlaytestDebugService.AddHavenTicks(State, Db, ticks);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] +{ticks} Haven Ticks (total {State.Haven.TotalBattleTicks}).");
        return result;
    }

    public int DebugAddZenny(int delta)
    {
        int total = PlaytestDebugService.AddZenny(State, delta);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Zenny {(delta >= 0 ? "+" : "")}{delta} -> {total}z.");
        return total;
    }

    public void DebugSetPartyLevel(int targetLevel)
    {
        PlaytestDebugService.SetPartyLevel(State, Db, targetLevel);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Party level set to Lv {targetLevel}.");
    }

    public void DebugMaxSliceBonds()
    {
        PlaytestDebugService.MaxSliceBonds(State, Db);
        EmitSignal(SignalName.StateChanged);
        ShowToast("[F1] All companion bonds raised to Rank 2 (harmonious synergy active).");
    }

    public void DebugUnlockAllVerticalSliceContent()
    {
        PlaytestDebugService.UnlockAllVerticalSliceContent(State, Db);
        SyncActiveCombatProgressionFlags();
        EmitSignal(SignalName.StateChanged);
        EmitObjectiveChanged();
        ShowToast("[F1] Unlocked all vertical-slice Aspects, Mentors, Codex, Supplies & Tier-2 Haven!");
    }

    public int DebugAdvanceToStoryStage(int targetStageIndex)
    {
        int stage = PlaytestDebugService.AdvanceToStoryStage(State, Db, targetStageIndex);
        SyncActiveCombatProgressionFlags();
        EmitSignal(SignalName.StateChanged);
        EmitObjectiveChanged();
        ShowToast($"[F1] Advanced story progression to Stage {stage} ({State.Party.Heroes.Count}/6 heroes).");
        return stage;
    }

    public void DebugUnlockFullSandbox()
    {
        PlaytestDebugService.UnlockAllVerticalSliceContent(State, Db);
        SyncActiveCombatProgressionFlags();
        EmitSignal(SignalName.StateChanged);
        EmitObjectiveChanged();
        ShowToast("[F1] Unlocked Full 6-Hero Sandbox (all beats, features, zones, aspects, mentors & Tier-2 Haven)!");
    }

    public int DebugRecruitAllHeroes()
    {
        int recruited = PlaytestDebugService.RecruitAllHeroes(State, Db);
        SyncActiveCombatProgressionFlags();
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Recruited all 6 heroes (+{recruited} new; party {State.Party.Heroes.Count}/6).");
        return recruited;
    }

    public int DebugUnlockAllFeatures()
    {
        int unlocked = PlaytestDebugService.UnlockAllFeatures(State, Db);
        SyncActiveCombatProgressionFlags();
        EmitSignal(SignalName.StateChanged);
        EmitObjectiveChanged();
        ShowToast($"[F1] Unlocked all 13 feature flags & 3 zones (+{unlocked} new).");
        return unlocked;
    }

    public DifficultyPreset DebugSetDifficulty(DifficultyPreset preset)
    {
        DifficultyPreset result = PlaytestDebugService.SetDifficulty(State, preset);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Difficulty set to {result}.");
        return result;
    }

    public DifficultyPreset DebugCycleDifficulty()
    {
        DifficultyPreset result = PlaytestDebugService.CycleDifficulty(State);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Difficulty -> {result}.");
        return result;
    }

    public int DebugSetCombatSpeed(int speedMultiplier)
    {
        int result = PlaytestDebugService.SetCombatSpeed(State, speedMultiplier);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"Combat speed -> {result}x.");
        return result;
    }

    public int DebugCycleCombatSpeed()
    {
        int result = PlaytestDebugService.CycleCombatSpeed(State);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"Combat speed -> {result}x.");
        return result;
    }

    public bool DebugSetNgPlus(bool enabled)
    {
        bool result = PlaytestDebugService.SetNgPlus(State, enabled);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] NG+ Vault flag -> {(result ? "UNLOCKED" : "LOCKED")}.");
        return result;
    }

    public bool DebugToggleNgPlus()
    {
        bool result = PlaytestDebugService.ToggleNgPlus(State);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] NG+ Vault flag -> {(result ? "UNLOCKED" : "LOCKED")}.");
        return result;
    }

    public bool DebugSetNeutralRng(bool enabled)
    {
        bool result = PlaytestDebugService.SetNeutralRng(State, enabled);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Neutral RNG (0.5) -> {(result ? "ON" : "OFF")}.");
        return result;
    }

    public bool DebugSetShowExactMathLog(bool enabled)
    {
        bool result = PlaytestDebugService.SetShowExactMathLog(State, enabled);
        EmitSignal(SignalName.StateChanged);
        ShowToast($"[F1] Exact Math Log -> {(result ? "ON" : "OFF")}.");
        return result;
    }

    public bool DebugResetMoralChoice(string choiceId = "choice_reliquary_seal")
    {
        bool ok = PlaytestDebugService.ResetMoralChoice(State, Db, choiceId);
        EmitSignal(SignalName.StateChanged);
        ShowToast(ok ? $"[F1] Reset moral choice '{choiceId}'." : $"[F1] Unknown moral choice '{choiceId}'.");
        return ok;
    }
}
