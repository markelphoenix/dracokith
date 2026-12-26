using Dracokith.App;
using Dracokith.Core.Models;
using Dracokith.Core.World;
using Godot;

namespace Dracokith.World;

/// <summary>
/// Zone 2 (<c>zone_ancient_ruins</c> — Sunken Reliquary of Veyl, Register 3 -&gt; 4 Hint).
/// Features a striking tonal shift to oxidized copper conduits, slate monoliths, glowing cyan
/// reactor strips, and prominent foreground dither-cutout walls (<c>wall_dither_cutout.gdshader</c>).
/// Hosts sequential normal packs (Lingering Delve Strain showcase), all 3 Ruins field-verb puzzles,
/// all 3 contrasting Boss Archetypes, the Telegraphed Moral Choice Cradle, and the NG+ Vault.
/// </summary>
public partial class AncientMiniRuinsController : ZoneBase3D
{
    private readonly Dictionary<string, InteractableNode3D> _puzzleNodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Node3D> _wingBarriers = new(StringComparer.Ordinal);
    private InteractableNode3D? _moralCradleNode;
    private InteractableNode3D? _ngPlusVaultNode;
    private OmniLight3D? _vaultLight;

    public override string ZoneId => MicroContinentEngine.RuinsZoneId;

    protected override string ZoneDisplayName => "Sunken Reliquary of Veyl";

    protected override string ZoneRegisterSubtitle => "Register 3 • Ancient Magitech Vault";

    protected override Rect2 ZoneWalkableBounds => new(-31.0f, -82.0f, 62.0f, 92.0f);

    protected override void BuildZoneGeometryAndEntities()
    {
        SetupZoneLighting(
            skyTop: new Color("#0E1A26"),
            skyHorizon: new Color("#1B3342"),
            groundHorizon: new Color("#14222B"),
            ambientColor: new Color("#4F7E8A"),
            ambientEnergy: 0.65f,
            sunColor: new Color("#8FE8E2"),
            sunEnergy: 0.92f,
            sunRotationDeg: new Vector3(-55.0f, 25.0f, 0.0f),
            fogEnabled: true,
            fogColor: new Color("#162834"),
            fogDensity: 0.0095f);

        RegisterRuinsSpawnPoints();
        BuildRuinsArchitectureAndDitherWalls();
        BuildRuinsPuzzlesAndBarriers();
        BuildRuinsEnemiesAndThreeBosses();
        BuildClimaxCradleAndNgPlusVault();
        BuildReturnGate();
    }

    protected override void OnRefreshZoneState()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        WorldSliceState slice = session.State.WorldSlice;

        foreach (var (obsId, node) in _puzzleNodes)
        {
            bool cleared = slice.ClearedObstacleIds.Contains(obsId);
            if (!cleared && session.Db.FieldObstacles.TryGetValue(obsId, out FieldObstacleDefinition? obsDef))
            {
                node.UpdatePromptText(heroVerbHint: BuildObstaclePromptHint(obsDef));
            }

            node.SetResolvedState(cleared, resolvedActionLabel: "Mechanism Active", keepInteractable: false);

            if (_wingBarriers.TryGetValue(obsId, out Node3D? barrier) && GodotObject.IsInstanceValid(barrier))
            {
                SetBarrierEnabled(barrier, !cleared);
            }
        }

        if (_moralCradleNode is not null && GodotObject.IsInstanceValid(_moralCradleNode))
        {
            bool chosen = !string.IsNullOrWhiteSpace(slice.SelectedMoralChoiceId);
            _moralCradleNode.UpdatePromptText(
                actionLabel: chosen ? "Review Reliquary Verdict & Ending" : "Approach Stasis Cradle (Moral Choice)");
        }

