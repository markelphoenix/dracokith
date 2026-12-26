using Dracokith.App;
using Dracokith.Core.Models;
using Dracokith.Core.World;
using Godot;

namespace Dracokith.World;

/// <summary>
/// Zone 1 (<c>zone_pastoral_valley</c> — Alderbrook Vale, Register 1: Sunlit Pastoral Warmth).
/// Hosts visible roaming packs (including Lv 2 Instant Field-Clear Slimes), all 6 Valley field-verb
/// obstacles (all 6 heroes exercised!), the Hunting &amp; Foraging Grove (4 nodes), Rhythm Fishing Pier,
/// Kipp's Amphibious Barter, Hidden Stone/Anchor Aspect Shrine, Diegetic 6-Hero Campfire Sanctuary,
/// Mentors Osric &amp; Vessira, and gates to Sunken Reliquary &amp; Hearthward Haven.
/// </summary>
public partial class PastoralValleyController : ZoneBase3D
{
    private static readonly Vector3 CampHearthPos = new(12.0f, 0.0f, 8.0f);

    private static readonly Dictionary<string, Vector3> CampSeatOffsets = new(StringComparer.Ordinal)
    {
        ["hero_kael"] = new Vector3(-1.8f, 0.0f, -1.6f),
        ["hero_lyra"] = new Vector3(-0.6f, 0.0f, -2.0f),
        ["hero_torin"] = new Vector3(0.8f, 0.0f, -2.0f),
        ["hero_brenna"] = new Vector3(2.1f, 0.0f, -1.2f),
        ["hero_juno"] = new Vector3(-2.1f, 0.0f, 0.8f),
        ["hero_nyssa"] = new Vector3(2.1f, 0.0f, 0.9f)
    };

    private readonly Dictionary<string, InteractableNode3D> _obstacleNodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, InteractableNode3D> _forageNodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Node3D> _obstacleBlockers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Node3D> _obstacleClearedVisuals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MeshInstance3D> _campCompanionBillboards = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (InteractableNode3D Node, string HeroId, string BeatId, string EarlyGreeting)> _recruitNpcNodes = new(StringComparer.Ordinal);

    private Node3D _campCompanionsRoot = null!;
    private InteractableNode3D? _shrineNode;
    private InteractableNode3D? _havenGateNode;
    private InteractableNode3D? _ruinsGateNode;
    private InteractableNode3D? _osricMentorNode;
    private InteractableNode3D? _vessMentorNode;
    private OmniLight3D? _campfireLight;
    private float _fireFlickerTime;

    public int VisibleCampfireCompanionCount =>
        _campCompanionBillboards.Values.Count(v => GodotObject.IsInstanceValid(v) && v.Visible);

    public IReadOnlyList<string> VisibleCampfireHeroIds =>
        _campCompanionBillboards
            .Where(kv => GodotObject.IsInstanceValid(kv.Value) && kv.Value.Visible)
            .Select(kv => kv.Key)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

    public override string ZoneId => MicroContinentEngine.ValleyZoneId;

    protected override string ZoneDisplayName => "Alderbrook Vale";

    protected override string ZoneRegisterSubtitle => "Register 1 • Sunlit Pastoral Vale";

    protected override Rect2 ZoneWalkableBounds => new(-38.0f, -31.0f, 94.0f, 71.0f);

    public override void _Process(double delta)
    {
        base._Process(delta);

        if (_campfireLight is not null && GodotObject.IsInstanceValid(_campfireLight))
        {
            _fireFlickerTime += (float)delta;
            _campfireLight.LightEnergy = 2.6f + (0.45f * Mathf.Sin(_fireFlickerTime * 8.5f)) + (0.20f * Mathf.Cos(_fireFlickerTime * 13.7f));
        }
    }

    protected override void BuildZoneGeometryAndEntities()
    {
        SetupZoneLighting(
            skyTop: new Color("#5AA9E6"),
            skyHorizon: new Color("#CDE9F8"),
            groundHorizon: new Color("#6EA564"),
            ambientColor: new Color("#B9D8C6"),
            ambientEnergy: 0.78f,
            sunColor: new Color("#FFF0C9"),
            sunEnergy: 1.35f,
            sunRotationDeg: new Vector3(-48.0f, -32.0f, 0.0f),
            fogEnabled: true,
            fogColor: new Color("#D4E9DC"),
            fogDensity: 0.0042f);

        RegisterValleySpawnPoints();
        BuildTerrainAndWater();
        BuildDiegeticCampfireSanctuary();
        BuildForagingGrove();
        BuildFishingPierAndNpcArea();
        BuildHiddenShrineTerrace();
        BuildSixValleyObstacles();
        BuildGatesAndMentors();
        BuildCompanionRecruitNpcs();
        BuildValleyRoamingPacks();
    }

    protected override void OnRefreshZoneState()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        WorldSliceState slice = session.State.WorldSlice;

        SyncCampfireCompanionBillboards();
        RefreshCompanionRecruitNpcs(session);

        foreach (var (obsId, node) in _obstacleNodes)
        {
            bool cleared = slice.ClearedObstacleIds.Contains(obsId);
            if (!cleared && session.Db.FieldObstacles.TryGetValue(obsId, out FieldObstacleDefinition? obsDef))
            {
                node.UpdatePromptText(heroVerbHint: BuildObstaclePromptHint(obsDef));
            }

            node.SetResolvedState(cleared, resolvedActionLabel: "Cleared", keepInteractable: false);

            if (_obstacleBlockers.TryGetValue(obsId, out Node3D? blocker) && GodotObject.IsInstanceValid(blocker))
            {
                SetBodyEnabled(blocker, !cleared);
            }

            if (_obstacleClearedVisuals.TryGetValue(obsId, out Node3D? clearedVis) && GodotObject.IsInstanceValid(clearedVis))
            {
                SetBodyEnabled(clearedVis, cleared);
            }
        }

        foreach (var (forageId, node) in _forageNodes)
        {
            bool looted = slice.LootedForageNodeIds.Contains(forageId);
            if (!looted && session.Db.ForageNodes.TryGetValue(forageId, out ForageNodeDefinition? forageDef))
            {
                node.UpdatePromptText(heroVerbHint: BuildForagePromptHint(forageDef));
            }

            node.SetResolvedState(looted, resolvedActionLabel: "Gathered", keepInteractable: false);
        }

        if (_shrineNode is not null && GodotObject.IsInstanceValid(_shrineNode))
        {
            bool looted = slice.LootedShrineIds.Contains("shrine_stone_bastion");
            _shrineNode.SetResolvedState(
                looted,
                resolvedActionLabel: "Inspect Awakened Monolith",
                keepInteractable: true);
        }

