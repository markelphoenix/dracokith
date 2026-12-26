using Dracokith.App;
using Dracokith.Core.Models;
using Dracokith.Core.World;
using Godot;

namespace Dracokith.World;

/// <summary>
/// Zone 3 (<c>zone_frontier_haven</c> — Hearthward Haven, Register 2: Warm Frontier Settlement).
/// Physically evolves as each of the 4 battle-ticked plots upgrades from Tier 1 to Tier 2,
/// dynamically repositions all 4 reassignable resident billboards beside their assigned plots,
/// houses Mentor Halda, Archivist Orlo, the Sanctuary Inn Rest Hearth (curing KO Exhaustion!),
/// the Combat Arena / Practice Golem challenger post, and the World Map / Valley gate.
/// </summary>
public partial class StarterHavenController : ZoneBase3D
{
    private readonly Dictionary<string, Node3D> _plotTier2Visuals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, InteractableNode3D> _plotNodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, InteractableNode3D> _residentNodes = new(StringComparer.Ordinal);
    private InteractableNode3D? _haldaMentorNode;
    private readonly Dictionary<string, Vector3> _plotPositions = new(StringComparer.Ordinal)
    {
        ["plot_forge"] = new Vector3(-14.0f, 0.0f, -6.0f),
        ["plot_fieldcraft"] = new Vector3(14.0f, 0.0f, -6.0f),
        ["plot_arena"] = new Vector3(0.0f, 0.0f, -24.0f),
        ["plot_respec_shrine"] = new Vector3(0.0f, 0.0f, 16.0f)
    };

    public override string ZoneId => MicroContinentEngine.HavenZoneId;

    protected override string ZoneDisplayName => "Hearthward Haven";

    protected override string ZoneRegisterSubtitle => "Register 2 • Frontier Settlement";

    protected override Rect2 ZoneWalkableBounds => new(-25.0f, -33.0f, 50.0f, 58.0f);

    protected override void BuildZoneGeometryAndEntities()
    {
        SetupZoneLighting(
            skyTop: new Color("#4E8EC4"),
            skyHorizon: new Color("#F2D8A7"),
            groundHorizon: new Color("#9C8868"),
            ambientColor: new Color("#E0CAA8"),
            ambientEnergy: 0.78f,
            sunColor: new Color("#FFE5B0"),
            sunEnergy: 1.30f,
            sunRotationDeg: new Vector3(-42.0f, -40.0f, 0.0f),
            fogEnabled: true,
            fogColor: new Color("#EBD9B8"),
            fogDensity: 0.0038f);

        RegisterHavenSpawnPoints();
        BuildHavenPlateauAndPlaza();
        BuildFourEvolvingPlots();
        BuildFourReassignableResidents();
        BuildMentorInnAndGates();
    }