        if (_ngPlusVaultNode is not null && GodotObject.IsInstanceValid(_ngPlusVaultNode))
        {
            bool unlocked = session.State.IsNgPlus || slice.NgPlusVaultUnlocked || slice.EndingFlags.Contains("ng_plus_unlocked");
            _ngPlusVaultNode.UpdatePromptText(
                actionLabel: unlocked ? "Unseal Archon Solvayne's Log 01" : "Inspect Sealed NG+ Vault",
                heroVerbHint: unlocked ? "NG+ Unlocked • Solvayne Perspective + Relic" : "Unlocks on New Game+ or F1 Playtest Flag");

            if (_vaultLight is not null && GodotObject.IsInstanceValid(_vaultLight))
            {
                _vaultLight.LightColor = unlocked ? new Color("#D47EFF") : new Color("#5E4B78");
                _vaultLight.LightEnergy = unlocked ? 2.6f : 0.9f;
            }
        }
    }

    private void RegisterRuinsSpawnPoints()
    {
        RegisterSpawnPoint("default", new Vector3(0.0f, 0.1f, 2.0f));
        RegisterSpawnPoint("zone_ancient_ruins", new Vector3(0.0f, 0.1f, 2.0f));
        RegisterSpawnPoint("from_valley", new Vector3(0.0f, 0.1f, 2.0f));
        RegisterSpawnPoint("boss_mire_broodmother", new Vector3(-16.0f, 0.1f, -38.0f));
        RegisterSpawnPoint("pack_boss_swarm", new Vector3(-16.0f, 0.1f, -38.0f));
        RegisterSpawnPoint("boss_aegis_warden", new Vector3(16.0f, 0.1f, -38.0f));
        RegisterSpawnPoint("pack_boss_warden", new Vector3(16.0f, 0.1f, -38.0f));
        RegisterSpawnPoint("boss_hollow_arbiter", new Vector3(0.0f, 0.1f, -53.0f));
        RegisterSpawnPoint("pack_boss_duelist", new Vector3(0.0f, 0.1f, -53.0f));
        RegisterSpawnPoint("choice_reliquary_seal", new Vector3(0.0f, 0.1f, -68.5f));
        RegisterSpawnPoint("vault_solvayne_echo_01", new Vector3(8.0f, 0.1f, -74.0f));
    }

    private void BuildRuinsArchitectureAndDitherWalls()
    {
        Color slateFloor = new("#2A323D");
        Color copperTrim = new("#3E7B73");
        Color reactorCyan = new("#2EF2E8");
        Color monolithWall = new("#36414F");
        Color copperWall = new("#3C6D68");

        // Main Ruins Slate Floor Deck (Entrance -> Conduit Hall -> Central Atrium -> Sanctum -> Climax Core)
        CreateSolidBox(GeometryRoot, "MainCorridorFloor", new Vector3(0.0f, -0.5f, -37.0f), new Vector3(24.0f, 1.0f, 94.0f), slateFloor, roughness: 0.78f);
        // Wing A (West Swarm Chamber) & Wing B (East Guardian Vault)
        CreateSolidBox(GeometryRoot, "WingAFloor", new Vector3(-21.0f, -0.5f, -39.0f), new Vector3(22.0f, 1.0f, 20.0f), new Color("#2A3839"), roughness: 0.80f);
        CreateSolidBox(GeometryRoot, "WingBFloor", new Vector3(21.0f, -0.5f, -39.0f), new Vector3(22.0f, 1.0f, 20.0f), new Color("#2D3542"), roughness: 0.76f);
        // Reliquary Climax Dais & NG+ Alcove
        CreateSolidBox(GeometryRoot, "ClimaxPlatform", new Vector3(4.0f, -0.5f, -74.0f), new Vector3(32.0f, 1.0f, 18.0f), new Color("#232B38"), roughness: 0.72f);

        // Glowing Cyan Precursor Reactor Floor Conduits guiding the eye North
        CreateDecorativeSlab(GeometryRoot, "ReactorLineLeft", new Vector3(-3.8f, 0.03f, -34.0f), new Vector3(0.32f, 0.04f, 82.0f), reactorCyan, emission: reactorCyan, emissionEnergy: 1.5f);
        CreateDecorativeSlab(GeometryRoot, "ReactorLineRight", new Vector3(3.8f, 0.03f, -34.0f), new Vector3(0.32f, 0.04f, 82.0f), reactorCyan, emission: reactorCyan, emissionEnergy: 1.5f);
        CreateDecorativeSlab(GeometryRoot, "ReactorCrossWing", new Vector3(0.0f, 0.03f, -39.0f), new Vector3(54.0f, 0.04f, 0.34f), reactorCyan, emission: reactorCyan, emissionEnergy: 1.4f);

        // Outer Structural Monolith Side Walls
        CreateSolidBox(GeometryRoot, "OuterWallWestLower", new Vector3(-11.5f, 3.0f, -12.0f), new Vector3(1.5f, 6.0f, 36.0f), monolithWall);
        CreateSolidBox(GeometryRoot, "OuterWallEastLower", new Vector3(11.5f, 3.0f, -12.0f), new Vector3(1.5f, 6.0f, 36.0f), monolithWall);
        CreateSolidBox(GeometryRoot, "WingAOuterWest", new Vector3(-31.5f, 3.0f, -39.0f), new Vector3(1.5f, 6.0f, 22.0f), monolithWall);
        CreateSolidBox(GeometryRoot, "WingBOuterEast", new Vector3(31.5f, 3.0f, -39.0f), new Vector3(1.5f, 6.0f, 22.0f), monolithWall);
        CreateSolidBox(GeometryRoot, "ClimaxBackWallNorth", new Vector3(4.0f, 3.5f, -83.0f), new Vector3(34.0f, 7.0f, 1.6f), new Color("#283444"));

        // =====================================================================
        // PROMINENT FOREGROUND DITHER-CUTOUT WALLS (wall_dither_cutout.gdshader!)
        // Walking behind any of these south-facing partition walls cleanly dithers
        // an unobstructed 4x4 Bayer cutout around the active party leader!
        // =====================================================================

        // 1. Entrance Hall Foreground Partition Arch (Z = -5)
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_EntranceLeft", new Vector3(-6.8f, 2.7f, -5.0f), new Vector3(8.2f, 5.4f, 1.1f), copperWall, cutoutRadius: 3.4f);
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_EntranceRight", new Vector3(6.8f, 2.7f, -5.0f), new Vector3(8.2f, 5.4f, 1.1f), copperWall, cutoutRadius: 3.4f);
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_EntranceLintel", new Vector3(0.0f, 4.9f, -5.0f), new Vector3(6.6f, 1.2f, 1.2f), copperTrim, cutoutRadius: 3.6f, withCollision: false);

        // 2. Conduit-to-Atrium Foreground Partition (Z = -21)
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_AtriumLeft", new Vector3(-7.0f, 2.7f, -21.0f), new Vector3(8.0f, 5.4f, 1.1f), monolithWall, cutoutRadius: 3.4f);
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_AtriumRight", new Vector3(7.0f, 2.7f, -21.0f), new Vector3(8.0f, 5.4f, 1.1f), monolithWall, cutoutRadius: 3.4f);
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_AtriumLintel", new Vector3(0.0f, 4.9f, -21.0f), new Vector3(6.4f, 1.2f, 1.2f), copperTrim, cutoutRadius: 3.6f, withCollision: false);

        // 3. Wing A & Wing B Foreground South Curtain Walls (Z = -29)
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_WingASouth", new Vector3(-21.0f, 2.8f, -29.0f), new Vector3(20.0f, 5.6f, 1.1f), copperWall, cutoutRadius: 3.6f);
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_WingBSouth", new Vector3(21.0f, 2.8f, -29.0f), new Vector3(20.0f, 5.6f, 1.1f), copperWall, cutoutRadius: 3.6f);

        // 4. Inner Sanctum Threshold Foreground Arch (Z = -49)
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_SanctumLeft", new Vector3(-7.2f, 2.8f, -49.0f), new Vector3(8.2f, 5.6f, 1.2f), monolithWall, cutoutRadius: 3.5f);
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_SanctumRight", new Vector3(7.2f, 2.8f, -49.0f), new Vector3(8.2f, 5.6f, 1.2f), monolithWall, cutoutRadius: 3.5f);
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_SanctumLintel", new Vector3(0.0f, 5.1f, -49.0f), new Vector3(6.8f, 1.2f, 1.3f), copperTrim, cutoutRadius: 3.7f, withCollision: false);

        // 5. Reliquary Core Climax Partition (Z = -65)
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_CoreLeft", new Vector3(-7.4f, 2.8f, -65.0f), new Vector3(8.2f, 5.6f, 1.1f), new Color("#36455E"), cutoutRadius: 3.5f);
        CreateDitherCutoutWall(GeometryRoot, "DitherWall_CoreRight", new Vector3(7.4f, 2.8f, -65.0f), new Vector3(8.2f, 5.6f, 1.1f), new Color("#36455E"), cutoutRadius: 3.5f);

        // Oxidized Copper Conduit Columns & Atmospheric Teal Reactor Lights
        float[] columnZs = [-10.0f, -26.0f, -42.0f, -56.0f, -70.0f];
        for (int i = 0; i < columnZs.Length; i++)
        {
            float z = columnZs[i];
            CreateSolidBox(GeometryRoot, $"CopperColumnW_{i}", new Vector3(-8.5f, 2.3f, z), new Vector3(1.1f, 4.6f, 1.1f), copperTrim, metallic: 0.35f, roughness: 0.55f);
            CreateSolidBox(GeometryRoot, $"CopperColumnE_{i}", new Vector3(8.5f, 2.3f, z), new Vector3(1.1f, 4.6f, 1.1f), copperTrim, metallic: 0.35f, roughness: 0.55f);
            CreateDecorativeSlab(GeometryRoot, $"GlowStripW_{i}", new Vector3(-7.9f, 2.3f, z), new Vector3(0.14f, 3.6f, 0.24f), reactorCyan, emission: reactorCyan, emissionEnergy: 1.8f);
            CreateDecorativeSlab(GeometryRoot, $"GlowStripE_{i}", new Vector3(7.9f, 2.3f, z), new Vector3(0.14f, 3.6f, 0.24f), reactorCyan, emission: reactorCyan, emissionEnergy: 1.8f);
            CreateWarmLight(GeometryRoot, $"ConduitLight_{i}", new Vector3(0.0f, 3.4f, z), new Color("#4BECE4"), energy: 1.4f, range: 14.0f);
        }

        // Wing A & Wing B doorway cheek walls tightly framing the puzzle barriers
        CreateSolidBox(GeometryRoot, "WingACheekNorth", new Vector3(-12.2f, 2.5f, -45.5f), new Vector3(1.2f, 5.0f, 6.8f), monolithWall);
        CreateSolidBox(GeometryRoot, "WingACheekSouth", new Vector3(-12.2f, 2.5f, -32.5f), new Vector3(1.2f, 5.0f, 6.8f), monolithWall);
        CreateSolidBox(GeometryRoot, "WingBCheekNorth", new Vector3(12.2f, 2.5f, -45.5f), new Vector3(1.2f, 5.0f, 6.8f), monolithWall);
        CreateSolidBox(GeometryRoot, "WingBCheekSouth", new Vector3(12.2f, 2.5f, -32.5f), new Vector3(1.2f, 5.0f, 6.8f), monolithWall);

        // Wing A & Wing B ambient lights
        CreateWarmLight(GeometryRoot, "WingASwarmLight", new Vector3(-22.0f, 3.2f, -39.0f), new Color("#7EE05A"), energy: 1.7f, range: 15.0f);
        CreateWarmLight(GeometryRoot, "WingBWardenLight", new Vector3(22.0f, 3.2f, -39.0f), new Color("#F2A849"), energy: 1.7f, range: 15.0f);
    }

    private void BuildRuinsPuzzlesAndBarriers()
    {
        // 1. Wing A Puzzle: obs_ruins_conduit_relay (Juno • Trick Shot) -> opens plasma barrier to Boss 1
        AddRuinsPuzzle(
            obstacleId: "obs_ruins_conduit_relay",
            puzzlePos: new Vector3(-9.0f, 0.0f, -35.5f),
            barrierPos: new Vector3(-12.2f, 2.1f, -39.0f),
            barrierSize: new Vector3(0.55f, 4.2f, 6.2f),
            barrierColor: new Color("#FF7A38"),
            spriteKey: "obs_ruins_conduit_relay",
            accent: new Color("#FF9E3D"));

        // 2. Wing B Puzzle: obs_ruins_obelisk_seal (Kael • Blade Slash) -> opens obsidian seal to Boss 2
        AddRuinsPuzzle(
            obstacleId: "obs_ruins_obelisk_seal",
            puzzlePos: new Vector3(9.0f, 0.0f, -35.5f),
            barrierPos: new Vector3(12.2f, 2.1f, -39.0f),
            barrierSize: new Vector3(0.55f, 4.2f, 6.2f),
            barrierColor: UiThemeFactory.DraconicAzure,
            spriteKey: "obs_ruins_obelisk_seal",
            accent: UiThemeFactory.DraconicAzure);

        // 3. Inner Sanctum Puzzle: obs_ruins_flooded_sluice (Nyssa • Aquatic Dive + Brenna • Heavy Push) -> opens bulkhead to Boss 3
        CreateWaterSurface(GeometryRoot, "FloodedSluicePool", new Vector3(-2.6f, 0.06f, -46.2f), new Vector2(3.6f, 3.2f), new Color("#1D6C8A"));
        AddRuinsPuzzle(
            obstacleId: "obs_ruins_flooded_sluice",
            puzzlePos: new Vector3(0.0f, 0.0f, -46.2f),
            barrierPos: new Vector3(0.0f, 2.2f, -49.0f),
            barrierSize: new Vector3(6.4f, 4.4f, 0.75f),
            barrierColor: new Color("#7D5E46"),
            spriteKey: "pool",
            accent: new Color("#9B6BFF"));
    }

    private void AddRuinsPuzzle(
        string obstacleId,
        Vector3 puzzlePos,
        Vector3 barrierPos,
        Vector3 barrierSize,
        Color barrierColor,
        string spriteKey,
        Color accent)
    {
        GameSession? session = GameSession.Instance;
        FieldObstacleDefinition? def = session is { IsInitialized: true } && session.Db.FieldObstacles.TryGetValue(obstacleId, out FieldObstacleDefinition? o)
            ? o
            : null;
        string title = def?.Name ?? obstacleId;
        string verbHint = BuildObstaclePromptHint(def);

        InteractableNode3D node = AddInteractable(
            id: obstacleId,
            kind: InteractableKind.FieldObstacle,
            position: puzzlePos,
            displayTitle: title,
            actionLabel: "Solve Reliquary Mechanism",
            spriteKey: spriteKey,
            accentColor: accent,
            onInteract: n => ResolveFieldObstacleInteraction(obstacleId, n),
            heroVerbHint: verbHint,
            requiredVerbId: def?.RequiredVerbIds.FirstOrDefault(),
            radius: 3.4f);
        _puzzleNodes[obstacleId] = node;

        var barrierHolder = new Node3D { Name = $"Barrier_{obstacleId}" };
        GeometryRoot.AddChild(barrierHolder);
        CreateSolidBox(
            barrierHolder,
            "BarrierField",
            barrierPos,
            barrierSize,
            new Color(barrierColor, 0.78f),
            withCollision: true,
            roughness: 0.35f,
            emission: barrierColor,
            emissionEnergy: 1.35f);
        _wingBarriers[obstacleId] = barrierHolder;
    }

    private void BuildRuinsEnemiesAndThreeBosses()
    {
        // Sequential Ruins Packs (showcasing Lingering Delve Strain across back-to-back fights!)
        AddRoamingPack(
            packId: "pack_ruins_sentinels",
            homePosition: new Vector3(0.0f, 0.0f, -12.5f),
            patrolOffsets:
            [
                new Vector3(-3.5f, 0.0f, 0.0f),
                new Vector3(3.5f, 0.0f, 0.0f)
            ]);

        AddRoamingPack(
            packId: "pack_ruins_mites",
            homePosition: new Vector3(0.0f, 0.0f, -29.0f),
            patrolOffsets:
            [
                new Vector3(-4.0f, 0.0f, -1.5f),
                new Vector3(4.0f, 0.0f, 1.5f),
                new Vector3(0.0f, 0.0f, -4.0f)
            ]);

        // Boss 1: Wing A — Elemental-Reactive Swarm Boss (Blight-Husk Swarmqueen, Lv 11)
        AddRoamingPack(
            packId: "pack_boss_swarm",
            homePosition: new Vector3(-23.5f, 0.0f, -39.5f),
            patrolOffsets:
            [
                new Vector3(0.0f, 0.0f, 0.0f),
                new Vector3(1.5f, 0.0f, -1.5f)
            ]);

        // Boss 2: Wing B — Flat-Barrier Guardian (Reliquary Aegis-Warden, Lv 12)
        AddRoamingPack(
            packId: "pack_boss_warden",
            homePosition: new Vector3(23.5f, 0.0f, -39.5f),
            patrolOffsets:
            [
                new Vector3(0.0f, 0.0f, 0.0f),
                new Vector3(-1.5f, 0.0f, -1.5f)
            ]);

        // Boss 3: Inner Sanctum — Status-Vulnerable Multi-Phase Duelist (Thalor, Hollow Arbiter, Lv 13)
        AddRoamingPack(
            packId: "pack_boss_duelist",
            homePosition: new Vector3(0.0f, 0.0f, -58.0f),
            patrolOffsets:
            [
                new Vector3(0.0f, 0.0f, 0.0f),
                new Vector3(0.0f, 0.0f, 1.2f)
            ]);
    }

    private void BuildClimaxCradleAndNgPlusVault()
    {
        // Telegraphed Moral Choice Cradle ("choice_reliquary_seal") at (0, 0, -72)
        CreateDecorativeSlab(GeometryRoot, "CradleDaisStep", new Vector3(0.0f, 0.05f, -72.5f), new Vector3(7.2f, 0.10f, 6.2f), new Color("#3A4863"));
        CreateWarmLight(GeometryRoot, "CradleLight", new Vector3(0.0f, 2.8f, -72.5f), new Color("#8EF2FF"), energy: 2.5f, range: 12.0f);

        _moralCradleNode = AddInteractable(
            id: "choice_reliquary_seal",
            kind: InteractableKind.MoralChoice,
            position: new Vector3(0.0f, 0.10f, -72.5f),
            displayTitle: "The Stasis Cradle of Veyl",
            actionLabel: "Approach Stasis Cradle (Moral Choice)",
            spriteKey: "choice_reliquary_seal",
            accentColor: new Color("#8EF2FF"),
            onInteract: _ =>
            {
                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                GameSession.Instance?.RequestOverlay("dialogue", "moral_choice");
            },
            heroVerbHint: "Telegraphed Moral Choice -> Ending Flag",
            radius: 3.8f);

        // Replay-Rewarded NG+ Antagonist Perspective Vault ("vault_solvayne_echo_01") at (10, 0, -76)
        CreateDecorativeSlab(GeometryRoot, "VaultPedestal", new Vector3(10.0f, 0.06f, -76.0f), new Vector3(4.2f, 0.12f, 3.8f), new Color("#34244A"));
        _vaultLight = CreateWarmLight(GeometryRoot, "VaultLight", new Vector3(10.0f, 2.5f, -76.0f), new Color("#B47AFF"), energy: 1.6f, range: 9.0f);

        _ngPlusVaultNode = AddInteractable(
            id: "vault_solvayne_echo_01",
            kind: InteractableKind.NgPlusVault,
            position: new Vector3(10.0f, 0.12f, -76.0f),
            displayTitle: "Archon Solvayne's Echo Vault",
            actionLabel: "Inspect Sealed NG+ Vault",
            spriteKey: "vault_solvayne_echo_01",
            accentColor: new Color("#D48CFF"),
            onInteract: _ =>
            {
                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                GameSession.Instance?.RequestOverlay("dialogue", "ng_plus_vault");
            },
            heroVerbHint: "Replay-Rewarded NG+ Perspective Log",
            radius: 3.6f);
    }

    private void BuildReturnGate()
    {
        CreateDecorativeSlab(GeometryRoot, "ExitSunbeam", new Vector3(0.0f, 0.06f, 7.2f), new Vector3(6.0f, 0.08f, 3.0f), new Color("#E6D298"), emission: new Color("#FFE6A0"), emissionEnergy: 0.55f);
        CreateWarmLight(GeometryRoot, "ExitSunLight", new Vector3(0.0f, 2.8f, 7.5f), new Color("#FFE6A0"), energy: 2.0f, range: 10.0f);

        AddInteractable(
            id: "gate_ruins_to_valley",
            kind: InteractableKind.ZoneGate,
            position: new Vector3(0.0f, 0.0f, 6.8f),
            displayTitle: "Ascend to Alderbrook Vale",
            actionLabel: "Return to Pastoral Valley",
            spriteKey: "marker",
            accentColor: UiThemeFactory.AntiqueGoldBright,
            onInteract: _ =>
            {
                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                GameSession.Instance?.TravelToZone(MicroContinentEngine.ValleyZoneId, viaFastTravelMap: false, spawnPoint: "from_ruins");
            },
            heroVerbHint: "Campfire • Fishing • Hunting Grove",
            radius: 3.5f,
            showBillboard: false);
    }

    private static void SetBarrierEnabled(Node3D barrierRoot, bool enabled)
    {
        barrierRoot.Visible = enabled;
        foreach (Node child in barrierRoot.GetChildren())
        {
            if (child is StaticBody3D sb)
            {
                sb.CollisionLayer = enabled ? 1u : 0u;
                sb.CollisionMask = enabled ? 1u : 0u;
            }
        }
    }
}