        if (_havenGateNode is not null && GodotObject.IsInstanceValid(_havenGateNode))
        {
            bool havenOpen = session.IsZoneAccessible(MicroContinentEngine.HavenZoneId);
            _havenGateNode.UpdatePromptText(
                actionLabel: havenOpen ? "Travel to Hearthward Haven" : "Inspect Frontier Road",
                heroVerbHint: havenOpen
                    ? "Register 2 • 4 Plots • Practice Golem • Respec"
                    : "Locked — Meet Brenna Korr on the western road first");
        }

        if (_ruinsGateNode is not null && GodotObject.IsInstanceValid(_ruinsGateNode))
        {
            bool ruinsOpen = session.IsZoneAccessible(MicroContinentEngine.RuinsZoneId);
            _ruinsGateNode.UpdatePromptText(
                actionLabel: ruinsOpen ? "Enter Ancient Ruins" : "Inspect Sealed Archway",
                heroVerbHint: ruinsOpen
                    ? "Register 3 • 3 Puzzles • 3 Contrasting Bosses"
                    : "Locked — Meet Nyssa Orin at the Whispering Pool first");
        }

        bool hasMentors = session.HasFeature(CanonicalFeatureFlags.MentorsCodex);
        if (_osricMentorNode is not null && GodotObject.IsInstanceValid(_osricMentorNode))
        {
            _osricMentorNode.UpdatePromptText(
                displayTitle: hasMentors ? "Old Osric Fin (Mentor)" : "Old Osric Fin",
                actionLabel: hasMentors ? "Speak with Mentor" : "Greet",
                heroVerbHint: hasMentors ? "Field Naturalist • Creed: Field Scholar" : "Field Naturalist by Alder Bend Pier");
        }