    protected override void OnRefreshZoneState()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            return;
        }

        HavenState haven = session.State.Haven;

        // 1. Visually evolve each plot between Tier 1 and Tier 2 & refresh live status labels!
        foreach (var (plotId, node) in _plotNodes)
        {
            int level = haven.GetPlotLevel(plotId);
            bool upgrading = haven.PlotUpgradeInProgress.TryGetValue(plotId, out bool prog) && prog;
            int ticksLeft = haven.PlotUpgradeTicksRemaining.TryGetValue(plotId, out int rem) ? rem : 0;

            string plotName = session.Db.HavenPlots.TryGetValue(plotId, out HavenPlotDefinition? def) ? def.Name : plotId;
            string tierBadge = upgrading
                ? $"T{level} -> T{level + 1} ({ticksLeft} Ticks left)"
                : $"Tier {level}/2";
            node.UpdatePromptText(
                displayTitle: $"{plotName} [{tierBadge}]",
                heroVerbHint: upgrading ? $"Under Construction • {ticksLeft} Battle Ticks remaining" : "Manage Haven Plot & Residents");

            if (_plotTier2Visuals.TryGetValue(plotId, out Node3D? t2Group) && GodotObject.IsInstanceValid(t2Group))
            {
                t2Group.Visible = level >= 2;
            }
        }

        // 2. Dynamically position the 4 reassignable resident billboards beside their currently assigned plots!
        var residentIndexPerPlot = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (residentId, node) in _residentNodes)
        {
            string assignedPlot = haven.ResidentAssignments.TryGetValue(residentId, out string? p) && _plotPositions.ContainsKey(p)
                ? p
                : "plot_forge";

            int slotAtPlot = residentIndexPerPlot.TryGetValue(assignedPlot, out int count) ? count : 0;
            residentIndexPerPlot[assignedPlot] = slotAtPlot + 1;

            Vector3 plotPos = _plotPositions[assignedPlot];
            Vector3 residentOffset = GetResidentOffsetForPlot(assignedPlot, slotAtPlot);
            node.Position = plotPos + residentOffset;

            string resName = session.Db.HavenResidents.TryGetValue(residentId, out HavenResidentDefinition? rDef) ? rDef.Name : residentId;
            bool isSpecialty = rDef is not null && string.Equals(rDef.SpecialtyPlotId, assignedPlot, StringComparison.Ordinal);
            string assignedPlotName = session.Db.HavenPlots.TryGetValue(assignedPlot, out HavenPlotDefinition? pDef) ? pDef.Name : assignedPlot;

            node.UpdatePromptText(
                displayTitle: $"{resName}{(isSpecialty ? " ★" : "")}",
                actionLabel: "Reassign / Manage Plot",
                heroVerbHint: $"Assigned: {assignedPlotName}{(isSpecialty ? " (Specialty Match!)" : "")}");
            node.OnInteract = _ =>
            {
                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                GameSession.Instance?.RequestOverlay("haven", assignedPlot);
            };
        }

        bool hasMentors = session.HasFeature(CanonicalFeatureFlags.MentorsCodex);
        if (_haldaMentorNode is not null && GodotObject.IsInstanceValid(_haldaMentorNode))
        {
            _haldaMentorNode.UpdatePromptText(
                displayTitle: hasMentors ? "Halda Stone-Beam (Mentor)" : "Halda Stone-Beam",
                actionLabel: hasMentors ? "Speak with Mentor" : "Greet",
                heroVerbHint: hasMentors ? "Haven Architect • Creed: Sure-Eye Forge" : "Haven Architect");
        }
    }

    private void RegisterHavenSpawnPoints()
    {
        RegisterSpawnPoint("default", new Vector3(0.0f, 0.1f, 2.8f));
        RegisterSpawnPoint("zone_frontier_haven", new Vector3(0.0f, 0.1f, 2.8f));
        RegisterSpawnPoint("beacon", new Vector3(0.0f, 0.1f, 2.8f));
        RegisterSpawnPoint("camp_beacon", new Vector3(0.0f, 0.1f, 2.8f));
        RegisterSpawnPoint("from_valley", new Vector3(19.0f, 0.1f, 0.0f));
        RegisterSpawnPoint("plot_forge", new Vector3(-11.0f, 0.1f, -3.0f));
        RegisterSpawnPoint("plot_fieldcraft", new Vector3(11.0f, 0.1f, -3.0f));
        RegisterSpawnPoint("plot_arena", new Vector3(0.0f, 0.1f, -18.5f));
        RegisterSpawnPoint("plot_respec_shrine", new Vector3(0.0f, 0.1f, 12.5f));
    }

    private void BuildHavenPlateauAndPlaza()
    {
        // Warm frontier grassy plateau & central cobblestone plaza
        CreateSolidBox(GeometryRoot, "FrontierPlateauGround", new Vector3(0.0f, -0.5f, -4.0f), new Vector3(58.0f, 1.0f, 66.0f), new Color("#7A9858"), roughness: 0.92f);
        CreateDecorativeSlab(GeometryRoot, "CentralCobblePlaza", new Vector3(0.0f, 0.03f, 0.0f), new Vector3(22.0f, 0.05f, 20.0f), new Color("#9C9384"));

        // Cobblestone avenues to all 4 plots + eastern road
        Color cobble = new("#A99E8B");
        CreateDecorativeSlab(GeometryRoot, "AvenueForge", new Vector3(-9.0f, 0.03f, -4.0f), new Vector3(12.0f, 0.04f, 4.0f), cobble);
        CreateDecorativeSlab(GeometryRoot, "AvenueFieldcraft", new Vector3(9.0f, 0.03f, -4.0f), new Vector3(12.0f, 0.04f, 4.0f), cobble);
        CreateDecorativeSlab(GeometryRoot, "AvenueArena", new Vector3(0.0f, 0.03f, -14.0f), new Vector3(4.5f, 0.04f, 16.0f), cobble);
        CreateDecorativeSlab(GeometryRoot, "AvenueShrine", new Vector3(0.0f, 0.03f, 10.0f), new Vector3(4.5f, 0.04f, 12.0f), cobble);
        CreateDecorativeSlab(GeometryRoot, "AvenueEastRoad", new Vector3(16.0f, 0.03f, 0.0f), new Vector3(14.0f, 0.04f, 4.2f), new Color("#C2A77D"));

        // Central Camp Fast-Beacon Obelisk Stone
        CreateSolidBox(GeometryRoot, "CentralBeaconBase", new Vector3(0.0f, 0.35f, 0.0f), new Vector3(2.4f, 0.70f, 2.4f), new Color("#7E7970"));
        CreateDecorativeSlab(GeometryRoot, "CentralBeaconCrystal", new Vector3(0.0f, 1.45f, 0.0f), new Vector3(0.65f, 1.35f, 0.65f), UiThemeFactory.DraconicAzure, emission: UiThemeFactory.DraconicAzure, emissionEnergy: 1.2f, yawDegrees: 45.0f);
        CreateWarmLight(GeometryRoot, "CentralBeaconLight", new Vector3(0.0f, 2.4f, 0.0f), new Color("#7EE8FF"), energy: 1.4f, range: 9.0f);

        // Frontier timber palisade walls (south-facing sections use wall_dither_cutout!)
        CreateSolidBox(GeometryRoot, "PalisadeWest", new Vector3(-25.5f, 1.7f, -4.0f), new Vector3(1.2f, 3.4f, 56.0f), new Color("#7A5332"));
        CreateDitherCutoutWall(GeometryRoot, "PalisadeSouthWest", new Vector3(-14.0f, 1.7f, 24.5f), new Vector3(22.0f, 3.4f, 1.1f), new Color("#7A5332"), cutoutRadius: 3.2f);
        CreateDitherCutoutWall(GeometryRoot, "PalisadeSouthEast", new Vector3(14.0f, 1.7f, 24.5f), new Vector3(22.0f, 3.4f, 1.1f), new Color("#7A5332"), cutoutRadius: 3.2f);

        // Warm frontier shade trees
        Vector3[] trees =
        [
            new(-21.0f, 0.0f, 10.0f),
            new(-20.0f, 0.0f, -21.0f),
            new(20.0f, 0.0f, -20.0f),
            new(19.0f, 0.0f, 14.0f),
            new(-12.0f, 0.0f, 19.0f)
        ];
        for (int i = 0; i < trees.Length; i++)
        {
            CreateStylizedTree(GeometryRoot, $"HavenTree_{i}", trees[i], new Color("#6E482A"), new Color("#5B9A4A"), scale: 1.05f, ditherFoliage: trees[i].Z > 8.0f);
        }
    }

    private void BuildFourEvolvingPlots()
    {
        // 1. plot_forge (-14, 0, -6)
        BuildPlotPad(
            plotId: "plot_forge",
            pos: _plotPositions["plot_forge"],
            accent: new Color("#FF8838"),
            buildTier1: parent =>
            {
                CreateDecorativeSlab(parent, "ForgePad", new Vector3(0.0f, 0.05f, 0.0f), new Vector3(8.5f, 0.10f, 7.2f), new Color("#786D62"));
                CreateSolidBox(parent, "ForgeAnvil", new Vector3(-1.8f, 0.55f, -1.6f), new Vector3(1.3f, 1.0f, 0.9f), new Color("#434852"), metallic: 0.5f);
                CreateSolidBox(parent, "ForgeHearthBase", new Vector3(1.6f, 0.95f, -2.0f), new Vector3(2.4f, 1.9f, 2.0f), new Color("#6F5B4F"));
                CreateDecorativeSlab(parent, "ForgeEmbers", new Vector3(1.6f, 1.15f, -0.95f), new Vector3(1.2f, 0.65f, 0.25f), new Color("#FF6A24"), emission: new Color("#FF6A24"), emissionEnergy: 2.2f);
                CreateWarmLight(parent, "ForgeLight", new Vector3(1.6f, 2.1f, -0.5f), new Color("#FF8C3B"), energy: 1.8f, range: 9.0f);
            },
            buildTier2: parent =>
            {
                // Tier 2 Evolution: Tall stone smithy roof, twin glowing chimneys & golden craft awning!
                CreateSolidBox(parent, "Tier2SmithyRoof", new Vector3(0.0f, 3.4f, -2.2f), new Vector3(7.2f, 0.7f, 4.2f), new Color("#B55238"));
                CreateSolidBox(parent, "Tier2ChimneyStack", new Vector3(2.4f, 4.2f, -2.6f), new Vector3(1.4f, 4.8f, 1.4f), new Color("#595452"));
                CreateDecorativeSlab(parent, "Tier2GoldBanner", new Vector3(-3.4f, 2.4f, -2.6f), new Vector3(0.35f, 2.6f, 1.1f), UiThemeFactory.AntiqueGold, emission: UiThemeFactory.AntiqueGold, emissionEnergy: 0.45f);
            });

        // 2. plot_fieldcraft (14, 0, -6)
        BuildPlotPad(
            plotId: "plot_fieldcraft",
            pos: _plotPositions["plot_fieldcraft"],
            accent: new Color("#4AC4B8"),
            buildTier1: parent =>
            {
                CreateDecorativeSlab(parent, "FieldcraftPad", new Vector3(0.0f, 0.05f, 0.0f), new Vector3(8.5f, 0.10f, 7.2f), new Color("#8A7D68"));
                CreateSolidBox(parent, "SupplyStallCounter", new Vector3(0.0f, 0.60f, -2.0f), new Vector3(4.6f, 1.2f, 1.5f), new Color("#8C6239"));
                CreateSolidBox(parent, "CanvasAwning", new Vector3(0.0f, 2.45f, -2.0f), new Vector3(5.4f, 0.35f, 2.6f), new Color("#3A8C84"));
            },
            buildTier2: parent =>
            {
                // Tier 2 Evolution: Timber guild lodge, Lore Tablet pedestal & turquoise guild banners!
                CreateSolidBox(parent, "Tier2LodgeWall", new Vector3(0.0f, 1.8f, -3.4f), new Vector3(7.4f, 3.6f, 0.9f), new Color("#7D5636"));
                CreateSolidBox(parent, "Tier2LodgeRoof", new Vector3(0.0f, 3.85f, -2.4f), new Vector3(8.0f, 0.7f, 4.2f), new Color("#2F7A70"));
                CreateDecorativeSlab(parent, "Tier2LoreTablet", new Vector3(2.8f, 1.1f, -0.4f), new Vector3(0.8f, 1.5f, 0.35f), UiThemeFactory.DraconicAzure, emission: UiThemeFactory.DraconicAzure, emissionEnergy: 1.1f);
            });

        // 3. plot_arena (0, 0, -24)
        BuildPlotPad(
            plotId: "plot_arena",
            pos: _plotPositions["plot_arena"],
            accent: new Color("#F06236"),
            buildTier1: parent =>
            {
                // Sand-floored sparring ring + Practice Golem standing live in the ring!
                CreateDecorativeSlab(parent, "ArenaSandRing", new Vector3(0.0f, 0.05f, -1.5f), new Vector3(13.5f, 0.10f, 11.5f), new Color("#C8AE82"));
                CreateSolidBox(parent, "ArenaFenceWest", new Vector3(-6.8f, 0.65f, -1.5f), new Vector3(0.55f, 1.3f, 11.5f), new Color("#7A5232"));
                CreateSolidBox(parent, "ArenaFenceEast", new Vector3(6.8f, 0.65f, -1.5f), new Vector3(0.55f, 1.3f, 11.5f), new Color("#7A5232"));
                CreateSolidBox(parent, "ArenaFenceNorth", new Vector3(0.0f, 0.65f, -7.2f), new Vector3(13.6f, 1.3f, 0.55f), new Color("#7A5232"));
            },
            buildTier2: parent =>
            {
                // Tier 2 Evolution: Colosseum stone pillars & crimson Boss Rush champion banners!
                CreateSolidBox(parent, "Tier2PillarNW", new Vector3(-6.4f, 2.5f, -6.8f), new Vector3(1.2f, 5.0f, 1.2f), new Color("#8E8578"));
                CreateSolidBox(parent, "Tier2PillarNE", new Vector3(6.4f, 2.5f, -6.8f), new Vector3(1.2f, 5.0f, 1.2f), new Color("#8E8578"));
                CreateDecorativeSlab(parent, "Tier2BannerW", new Vector3(-6.4f, 3.2f, -6.1f), new Vector3(0.95f, 2.4f, 0.18f), new Color("#C43B2E"), emission: new Color("#F06236"), emissionEnergy: 0.45f);
                CreateDecorativeSlab(parent, "Tier2BannerE", new Vector3(6.4f, 3.2f, -6.1f), new Vector3(0.95f, 2.4f, 0.18f), new Color("#C43B2E"), emission: new Color("#F06236"), emissionEnergy: 0.45f);
            });

        // Standing Practice Golem challenger post right inside the Arena ring!
        AddInteractable(
            id: "haven_practice_golem_post",
            kind: InteractableKind.ArenaPost,
            position: new Vector3(0.0f, 0.10f, -26.8f),
            displayTitle: "Tactics Practice Golem & Boss Rush",
            actionLabel: "Open Combat Arena / Sparring Drill",
            spriteKey: "enemy_practice_golem",
            accentColor: new Color("#FF9E3D"),
            onInteract: _ =>
            {
                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                GameSession.Instance?.RequestOverlay("haven", "plot_arena");
            },
            heroVerbHint: "Live Combo/DPS Dummy • 3-Boss Rush (Tier 2)",
            radius: 3.8f);

        // 4. plot_respec_shrine (0, 0, 16)
        BuildPlotPad(
            plotId: "plot_respec_shrine",
            pos: _plotPositions["plot_respec_shrine"],
            accent: new Color("#A675FF"),
            buildTier1: parent =>
            {
                CreateDecorativeSlab(parent, "ShrineMarblePad", new Vector3(0.0f, 0.05f, 0.0f), new Vector3(9.5f, 0.10f, 7.6f), new Color("#A8A49B"));
                CreateSolidBox(parent, "ArchiveDesk", new Vector3(0.0f, 0.70f, 2.2f), new Vector3(4.2f, 1.4f, 1.3f), new Color("#525E7A"));
            },
            buildTier2: parent =>
            {
                // Tier 2 Evolution: Celestial astrolabe pillars & luminous violet-gold recalibration spire!
                CreateSolidBox(parent, "Tier2ArchivePillarW", new Vector3(-4.0f, 2.3f, 2.6f), new Vector3(0.95f, 4.6f, 0.95f), new Color("#D4CBB8"));
                CreateSolidBox(parent, "Tier2ArchivePillarE", new Vector3(4.0f, 2.3f, 2.6f), new Vector3(0.95f, 4.6f, 0.95f), new Color("#D4CBB8"));
                CreateDecorativeSlab(parent, "Tier2AstrolabeSpire", new Vector3(0.0f, 3.0f, 2.8f), new Vector3(1.1f, 1.1f, 1.1f), new Color("#B47AFF"), emission: new Color("#C48CFF"), emissionEnergy: 1.5f, yawDegrees: 45.0f);
                CreateWarmLight(parent, "Tier2ShrineGlow", new Vector3(0.0f, 3.2f, 2.0f), new Color("#C48CFF"), energy: 1.8f, range: 10.0f);
            });
    }

    private void BuildPlotPad(
        string plotId,
        Vector3 pos,
        Color accent,
        Action<Node3D> buildTier1,
        Action<Node3D> buildTier2)
    {
        var padRoot = new Node3D { Name = $"PlotVisual_{plotId}", Position = pos };
        GeometryRoot.AddChild(padRoot);

        var t1 = new Node3D { Name = "Tier1" };
        padRoot.AddChild(t1);
        buildTier1(t1);

        var t2 = new Node3D { Name = "Tier2", Visible = false };
        padRoot.AddChild(t2);
        buildTier2(t2);
        _plotTier2Visuals[plotId] = t2;

        // Interactable plot lectern positioned cleanly on the front edge of each plot pad
        Vector3 lecternOffset = plotId switch
        {
            "plot_arena" => new Vector3(0.0f, 0.0f, 4.2f),
            "plot_respec_shrine" => new Vector3(0.0f, 0.0f, -2.2f),
            _ => new Vector3(0.0f, 0.0f, 2.6f)
        };

        GameSession? session = GameSession.Instance;
        string title = session is { IsInitialized: true } && session.Db.HavenPlots.TryGetValue(plotId, out HavenPlotDefinition? def)
            ? def.Name
            : plotId;

        InteractableNode3D node = AddInteractable(
            id: plotId,
            kind: InteractableKind.HavenPlot,
            position: pos + lecternOffset,
            displayTitle: title,
            actionLabel: "Manage Plot",
            spriteKey: "marker",
            accentColor: accent,
            onInteract: _ =>
            {
                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                GameSession.Instance?.RequestOverlay("haven", plotId);
            },
            heroVerbHint: "Upgrade with Battle Ticks • Shop • Reassign Residents",
            radius: 3.4f,
            showBillboard: false);
        _plotNodes[plotId] = node;
    }

    private void BuildFourReassignableResidents()
    {
        string[] residentIds = ["resident_bram", "resident_tilli", "resident_corvo", "resident_sable"];
        Color[] colors = [new("#FF8A44"), new("#4AD6C6"), new("#F2C94C"), new("#B47AFF")];

        for (int i = 0; i < residentIds.Length; i++)
        {
            string resId = residentIds[i];
            InteractableNode3D node = AddInteractable(
                id: resId,
                kind: InteractableKind.HavenResident,
                position: new Vector3(-6.0f + (i * 4.0f), 0.0f, 4.0f),
                displayTitle: resId,
                actionLabel: "Reassign / Manage Plot",
                spriteKey: resId,
                accentColor: colors[i],
                onInteract: _ =>
                {
                    ProceduralAudioEngine.Instance?.PlayUiConfirm();
                    GameSession.Instance?.RequestOverlay("haven", "plot_forge");
                },
                radius: 2.9f);
            _residentNodes[resId] = node;
        }
    }

    private void BuildMentorInnAndGates()
    {
        // Mentor Halda Stone-Beam ("mentor_halda") overlooking Haven Square
        _haldaMentorNode = AddInteractable(
            id: "mentor_halda",
            kind: InteractableKind.MentorNpc,
            position: new Vector3(-5.2f, 0.0f, -1.2f),
            displayTitle: "Halda Stone-Beam (Mentor)",
            actionLabel: "Speak with Mentor",
            spriteKey: "mentor_halda",
            accentColor: new Color("#E07E50"),
            onInteract: _ => InteractWithMentor("mentor_halda"),
            heroVerbHint: "Haven Architect • Creed: Sure-Eye Forge",
            radius: 3.2f);

        // Archivist Orlo ("npc_respec_keeper") beside the Respec Shrine
        AddInteractable(
            id: "npc_respec_keeper",
            kind: InteractableKind.MentorNpc,
            position: new Vector3(4.5f, 0.0f, 13.5f),
            displayTitle: "Archivist Orlo",
            actionLabel: "Mentor Growth Respec & Archive",
            spriteKey: "npc_respec_keeper",
            accentColor: new Color("#C8A8FF"),
            onInteract: _ =>
            {
                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                GameSession.Instance?.RequestOverlay("haven", "plot_respec_shrine");
            },
            heroVerbHint: "Growth Recalibration (Tier 2) • Codex Archive",
            radius: 3.2f);

        // Distinct Sanctuary Inn Rest Hearth (clearly cures KO Exhaustion unlike Field Campfire!)
        Vector3 innPos = new(-8.2f, 0.0f, 13.2f);
        CreateDecorativeSlab(GeometryRoot, "InnHearthPavilion", innPos + new Vector3(0.0f, 0.05f, 0.0f), new Vector3(4.4f, 0.10f, 3.8f), new Color("#9A8870"));
        CreateWarmLight(GeometryRoot, "InnSanctuaryLight", innPos + new Vector3(0.0f, 2.2f, 0.0f), new Color("#FFE08A"), energy: 2.2f, range: 9.5f);

        AddInteractable(
            id: "haven_sanctuary_inn",
            kind: InteractableKind.SanctuaryInn,
            position: innPos + new Vector3(0.0f, 0.10f, 0.0f),
            displayTitle: "Haven Sanctuary Inn Hearth",
            actionLabel: "Sanctuary Rest (Cures KO Exhaustion!)",
            spriteKey: "campfire",
            accentColor: new Color("#88F09C"),
            onInteract: n =>
            {
                GameSession? session = GameSession.Instance;
                if (session is null || !session.IsInitialized)
                {
                    return;
                }

                RestResult rest = session.RestAtInn();
                ProceduralAudioEngine.Instance?.PlayVictoryFanfare();
                SpawnFloatingWorldPopup(
                    n.GlobalPosition + new Vector3(0.0f, 2.0f, 0.0f),
                    $"★ SANCTUARY REST!\nHP/AP 100% • Strain 0% • KO Exhaustion -{rest.TotalExhaustionStacksCleared}",
                    new Color("#88F09C"));
                RefreshWorldState();
            },
            heroVerbHint: "Full HP/AP • Purge Strain • Cures KO Exhaustion",
            radius: 3.5f);

        // World Map Gate Board in Plaza
        CreateSolidBox(GeometryRoot, "HavenMapPost", new Vector3(8.0f, 0.85f, 5.5f), new Vector3(0.32f, 1.7f, 0.32f), new Color("#754C28"));
        CreateSolidBox(GeometryRoot, "HavenMapBoard", new Vector3(8.0f, 1.55f, 5.5f), new Vector3(1.8f, 1.1f, 0.22f), new Color("#C8A878"));
        AddInteractable(
            id: "haven_world_map_gate",
            kind: InteractableKind.WorldMapBoard,
            position: new Vector3(8.0f, 0.0f, 5.5f),
            displayTitle: "Sunspire Reach World Map",
            actionLabel: "Open Illustrated World Map",
            spriteKey: "marker",
            accentColor: UiThemeFactory.AntiqueGoldBright,
            onInteract: _ =>
            {
                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                GameSession.Instance?.RequestOverlay("world_map", ZoneId);
            },
            heroVerbHint: "Fast-Travel • Adventure Chronicle",
            radius: 3.3f,
            showBillboard: false);

        // Eastern Frontier Gate back to Alderbrook Vale (zone_pastoral_valley)
        CreateSolidBox(GeometryRoot, "EastGatePillarN", new Vector3(22.5f, 1.9f, -2.8f), new Vector3(0.85f, 3.8f, 0.85f), new Color("#8A5B34"));
        CreateSolidBox(GeometryRoot, "EastGatePillarS", new Vector3(22.5f, 1.9f, 2.8f), new Vector3(0.85f, 3.8f, 0.85f), new Color("#8A5B34"));
        CreateDitherCutoutWall(GeometryRoot, "EastGateLintel", new Vector3(22.5f, 3.8f, 0.0f), new Vector3(0.95f, 0.9f, 6.8f), new Color("#A67244"), cutoutRadius: 3.0f, withCollision: false);

        AddInteractable(
            id: "gate_haven_to_valley",
            kind: InteractableKind.ZoneGate,
            position: new Vector3(21.2f, 0.0f, 0.0f),
            displayTitle: "Eastern Road -> Alderbrook Vale",
            actionLabel: "Travel to Pastoral Valley",
            spriteKey: "marker",
            accentColor: new Color("#82E67C"),
            onInteract: _ =>
            {
                ProceduralAudioEngine.Instance?.PlayUiConfirm();
                GameSession.Instance?.TravelToZone(MicroContinentEngine.ValleyZoneId, viaFastTravelMap: false, spawnPoint: "from_haven");
            },
            heroVerbHint: "Register 1 • Campfire • Fishing • Ruins Gate",
            radius: 3.6f,
            showBillboard: false);
    }

    private static Vector3 GetResidentOffsetForPlot(string plotId, int slotIndex)
    {
        float sideSpread = (slotIndex % 2 == 0 ? -1.0f : 1.0f) * (2.6f + ((slotIndex / 2) * 1.6f));
        return plotId switch
        {
            "plot_arena" => new Vector3(sideSpread * 1.4f, 0.0f, 3.6f),
            "plot_respec_shrine" => new Vector3(sideSpread * 1.1f, 0.0f, -0.8f),
            _ => new Vector3(sideSpread, 0.0f, 0.8f)
        };
    }
}