        if (_vessMentorNode is not null && GodotObject.IsInstanceValid(_vessMentorNode))
        {
            _vessMentorNode.UpdatePromptText(
                displayTitle: hasMentors ? "Vessira the Coiled (Mentor)" : "Vessira the Coiled",
                actionLabel: hasMentors ? "Speak with Mentor" : "Greet",
                heroVerbHint: hasMentors ? "Combo Tactician • Creed: Chain Conductor" : "Strategist by the Reliquary Threshold");
        }
    }

    private void RegisterValleySpawnPoints()
    {
        RegisterSpawnPoint("default", new Vector3(0.0f, 0.1f, 0.0f));
        RegisterSpawnPoint("zone_pastoral_valley", new Vector3(0.0f, 0.1f, 0.0f));
        RegisterSpawnPoint("ng_plus_start", new Vector3(0.0f, 0.1f, 0.0f));
        RegisterSpawnPoint("camp_alder_hearth", new Vector3(12.0f, 0.1f, 11.5f));
        RegisterSpawnPoint("camp_beacon", new Vector3(12.0f, 0.1f, 11.5f));
        RegisterSpawnPoint("beacon", new Vector3(12.0f, 0.1f, 11.5f));
        RegisterSpawnPoint("grove_alder_glade", new Vector3(-24.0f, 0.1f, 18.0f));
        RegisterSpawnPoint("fish_hole_alder_bend", new Vector3(34.0f, 0.1f, -13.0f));
        RegisterSpawnPoint("shrine_stone_bastion", new Vector3(45.5f, 0.15f, 29.0f));
        RegisterSpawnPoint("from_haven", new Vector3(-29.0f, 0.1f, -2.0f));
        RegisterSpawnPoint("from_ruins", new Vector3(44.5f, 0.1f, -2.0f));
    }

    private void BuildTerrainAndWater()
    {
        // Lush sunlit emerald meadow floor
        CreateSolidBox(
            GeometryRoot,
            "MeadowGround",
            new Vector3(9.0f, -0.5f, 4.5f),
            new Vector3(106.0f, 1.0f, 84.0f),
            new Color("#569650"),
            withCollision: true,
            roughness: 0.94f);

        // Soft emerald grass elevation patches for painterly texture variety
        CreateDecorativeSlab(GeometryRoot, "MeadowPatchWest", new Vector3(-16.0f, 0.01f, 14.0f), new Vector3(28.0f, 0.03f, 24.0f), new Color("#4B8746"));
        CreateDecorativeSlab(GeometryRoot, "MeadowPatchNorth", new Vector3(2.0f, 0.01f, -18.0f), new Vector3(36.0f, 0.03f, 18.0f), new Color("#64A858"));
        CreateDecorativeSlab(GeometryRoot, "MeadowPatchEast", new Vector3(42.0f, 0.01f, 4.0f), new Vector3(22.0f, 0.03f, 46.0f), new Color("#4F8C4D"));

        // Sunlit warm dirt footpaths connecting Crossroads -> Haven / Camp / Grove / Bridge / Ruins
        Color pathColor = new("#C6A979");
        CreateDecorativeSlab(GeometryRoot, "MainRoadWestEast", new Vector3(8.0f, 0.03f, -2.0f), new Vector3(82.0f, 0.04f, 4.2f), pathColor);
        CreateDecorativeSlab(GeometryRoot, "RoadToCamp", new Vector3(12.0f, 0.03f, 4.0f), new Vector3(3.8f, 0.04f, 14.0f), pathColor);
        CreateDecorativeSlab(GeometryRoot, "RoadToGrove", new Vector3(-14.0f, 0.03f, 10.0f), new Vector3(22.0f, 0.04f, 3.6f), pathColor, yawDegrees: 24.0f);
        CreateDecorativeSlab(GeometryRoot, "RoadToShrine", new Vector3(33.0f, 0.03f, 21.0f), new Vector3(24.0f, 0.04f, 3.4f), pathColor, yawDegrees: -18.0f);
        CreateDecorativeSlab(GeometryRoot, "RoadToFishing", new Vector3(26.0f, 0.03f, -15.0f), new Vector3(24.0f, 0.04f, 3.4f), pathColor);

        // Winding Alder Brook river (north-south cerulean channel at X = 26.5) with collision gaps at the 3 bridge crossings
        CreateWaterSurface(GeometryRoot, "AlderBrookWater", new Vector3(26.5f, 0.04f, -3.0f), new Vector2(6.5f, 52.0f), new Color("#2D8CC4"));
        CreateDecorativeSlab(GeometryRoot, "RiverBankWest", new Vector3(22.8f, 0.02f, -3.0f), new Vector3(1.2f, 0.06f, 52.0f), new Color("#9F8D6A"));
        CreateDecorativeSlab(GeometryRoot, "RiverBankEast", new Vector3(30.2f, 0.02f, -3.0f), new Vector3(1.2f, 0.06f, 52.0f), new Color("#9F8D6A"));
        AddRiverCollisionBarrier("RiverBlockNorth", new Vector3(26.5f, 0.8f, -24.5f), new Vector3(5.6f, 1.6f, 10.0f));
        AddRiverCollisionBarrier("RiverBlockMidNorth", new Vector3(26.5f, 0.8f, -11.5f), new Vector3(5.6f, 1.6f, 6.2f));
        AddRiverCollisionBarrier("RiverBlockMidSouth", new Vector3(26.5f, 0.8f, 6.0f), new Vector3(5.6f, 1.6f, 19.6f));
        AddRiverCollisionBarrier("RiverBlockSouth", new Vector3(26.5f, 0.8f, 25.0f), new Vector3(5.6f, 1.6f, 9.6f));

        // Permanent Northern Timber Bridge across Alder Brook (Z = -17)
        CreateDecorativeSlab(GeometryRoot, "NorthTimberBridge", new Vector3(26.5f, 0.06f, -17.0f), new Vector3(8.8f, 0.12f, 4.6f), new Color("#8B5E38"));
        CreateDecorativeSlab(GeometryRoot, "NorthBridgeRailN", new Vector3(26.5f, 0.55f, -19.2f), new Vector3(8.4f, 0.28f, 0.22f), new Color("#6E4627"));
        CreateDecorativeSlab(GeometryRoot, "NorthBridgeRailS", new Vector3(26.5f, 0.55f, -14.8f), new Vector3(8.4f, 0.28f, 0.22f), new Color("#6E4627"));

        // Southern creek crossing stone slabs near bramble trail (Z = 18)
        CreateDecorativeSlab(GeometryRoot, "SouthCreekBridge", new Vector3(26.5f, 0.06f, 18.0f), new Vector3(8.2f, 0.12f, 4.0f), new Color("#8E8A80"));

        // Sandstone cliff ridges framing the northern & eastern overlook
        CreateSolidBox(GeometryRoot, "NorthCliffWall", new Vector3(-2.0f, 3.2f, -32.0f), new Vector3(68.0f, 6.4f, 3.5f), new Color("#9D8B70"));
        CreateSolidBox(GeometryRoot, "EastCliffBackdrop", new Vector3(56.5f, 3.6f, 8.0f), new Vector3(3.5f, 7.2f, 64.0f), new Color("#877D70"));

        // Foreground dither-cutout ruined wall & hillside stone archway (demonstrates wall_dither_cutout.gdshader in Valley!)
        CreateDitherCutoutWall(
            GeometryRoot,
            "ForegroundRuinedWallSouth",
            new Vector3(12.0f, 2.1f, 15.0f),
            new Vector3(7.0f, 4.2f, 0.9f),
            new Color("#8C8272"),
            cutoutRadius: 3.1f);
        CreateDitherCutoutWall(
            GeometryRoot,
            "ForegroundRuinsThresholdWall",
            new Vector3(46.0f, 2.6f, 3.5f),
            new Vector3(6.5f, 5.2f, 1.0f),
            new Color("#5A7872"),
            cutoutRadius: 3.4f);

        // Stylized Pastoral Trees framing the meadow & glade (foreground trees use dither cutout!)
        Vector3[] treeSpots =
        [
            new(-6.0f, 0.0f, -11.0f),
            new(-18.0f, 0.0f, -14.0f),
            new(-31.0f, 0.0f, 8.0f),
            new(-29.0f, 0.0f, 26.0f),
            new(-13.0f, 0.0f, 27.0f),
            new(5.0f, 0.0f, 19.0f),
            new(18.0f, 0.0f, 12.0f),
            new(35.0f, 0.0f, 8.0f),
            new(42.0f, 0.0f, -18.0f),
            new(13.0f, 0.0f, -23.0f)
        ];

        for (int i = 0; i < treeSpots.Length; i++)
        {
            bool dither = treeSpots[i].Z > 5.0f;
            Color leaf = (i % 2 == 0) ? new Color("#3E8242") : new Color("#559E49");
            CreateStylizedTree(GeometryRoot, $"ValleyTree_{i}", treeSpots[i], new Color("#6B462A"), leaf, scale: 0.95f + ((i % 3) * 0.14f), ditherFoliage: dither);
        }

        // Whispering Elder Tree beside Sunken Pool
        CreateStylizedTree(GeometryRoot, "WhisperingElderTree", new Vector3(10.0f, 0.0f, -24.5f), new Color("#594336"), new Color("#4EA88F"), scale: 1.65f);
    }

    private void AddRiverCollisionBarrier(string name, Vector3 pos, Vector3 size)
    {
        var sb = new StaticBody3D
        {
            Name = name,
            Position = pos
        };
        sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        GeometryRoot.AddChild(sb);
    }

    private void BuildDiegeticCampfireSanctuary()
    {
        Vector3 campPos = CampHearthPos;

        // Warm stone hearth terrace
        CreateDecorativeSlab(GeometryRoot, "CampHearthTerrace", campPos + new Vector3(0.0f, 0.04f, 0.0f), new Vector3(8.5f, 0.08f, 7.5f), new Color("#8E8371"));

        // Cedar bench logs around fire
        CreateSolidBox(GeometryRoot, "CampLogNorth", campPos + new Vector3(0.0f, 0.30f, -2.5f), new Vector3(3.2f, 0.50f, 0.65f), new Color("#7A4D2A"));
        CreateSolidBox(GeometryRoot, "CampLogWest", campPos + new Vector3(-2.8f, 0.30f, 0.2f), new Vector3(0.65f, 0.50f, 2.8f), new Color("#7A4D2A"));
        CreateSolidBox(GeometryRoot, "CampLogEast", campPos + new Vector3(2.8f, 0.30f, 0.2f), new Vector3(0.65f, 0.50f, 2.8f), new Color("#7A4D2A"));

        // Glowing warm orange campfire light
        _campfireLight = CreateWarmLight(GeometryRoot, "CampfireGlow", campPos + new Vector3(0.0f, 1.5f, 0.0f), new Color("#FF9938"), energy: 2.8f, range: 11.0f);

        // Diegetic Campfire interactable
        AddInteractable(
            id: "camp_alder_hearth",
            kind: InteractableKind.Campfire,
            position: campPos,
            displayTitle: "Alderbrook Sanctuary Hearth",
            actionLabel: "Open Diegetic Campfire",
            spriteKey: "camp_alder_hearth",
            accentColor: new Color("#FF9A3C"),
            onInteract: _ =>
            {
                GameSession? session = GameSession.Instance;
                if (session is not { IsInitialized: true })
                {
                    return;
                }

                if (!session.HasFeature(CanonicalFeatureFlags.CampfireLoops))
                {
                    ProceduralAudioEngine.Instance?.PlayUiCancel();
                    session.ShowToast("Alderbrook Sanctuary Hearth opens once Lyra joins your party nearby!");
                    return;
                }

                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                session.RequestOverlay("campfire", "camp_alder_hearth");
            },
            heroVerbHint: "Rest • Party Formation • Bonds • Cooking",
            radius: 3.6f);

        // Dynamic container for currently recruited companions seated around the hearth (1..6)
        _campCompanionsRoot = new Node3D { Name = "CampCompanions" };
        GeometryRoot.AddChild(_campCompanionsRoot);
        SyncCampfireCompanionBillboards();
    }

    private void BuildForagingGrove()
    {
        // Hunting & Foraging Grove ("grove_alder_glade") around (-24, 0, 18)
        CreateDecorativeSlab(GeometryRoot, "SunleafGroveFloor", new Vector3(-24.0f, 0.03f, 18.5f), new Vector3(17.0f, 0.05f, 16.0f), new Color("#437F42"));
        CreateWaterSurface(GeometryRoot, "DewMossSpringBasin", new Vector3(-18.0f, 0.05f, 14.0f), new Vector2(4.2f, 3.6f), new Color("#3FA9C9"));

        var groveSign = new Label3D
        {
            Name = "GroveSignLabel",
            Text = "Sunleaf Hunting & Foraging Grove",
            Position = new Vector3(-24.0f, 2.9f, 11.5f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 26,
            OutlineSize = 8,
            PixelSize = 0.009f,
            Modulate = new Color("#B4F5A4"),
            OutlineModulate = new Color("#101A12")
        };
        GeometryRoot.AddChild(groveSign);

        (string ForageId, Vector3 Pos, Color Accent)[] nodes =
        [
            ("forage_sun_hare", new Vector3(-28.0f, 0.0f, 14.0f), new Color("#FF9E3D")),
            ("forage_truffle_patch", new Vector3(-20.0f, 0.0f, 22.0f), new Color("#F0B45B")),
            ("forage_orchard_tree", new Vector3(-28.0f, 0.0f, 24.0f), new Color("#84D468")),
            ("forage_dew_spring", new Vector3(-18.0f, 0.0f, 14.0f), new Color("#56CCF2"))
        ];

        GameSession? session = GameSession.Instance;
        for (int i = 0; i < nodes.Length; i++)
        {
            (string forageId, Vector3 pos, Color accent) = nodes[i];
            ForageNodeDefinition? def = session is { IsInitialized: true } && session.Db.ForageNodes.TryGetValue(forageId, out ForageNodeDefinition? f)
                ? f
                : null;
            string title = def?.Name ?? forageId;
            string verbHint = BuildForagePromptHint(def);

            InteractableNode3D node = AddInteractable(
                id: forageId,
                kind: InteractableKind.ForageNode,
                position: pos,
                displayTitle: title,
                actionLabel: "Gather Reagent",
                spriteKey: forageId,
                accentColor: accent,
                onInteract: n => ResolveForageInteraction(forageId, n),
                heroVerbHint: verbHint,
                requiredVerbId: def?.RequiredVerbId,
                radius: 3.1f);
            _forageNodes[forageId] = node;
        }
    }

    private void BuildFishingPierAndNpcArea()
    {
        // Wooden Fishing Pier jutting into Alder Brook at (36, 0, -14)
        CreateDecorativeSlab(GeometryRoot, "FishingPierDeck", new Vector3(33.5f, 0.06f, -14.0f), new Vector3(9.5f, 0.12f, 5.2f), new Color("#91643B"));
        CreateSolidBox(GeometryRoot, "FishingPierPostA", new Vector3(29.2f, 0.65f, -16.4f), new Vector3(0.35f, 1.3f, 0.35f), new Color("#6B4526"));
        CreateSolidBox(GeometryRoot, "FishingPierPostB", new Vector3(29.2f, 0.65f, -11.6f), new Vector3(0.35f, 1.3f, 0.35f), new Color("#6B4526"));

        // Rhythm Fishing Hole ("fish_hole_alder_bend")
        AddInteractable(
            id: "fish_hole_alder_bend",
            kind: InteractableKind.FishingHole,
            position: new Vector3(31.2f, 0.08f, -14.0f),
            displayTitle: "Alder Bend Fishing Pier",
            actionLabel: "Cast Rhythm Line (100 BPM)",
            spriteKey: "fish_hole_alder_bend",
            accentColor: new Color("#4AC4F2"),
            onInteract: _ =>
            {
                GameSession? session = GameSession.Instance;
                if (session is not { IsInitialized: true })
                {
                    return;
                }

                if (!session.HasFeature(CanonicalFeatureFlags.CozyLoops))
                {
                    ProceduralAudioEngine.Instance?.PlayUiCancel();
                    session.ShowToast("Old Osric and Juno can help rig Alder Bend Pier once Juno joins your party by the drawbridge!");
                    return;
                }

                ProceduralAudioEngine.Instance?.PlayFishingCast();
                session.RequestOverlay("fishing", "fish_hole_alder_bend");
            },
            heroVerbHint: "Rhythm Fishing • 6 Species • Depth Strata",
            radius: 3.4f);

        // Amphibious Barter NPC ("npc_kipp_barter")
        CreateSolidBox(GeometryRoot, "KippStallTable", new Vector3(34.5f, 0.45f, -9.2f), new Vector3(2.2f, 0.9f, 1.0f), new Color("#A67C46"));
        AddInteractable(
            id: "npc_kipp_barter",
            kind: InteractableKind.BarterNpc,
            position: new Vector3(34.5f, 0.0f, -10.5f),
            displayTitle: "Kipp the Pearl-Gill",
            actionLabel: "Amphibious Barter & Stamp Card",
            spriteKey: "npc_kipp_barter",
            accentColor: new Color("#4AD6BD"),
            onInteract: _ =>
            {
                GameSession? session = GameSession.Instance;
                if (session is not { IsInitialized: true })
                {
                    return;
                }

                if (!session.HasFeature(CanonicalFeatureFlags.CozyLoops))
                {
                    ProceduralAudioEngine.Instance?.PlayUiCancel();
                    session.ShowToast("Old Osric and Juno can help rig Alder Bend Pier once Juno joins your party by the drawbridge!");
                    return;
                }

                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                session.RequestOverlay("barter", "npc_kipp_barter");
            },
            heroVerbHint: "Trade Caught Fish • 6-Box Stamp Card",
            radius: 3.2f);

        // World Mentor: Old Osric Fin ("mentor_osric")
        _osricMentorNode = AddInteractable(
            id: "mentor_osric",
            kind: InteractableKind.MentorNpc,
            position: new Vector3(38.2f, 0.0f, -12.0f),
            displayTitle: "Old Osric Fin (Mentor)",
            actionLabel: "Speak with Mentor",
            spriteKey: "mentor_osric",
            accentColor: new Color("#78D472"),
            onInteract: _ => InteractWithMentor("mentor_osric"),
            heroVerbHint: "Field Naturalist • Creed: Field Scholar",
            radius: 3.2f);
    }

    private void BuildHiddenShrineTerrace()
    {
        // Ceremonial Obsidian Stone Terrace for Hidden Aspect Shrine ("shrine_stone_bastion") at (48, 0.1, 30)
        CreateDecorativeSlab(GeometryRoot, "ShrineTerraceOuter", new Vector3(48.0f, 0.04f, 30.0f), new Vector3(11.6f, 0.08f, 10.6f), new Color("#5E666B"));
        CreateDecorativeSlab(GeometryRoot, "ShrineTerraceInner", new Vector3(48.0f, 0.09f, 30.0f), new Vector3(8.2f, 0.08f, 7.2f), new Color("#4B5560"));
        CreateWarmLight(GeometryRoot, "ShrineAzureGlow", new Vector3(48.0f, 2.6f, 30.0f), UiThemeFactory.DraconicAzure, energy: 2.3f, range: 9.5f);

        GameSession? session = GameSession.Instance;
        AspectShrineDefinition? def = session is { IsInitialized: true } && session.Db.AspectShrines.TryGetValue("shrine_stone_bastion", out AspectShrineDefinition? s)
            ? s
            : null;

        _shrineNode = AddInteractable(
            id: "shrine_stone_bastion",
            kind: InteractableKind.AspectShrine,
            position: new Vector3(48.0f, 0.12f, 30.0f),
            displayTitle: def?.Name ?? "Monolith of Anchor & Stone",
            actionLabel: "Awaken Aspect Shrine",
            spriteKey: "shrine_stone_bastion",
            accentColor: UiThemeFactory.DraconicAzure,
            onInteract: n => ResolveAspectShrineInteraction("shrine_stone_bastion", n),
            heroVerbHint: FormatVerbHintForVerbs([def?.RequiredVerbId ?? "verb_blade_slash"]),
            requiredVerbId: def?.RequiredVerbId ?? "verb_blade_slash",
            radius: 3.6f);
    }

    private void BuildSixValleyObstacles()
    {
        // 1. obs_valley_bramble_gate (Kael • Blade Slash)
        AddValleyObstacle(
            obstacleId: "obs_valley_bramble_gate",
            pos: new Vector3(29.5f, 0.0f, 18.0f),
            accent: new Color("#38D4E8"),
            buildBlocker: parent =>
            {
                CreateSolidBox(parent, "BrambleMass", new Vector3(0.0f, 0.85f, 0.0f), new Vector3(1.6f, 1.7f, 4.2f), new Color("#335E2D"));
                CreateDecorativeSlab(parent, "BrambleThorns", new Vector3(0.0f, 1.4f, 0.0f), new Vector3(1.9f, 0.55f, 3.6f), new Color("#4F8A42"));
            },
            buildCleared: parent =>
            {
                CreateDecorativeSlab(parent, "CutBriarStumps", new Vector3(0.0f, 0.08f, 1.6f), new Vector3(1.2f, 0.16f, 0.9f), new Color("#4F3B27"));
            });

        // 2. obs_valley_cliff_chasm (Lyra • Updraft Glide)
        AddValleyObstacle(
            obstacleId: "obs_valley_cliff_chasm",
            pos: new Vector3(-10.0f, 0.0f, -21.0f),
            accent: new Color("#F2C94C"),
            buildBlocker: parent =>
            {
                CreateDecorativeSlab(parent, "ChasmGap", new Vector3(0.0f, 0.05f, -2.5f), new Vector3(4.5f, 0.10f, 3.6f), new Color("#273545"));
                CreateDecorativeSlab(parent, "OverlookChest", new Vector3(0.0f, 0.55f, -5.2f), new Vector3(1.2f, 0.9f, 0.9f), new Color("#B57B32"), emission: new Color("#F2C94C"), emissionEnergy: 0.45f);
            },
            buildCleared: parent =>
            {
                CreateDecorativeSlab(parent, "UpdraftBridge", new Vector3(0.0f, 0.10f, -2.5f), new Vector3(3.2f, 0.14f, 4.4f), new Color("#84E8C4"), emission: new Color("#55D194"), emissionEnergy: 0.75f);
            });

        // 3. obs_valley_locked_cache (Torin • Pick Lock)
        AddValleyObstacle(
            obstacleId: "obs_valley_locked_cache",
            pos: new Vector3(-16.0f, 0.0f, 5.0f),
            accent: new Color("#F0B45B"),
            buildBlocker: parent =>
            {
                CreateSolidBox(parent, "LockedStrongbox", new Vector3(0.0f, 0.48f, 0.0f), new Vector3(1.4f, 0.95f, 1.0f), new Color("#6E4826"));
                CreateDecorativeSlab(parent, "BrassLock", new Vector3(0.0f, 0.55f, 0.52f), new Vector3(0.32f, 0.32f, 0.12f), new Color("#F2C94C"), emission: new Color("#F2C94C"), emissionEnergy: 0.55f);
            },
            buildCleared: parent =>
            {
                CreateDecorativeSlab(parent, "OpenedCacheBase", new Vector3(0.0f, 0.25f, 0.0f), new Vector3(1.4f, 0.50f, 1.0f), new Color("#5C3D22"));
            });

        // 4. obs_valley_cracked_boulder (Brenna • Heavy Push)
        AddValleyObstacle(
            obstacleId: "obs_valley_cracked_boulder",
            pos: new Vector3(38.5f, 0.0f, 24.5f),
            accent: new Color("#D4A76A"),
            buildBlocker: parent =>
            {
                CreateSolidBox(parent, "CrackedLimestone", new Vector3(0.0f, 1.15f, 0.0f), new Vector3(2.4f, 2.3f, 3.6f), new Color("#857E73"));
                CreateDecorativeSlab(parent, "FractureLine", new Vector3(-1.22f, 1.15f, 0.0f), new Vector3(0.12f, 1.8f, 0.35f), new Color("#3A342E"));
            },
            buildCleared: parent =>
            {
                CreateDecorativeSlab(parent, "ShatteredRubbleA", new Vector3(0.6f, 0.2f, 1.8f), new Vector3(0.8f, 0.4f, 0.7f), new Color("#7D766B"));
                CreateDecorativeSlab(parent, "ShatteredRubbleB", new Vector3(-0.7f, 0.18f, -1.7f), new Vector3(0.7f, 0.35f, 0.8f), new Color("#7D766B"));
            });

        // 5. obs_valley_distant_winch (Juno • Trick Shot -> lowers central Alder Brook drawbridge!)
        AddValleyObstacle(
            obstacleId: "obs_valley_distant_winch",
            pos: new Vector3(21.5f, 0.0f, -6.0f),
            accent: new Color("#FF9E3D"),
            buildBlocker: parent =>
            {
                CreateSolidBox(parent, "RaisedDrawbridgeLeaf", new Vector3(4.2f, 2.1f, 0.0f), new Vector3(0.65f, 4.0f, 4.4f), new Color("#8C5F36"));
                CreateDecorativeSlab(parent, "BrassCounterweight", new Vector3(7.4f, 1.9f, 0.0f), new Vector3(0.9f, 0.9f, 0.9f), new Color("#D9A84E"), emission: new Color("#FF9E3D"), emissionEnergy: 0.65f);
            },
            buildCleared: parent =>
            {
                CreateDecorativeSlab(parent, "LoweredDrawbridge", new Vector3(5.0f, 0.06f, 0.0f), new Vector3(8.8f, 0.12f, 4.2f), new Color("#9C6B3E"));
            });

        // 6. obs_valley_sunken_pool (Nyssa • Aquatic Dive)
        AddValleyObstacle(
            obstacleId: "obs_valley_sunken_pool",
            pos: new Vector3(10.0f, 0.0f, -20.0f),
            accent: new Color("#9B6BFF"),
            buildBlocker: parent =>
            {
                CreateWaterSurface(parent, "SunkenPoolWater", new Vector3(0.0f, 0.06f, 0.0f), new Vector2(5.2f, 4.4f), new Color("#2675A8"));
                CreateDecorativeSlab(parent, "SubmergedGlint", new Vector3(0.0f, 0.12f, 0.0f), new Vector3(0.65f, 0.10f, 0.65f), new Color("#8EF2FF"), emission: new Color("#38D4E8"), emissionEnergy: 1.1f);
            },
            buildCleared: parent =>
            {
                CreateWaterSurface(parent, "ClearPoolWater", new Vector3(0.0f, 0.06f, 0.0f), new Vector2(5.2f, 4.4f), new Color("#3AA0D8"));
            });
    }

    private void AddValleyObstacle(
        string obstacleId,
        Vector3 pos,
        Color accent,
        Action<Node3D> buildBlocker,
        Action<Node3D> buildCleared)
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
            position: pos,
            displayTitle: title,
            actionLabel: "Clear Obstacle",
            spriteKey: obstacleId,
            accentColor: accent,
            onInteract: n => ResolveFieldObstacleInteraction(obstacleId, n),
            heroVerbHint: verbHint,
            requiredVerbId: def?.RequiredVerbIds.FirstOrDefault(),
            radius: 3.4f);

        var blockerRoot = new Node3D { Name = "BlockerVisuals" };
        node.PropContainer.AddChild(blockerRoot);
        buildBlocker(blockerRoot);
        _obstacleBlockers[obstacleId] = blockerRoot;

        var clearedRoot = new Node3D { Name = "ClearedVisuals", Visible = false };
        node.PropContainer.AddChild(clearedRoot);
        buildCleared(clearedRoot);
        _obstacleClearedVisuals[obstacleId] = clearedRoot;

        _obstacleNodes[obstacleId] = node;
    }

    private void BuildGatesAndMentors()
    {
        // Central Illustrated World Map Signpost near crossroads
        CreateSolidBox(GeometryRoot, "MapSignPost", new Vector3(-4.0f, 0.85f, -6.5f), new Vector3(0.32f, 1.7f, 0.32f), new Color("#754C28"));
        CreateSolidBox(GeometryRoot, "MapSignBoard", new Vector3(-4.0f, 1.55f, -6.5f), new Vector3(1.8f, 1.1f, 0.20f), new Color("#C8A878"));
        AddInteractable(
            id: "valley_world_map_post",
            kind: InteractableKind.WorldMapBoard,
            position: new Vector3(-4.0f, 0.0f, -6.0f),
            displayTitle: "Sunspire Reach Trail Map",
            actionLabel: "Open Illustrated World Map",
            spriteKey: "marker",
            accentColor: UiThemeFactory.AntiqueGoldBright,
            onInteract: _ =>
            {
                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                GameSession.Instance?.RequestOverlay("world_map", ZoneId);
            },
            heroVerbHint: "Fast-Travel • Adventure Chronicle",
            radius: 3.1f,
            showBillboard: false);

        // Western Road Gate -> Hearthward Haven (zone_frontier_haven)
        CreateSolidBox(GeometryRoot, "HavenGatePillarN", new Vector3(-33.5f, 1.9f, -4.6f), new Vector3(0.85f, 3.8f, 0.85f), new Color("#8A5B34"));
        CreateSolidBox(GeometryRoot, "HavenGatePillarS", new Vector3(-33.5f, 1.9f, 0.6f), new Vector3(0.85f, 3.8f, 0.85f), new Color("#8A5B34"));
        CreateDitherCutoutWall(GeometryRoot, "HavenGateLintel", new Vector3(-33.5f, 3.8f, -2.0f), new Vector3(0.95f, 0.9f, 6.4f), new Color("#A67244"), cutoutRadius: 3.0f, withCollision: false);

        _havenGateNode = AddInteractable(
            id: "gate_valley_to_haven",
            kind: InteractableKind.ZoneGate,
            position: new Vector3(-32.2f, 0.0f, -2.0f),
            displayTitle: "Western Road -> Hearthward Haven",
            actionLabel: "Travel to Hearthward Haven",
            spriteKey: "marker",
            accentColor: new Color("#F2C94C"),
            onInteract: _ =>
            {
                GameSession? session = GameSession.Instance;
                if (session is not { IsInitialized: true })
                {
                    return;
                }

                if (!session.IsZoneAccessible(MicroContinentEngine.HavenZoneId))
                {
                    ProceduralAudioEngine.Instance?.PlayUiCancel();
                    session.ShowToast("The road to Hearthward Haven opens once Brenna Korr joins your party nearby!");
                    return;
                }

                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                session.TravelToZone(MicroContinentEngine.HavenZoneId, viaFastTravelMap: false, spawnPoint: "from_valley");
            },
            heroVerbHint: "Register 2 • 4 Plots • Practice Golem • Respec",
            radius: 3.6f,
            showBillboard: false);

        // Eastern Shaded Ruin Archway -> Sunken Reliquary of Veyl (zone_ancient_ruins)
        CreateSolidBox(GeometryRoot, "RuinsArchPillarN", new Vector3(50.0f, 2.6f, -5.0f), new Vector3(1.4f, 5.2f, 1.4f), new Color("#436462"));
        CreateSolidBox(GeometryRoot, "RuinsArchPillarS", new Vector3(50.0f, 2.6f, 1.0f), new Vector3(1.4f, 5.2f, 1.4f), new Color("#436462"));
        CreateDitherCutoutWall(GeometryRoot, "RuinsArchLintel", new Vector3(50.0f, 5.1f, -2.0f), new Vector3(1.6f, 1.2f, 7.6f), new Color("#3A5B5A"), cutoutRadius: 3.4f, withCollision: false);
        CreateDecorativeSlab(GeometryRoot, "RuinsPortalGlow", new Vector3(50.4f, 2.2f, -2.0f), new Vector3(0.25f, 4.0f, 4.4f), new Color("#2AD8D8"), emission: new Color("#38F0E8"), emissionEnergy: 1.4f);
        CreateWarmLight(GeometryRoot, "RuinsArchLight", new Vector3(48.8f, 2.4f, -2.0f), new Color("#38E8E0"), energy: 2.0f, range: 9.0f);

        _ruinsGateNode = AddInteractable(
            id: "gate_valley_to_ruins",
            kind: InteractableKind.ZoneGate,
            position: new Vector3(48.2f, 0.0f, -2.0f),
            displayTitle: "Sunken Reliquary of Veyl",
            actionLabel: "Enter Ancient Ruins",
            spriteKey: "conduit",
            accentColor: UiThemeFactory.DraconicAzure,
            onInteract: _ =>
            {
                GameSession? session = GameSession.Instance;
                if (session is not { IsInitialized: true })
                {
                    return;
                }

                if (!session.IsZoneAccessible(MicroContinentEngine.RuinsZoneId))
                {
                    ProceduralAudioEngine.Instance?.PlayUiCancel();
                    session.ShowToast("The Sunken Reliquary threshold stays sealed until Nyssa Orin joins you by the Whispering Waterfall Pool!");
                    return;
                }

                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                session.TravelToZone(MicroContinentEngine.RuinsZoneId, viaFastTravelMap: false, spawnPoint: "from_valley");
            },
            heroVerbHint: "Register 3 • 3 Puzzles • 3 Contrasting Bosses",
            radius: 3.6f,
            showBillboard: false);

        // World Mentor: Vessira the Coiled ("mentor_vess") studying the Reliquary threshold!
        _vessMentorNode = AddInteractable(
            id: "mentor_vess",
            kind: InteractableKind.MentorNpc,
            position: new Vector3(44.2f, 0.0f, 2.2f),
            displayTitle: "Vessira the Coiled (Mentor)",
            actionLabel: "Speak with Mentor",
            spriteKey: "mentor_vess",
            accentColor: UiThemeFactory.DraconicAzure,
            onInteract: _ => InteractWithMentor("mentor_vess"),
            heroVerbHint: "Combo Tactician • Creed: Chain Conductor",
            radius: 3.2f);
    }

    private void BuildCompanionRecruitNpcs()
    {
        (string NpcId, string HeroId, string BeatId, Vector3 Pos, float InteractRadius, float TriggerRadius, Color Accent, string EarlyGreeting)[] specs =
        [
            (
                "npc_recruit_torin",
                "hero_torin",
                "beat_01_recruit_torin",
                new Vector3(20.5f, 0.0f, -1.2f),
                3.2f,
                2.2f,
                new Color("#F0B45B"),
                "Torin: \"Hang tight, Kael — let's clear that scout boar on the ridge first!\""
            ),
            (
                "npc_recruit_lyra",
                "hero_lyra",
                "beat_02_recruit_lyra_loom",
                new Vector3(8.5f, 0.0f, 5.2f),
                3.0f,
                2.4f,
                new Color("#F2C94C"),
                "Lyra: \"The winds by the hearth are stirring... find Torin along Alderbrook Ridge first!\""
            ),
            (
                "npc_recruit_brenna",
                "hero_brenna",
                "beat_03_recruit_brenna_reserve",
                new Vector3(-26.0f, 0.0f, -2.0f),
                3.2f,
                2.6f,
                new Color("#D4A76A"),
                "Brenna: \"I'm holding the western road to Haven. Catch up with Lyra by the hearth first, then swing back!\""
            ),
            (
                "npc_recruit_juno",
                "hero_juno",
                "beat_04_recruit_juno",
                new Vector3(17.2f, 0.0f, -6.5f),
                3.0f,
                2.4f,
                new Color("#FF9E3D"),
                "Juno: \"Eyeing the drawbridge winch! Bring Brenna along from the western road and I'll drop the line for you.\""
            ),
            (
                "npc_recruit_nyssa",
                "hero_nyssa",
                "beat_05_recruit_nyssa_bond",
                new Vector3(14.5f, 0.0f, -20.5f),
                3.0f,
                2.4f,
                new Color("#9B6BFF"),
                "Nyssa: \"The waterfall pool hums with Reliquary resonance... gather Juno by the drawbridge before we unseal it.\""
            )
        ];

        GameSession? session = GameSession.Instance;
        for (int i = 0; i < specs.Length; i++)
        {
            var spec = specs[i];
            string heroName = session is { IsInitialized: true } && session.Db.Heroes.TryGetValue(spec.HeroId, out HeroDefinition? def)
                ? def.Name
                : spec.HeroId;

            InteractableNode3D npcNode = AddInteractable(
                id: spec.NpcId,
                kind: InteractableKind.CompanionRecruitNpc,
                position: spec.Pos,
                displayTitle: heroName,
                actionLabel: "Greet",
                spriteKey: spec.HeroId,
                accentColor: spec.Accent,
                onInteract: _ => HandleRecruitNpcInteraction(spec.NpcId, spec.EarlyGreeting),
                heroVerbHint: "Traveler on the trail",
                radius: spec.InteractRadius);

            AddStoryTrigger(
                beatId: spec.BeatId,
                triggerType: StoryBeatTriggerType.OnInteractLandmark,
                triggerTargetId: spec.NpcId,
                position: spec.Pos,
                triggerRadius: spec.TriggerRadius);

            _recruitNpcNodes[spec.NpcId] = (npcNode, spec.HeroId, spec.BeatId, spec.EarlyGreeting);
        }
    }

    private void HandleRecruitNpcInteraction(string npcId, string earlyGreeting)
    {
        GameSession? session = GameSession.Instance;
        if (session is not { IsInitialized: true })
        {
            return;
        }

        IReadOnlyList<StoryBeatDefinition> pending = session.EvaluateAndTriggerStoryBeats(
            StoryBeatTriggerType.OnInteractLandmark,
            npcId);
        if (pending.Count > 0)
        {
            ProceduralAudioEngine.Instance?.PlayUiConfirm();
            return;
        }

        ProceduralAudioEngine.Instance?.PlayUiMove();
        session.ShowToast(earlyGreeting);
    }

    private void RefreshCompanionRecruitNpcs(GameSession session)
    {
        GameState state = session.State;
        foreach (var (_, entry) in _recruitNpcNodes)
        {
            if (!GodotObject.IsInstanceValid(entry.Node))
            {
                continue;
            }

            bool hidden = state.Progression.StartMode == GameStartMode.VerticalSliceSandbox ||
                          state.Party.HasHero(entry.HeroId) ||
                          state.Progression.IsBeatCompleted(entry.BeatId);

            entry.Node.Visible = !hidden;
            entry.Node.IsEnabled = !hidden;
            if (hidden)
            {
                entry.Node.SetHighlighted(false);
                continue;
            }

            string heroName = session.Db.Heroes.TryGetValue(entry.HeroId, out HeroDefinition? def)
                ? def.Name
                : entry.HeroId;

            bool prereqsMet = true;
            if (session.Db.StoryBeats.TryGetValue(entry.BeatId, out StoryBeatDefinition? beat))
            {
                for (int i = 0; i < beat.PrerequisiteBeatIds.Count; i++)
                {
                    if (!state.Progression.IsBeatCompleted(beat.PrerequisiteBeatIds[i]))
                    {
                        prereqsMet = false;
                        break;
                    }
                }
            }

            if (prereqsMet)
            {
                entry.Node.UpdatePromptText(
                    displayTitle: $"! {heroName}",
                    actionLabel: "Story Event — Speak",
                    heroVerbHint: "Recruit Companion");
            }
            else
            {
                entry.Node.UpdatePromptText(
                    displayTitle: heroName,
                    actionLabel: "Greet",
                    heroVerbHint: "Traveler on the trail");
            }
        }
    }

    private void SyncCampfireCompanionBillboards()
    {
        GameSession? session = GameSession.Instance;
        if (session is not { IsInitialized: true } || _campCompanionsRoot is null || !GodotObject.IsInstanceValid(_campCompanionsRoot))
        {
            return;
        }

        var recruitedIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < session.State.Party.Heroes.Count; i++)
        {
            recruitedIds.Add(session.State.Party.Heroes[i].HeroId);
        }

        // Remove & free billboards for heroes not currently recruited (e.g. rewind or snapshot restore).
        List<string> toRemove = _campCompanionBillboards.Keys
            .Where(heroId => !recruitedIds.Contains(heroId))
            .ToList();
        for (int i = 0; i < toRemove.Count; i++)
        {
            string heroId = toRemove[i];
            if (_campCompanionBillboards.TryGetValue(heroId, out MeshInstance3D? node) && GodotObject.IsInstanceValid(node))
            {
                node.GetParent()?.RemoveChild(node);
                node.QueueFree();
            }

            _campCompanionBillboards.Remove(heroId);
        }

        // Spawn missing billboards strictly for currently recruited heroes (zero duplicates).
        for (int i = 0; i < session.State.Party.Heroes.Count; i++)
        {
            string heroId = session.State.Party.Heroes[i].HeroId;
            if (_campCompanionBillboards.TryGetValue(heroId, out MeshInstance3D? existing) &&
                GodotObject.IsInstanceValid(existing))
            {
                existing.Visible = true;
                continue;
            }

            Vector3 seatOffset = CampSeatOffsets.TryGetValue(heroId, out Vector3 knownOffset)
                ? knownOffset
                : new Vector3(-2.0f + (i * 0.8f), 0.0f, -1.8f);

            Texture2D tex = ProceduralSpriteFactory.GetHeroSprite(heroId);
            ShaderMaterial mat = ProceduralSpriteFactory.CreateBillboardMaterial(tex, new Color("#FFA64D"), 0.10f);
            var mini = new MeshInstance3D
            {
                Name = $"CampCompanion_{heroId}",
                Mesh = new QuadMesh { Size = new Vector2(0.86f, 1.28f) },
                MaterialOverride = mat,
                Position = CampHearthPos + seatOffset + new Vector3(0.0f, 0.68f, 0.0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _campCompanionsRoot.AddChild(mini);
            _campCompanionBillboards[heroId] = mini;
        }
    }

    private void BuildValleyRoamingPacks()
    {
        // 0. Stage-0 Solo Kael Intro Scout Pack along Alderbrook Ridge (despawns after Beat 1 or in Sandbox)
        AddRoamingPack(
            packId: "pack_valley_scout",
            homePosition: new Vector3(15.5f, 0.0f, -2.0f),
            patrolOffsets: [Vector3.Zero],
            despawnWhenBeatCompletedId: "beat_01_recruit_torin",
            storyCampaignOnly: true,
            aggroRadiusOverride: 4.5f);

        // 1. Lv 2 Meadow Slimes (Instant Field-Clear showcase right near starting road!)
        AddRoamingPack(
            packId: "pack_valley_weak",
            homePosition: new Vector3(-11.0f, 0.0f, -1.5f),
            patrolOffsets:
            [
                new Vector3(0.0f, 0.0f, 0.0f),
                new Vector3(-3.2f, 0.0f, 2.0f),
                new Vector3(1.5f, 0.0f, 3.0f)
            ]);

        // 2. Lv 9 Southern Terrace Boars
        AddRoamingPack(
            packId: "pack_valley_boars",
            homePosition: new Vector3(-4.0f, 0.0f, 16.0f),
            patrolOffsets:
            [
                new Vector3(0.0f, 0.0f, 0.0f),
                new Vector3(5.0f, 0.0f, 2.5f),
                new Vector3(2.0f, 0.0f, -3.5f)
            ]);

        // 3. Lv 9 Eastern Bridge Flock (Windcrest Kites + Briar Tusk)
        AddRoamingPack(
            packId: "pack_valley_kites",
            homePosition: new Vector3(15.0f, 0.0f, -14.0f),
            patrolOffsets:
            [
                new Vector3(0.0f, 0.0f, 0.0f),
                new Vector3(4.0f, 0.0f, -2.5f),
                new Vector3(-3.5f, 0.0f, -1.5f)
            ]);
    }

    private static void SetBodyEnabled(Node3D root, bool enabled)
    {
        root.Visible = enabled;
        foreach (Node child in root.GetChildren())
        {
            if (child is StaticBody3D sb)
            {
                sb.CollisionLayer = enabled ? 1u : 0u;
                sb.CollisionMask = enabled ? 1u : 0u;
            }
            else if (child is Node3D n3)
            {
                SetBodyEnabled(n3, enabled);
            }
        }
    }
}
