using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.Rng;
using Dracokith.Core.World;

namespace Dracokith.E2E.CoreProbe;

internal static class Program
{
    private static readonly Assembly CoreAsm = typeof(GameState).Assembly;

    private static readonly string[] CanonicalFlagNames =
    [
        "BasicCombat", "HeroSkills", "ScanCodex", "ElementalCombos",
        "DragonLoom", "Formations", "KithResonance", "ReserveLanes",
        "CampfireLoops", "MentorsCodex", "HavenHub", "FastTravel", "CozyLoops"
    ];

    private static readonly string[] CanonicalBeatIds =
    [
        "beat_00_valley_arrival",
        "beat_01_recruit_torin",
        "beat_02_recruit_lyra_loom",
        "beat_03_recruit_brenna_reserve",
        "beat_04_recruit_juno",
        "beat_05_recruit_nyssa_bond"
    ];

    private static readonly string[] CanonicalZones =
    [
        "zone_pastoral_valley",
        "zone_frontier_haven",
        "zone_ancient_ruins"
    ];

    public static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("Usage: CoreProbe <data_dir> <out_json> <cache_dir>");
            return 2;
        }

        string dataDir = Path.GetFullPath(args[0]);
        string outJson = Path.GetFullPath(args[1]);
        string cacheDir = Path.GetFullPath(args[2]);

        var report = new Dictionary<string, object?>
        {
            ["data_dir"] = dataDir,
            ["generated_utc"] = DateTimeOffset.UtcNow.ToString("O")
        };

        BalanceDatabase? db = null;
        report["balance_data"] = RunSafe(() =>
        {
            db = BalanceDataLoader.LoadFromDirectory(dataDir);
            var storyBeats = GetStoryBeatsFromDatabase(db);
            var beatIds = storyBeats.Select(b => GetStringProp(b, "Id") ?? "").ToList();
            return new Dictionary<string, object?>
            {
                ["loaded"] = true,
                ["hero_count"] = db.Heroes.Count,
                ["skill_count"] = db.Skills.Count,
                ["enemy_count"] = db.Enemies.Count,
                ["encounter_pack_count"] = db.EncounterPacks.Count,
                ["has_pack_valley_scout"] = db.EncounterPacks.ContainsKey("pack_valley_scout"),
                ["zone_count"] = db.Zones.Count,
                ["mentor_count"] = db.Mentors.Count,
                ["story_beat_count"] = storyBeats.Count,
                ["story_beat_ids"] = beatIds,
                ["has_all_canonical_beats"] = CanonicalBeatIds.All(id => beatIds.Contains(id, StringComparer.Ordinal))
            };
        });

        if (db is null)
        {
            WriteReport(outJson, report);
            return 1;
        }

        report["canonical_symbols"] = RunSafe(() => ProbeCanonicalSymbols());
        report["story_campaign_vs_sandbox"] = RunSafe(() => ProbeStoryCampaignVsSandbox(db));
        report["party_sizes_1_to_6"] = RunSafe(() => ProbePartySizes1To6(db));
        report["slot_swaps_and_normalization"] = RunSafe(() => ProbeSlotSwapsAndNormalization(db));
        report["emergency_vault"] = RunSafe(() => ProbeEmergencyVault(db));
        report["unrecruited_hero_isolation"] = RunSafe(() => ProbeUnrecruitedHeroIsolation(db));
        report["six_stage_recruitment"] = RunSafe(() => ProbeSixStageRecruitment(db));
        report["mechanic_and_zone_guardrails"] = RunSafe(() => ProbeMechanicAndZoneGuardrails(db));
        report["strain_and_combos"] = RunSafe(() => ProbeStrainAndCombos(db));
        report["aspect_loom"] = RunSafe(() => ProbeAspectLoom(db));
        report["world_camp_and_stage_jump"] = RunSafe(() => ProbeWorldCampAndStageJump(db));
        report["saves_and_hot_reload"] = RunSafe(() => ProbeSavesAndHotReload(db, dataDir, cacheDir));

        WriteReport(outJson, report);
        return 0;
    }

    private static void WriteReport(string outJson, Dictionary<string, object?> report)
    {
        string? dir = Path.GetDirectoryName(outJson);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string serialized = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(outJson, serialized);
    }

    private static Dictionary<string, object?> RunSafe(Func<Dictionary<string, object?>> fn)
    {
        try
        {
            var res = fn();
            res["ok"] = true;
            return res;
        }
        catch (Exception ex)
        {
            Exception root = ex is TargetInvocationException tie && tie.InnerException is not null ? tie.InnerException : ex;
            return new Dictionary<string, object?>
            {
                ["ok"] = false,
                ["error_type"] = root.GetType().FullName,
                ["error"] = root.Message
            };
        }
    }

    // -------------------------------------------------------------------------
    // Reflection Helpers (Zero Compile-Time Coupling to Uncontracted Signatures)
    // -------------------------------------------------------------------------

    private static Type? FindCoreType(string fullName) => CoreAsm.GetType(fullName, throwOnError: false);

    private static object? InvokeBestMatch(Type? type, object? instance, string methodName, params object?[] prefixArgs)
    {
        if (type is null)
        {
            throw new MissingMemberException($"Type missing for method '{methodName}'.");
        }

        BindingFlags flags = BindingFlags.Public | (instance is null ? BindingFlags.Static : BindingFlags.Instance);
        MethodInfo[] candidates = type.GetMethods(flags)
            .Where(m => string.Equals(m.Name, methodName, StringComparison.Ordinal))
            .ToArray();

        if (candidates.Length == 0)
        {
            throw new MissingMethodException(type.FullName, methodName);
        }

        MethodInfo? best = null;
        object?[]? bestArgs = null;
        int bestParamCount = int.MaxValue;

        foreach (MethodInfo m in candidates)
        {
            ParameterInfo[] ps = m.GetParameters();
            if (ps.Length < prefixArgs.Length)
            {
                continue;
            }

            bool match = true;
            var callArgs = new object?[ps.Length];

            for (int i = 0; i < prefixArgs.Length; i++)
            {
                object? arg = prefixArgs[i];
                Type pType = ps[i].ParameterType;
                if (arg is null)
                {
                    if (pType.IsValueType && Nullable.GetUnderlyingType(pType) is null)
                    {
                        match = false;
                        break;
                    }
                    callArgs[i] = null;
                }
                else if (pType.IsInstanceOfType(arg))
                {
                    callArgs[i] = arg;
                }
                else if (pType.IsEnum && arg is string enumStr && TryParseEnum(pType, enumStr, out object? parsedEnum))
                {
                    callArgs[i] = parsedEnum;
                }
                else
                {
                    match = false;
                    break;
                }
            }

            if (!match)
            {
                continue;
            }

            for (int i = prefixArgs.Length; i < ps.Length; i++)
            {
                if (ps[i].HasDefaultValue)
                {
                    callArgs[i] = ps[i].DefaultValue;
                }
                else
                {
                    match = false;
                    break;
                }
            }

            if (match && ps.Length < bestParamCount)
            {
                best = m;
                bestArgs = callArgs;
                bestParamCount = ps.Length;
            }
        }

        if (best is null || bestArgs is null)
        {
            throw new MissingMethodException(
                $"{type.FullName}.{methodName} matching {prefixArgs.Length} prefix arg(s) not found.");
        }

        return best.Invoke(instance, bestArgs);
    }

    private static bool TryParseEnum(Type enumType, string value, out object? parsed)
    {
        if (Enum.TryParse(enumType, value, ignoreCase: true, out parsed))
        {
            return true;
        }
        string compact = value.Replace("_", "");
        return Enum.TryParse(enumType, compact, ignoreCase: true, out parsed);
    }

    private static object? GetProp(object? target, params string[] names)
    {
        if (target is null) return null;
        Type t = target.GetType();
        foreach (string n in names)
        {
            PropertyInfo? p = t.GetProperty(n, BindingFlags.Public | BindingFlags.Instance);
            if (p is not null) return p.GetValue(target);
            FieldInfo? f = t.GetField(n, BindingFlags.Public | BindingFlags.Instance);
            if (f is not null) return f.GetValue(target);
        }
        return null;
    }

    private static string? GetStringProp(object? target, params string[] names) =>
        GetProp(target, names)?.ToString();

    private static bool? GetBoolProp(object? target, params string[] names)
    {
        object? v = GetProp(target, names);
        return v is bool b ? b : null;
    }

    private static List<object> GetStoryBeatsFromDatabase(BalanceDatabase db)
    {
        var result = new List<object>();
        object? raw = GetProp(db, "StoryBeats", "StoryBeatsOrdered", "OrderedStoryBeats");
        if (raw is null)
        {
            object? worldFile = GetProp(db, "WorldSliceFile");
            raw = GetProp(worldFile, "StoryBeats");
        }
        if (raw is IDictionary dict)
        {
            foreach (DictionaryEntry entry in dict)
            {
                if (entry.Value is not null) result.Add(entry.Value);
            }
        }
        else if (raw is IEnumerable enumerable)
        {
            foreach (object? item in enumerable)
            {
                if (item is not null) result.Add(item);
            }
        }
        return result
            .OrderBy(b => GetProp(b, "StageIndex") is int si ? si : 999)
            .ThenBy(b => GetStringProp(b, "Id") ?? "", StringComparer.Ordinal)
            .ToList();
    }

    private static GameState CreateCampaign(BalanceDatabase db, DifficultyPreset difficulty = DifficultyPreset.Normal)
    {
        object? created;
        try
        {
            created = InvokeBestMatch(typeof(GameState), null, "CreateStoryCampaignStart", db, difficulty);
        }
        catch (MissingMethodException)
        {
            created = InvokeBestMatch(typeof(GameState), null, "CreateStoryCampaignStart", db);
            if (created is GameState fallbackState)
            {
                fallbackState.DifficultyPreset = difficulty;
            }
        }
        return created as GameState ?? throw new InvalidOperationException("CreateStoryCampaignStart returned null.");
    }

    private static bool HasFeatureFlag(GameState game, string flagValue)
    {
        object? prog = GetProp(game, "Progression");
        if (prog is null) return false;
        object? res = InvokeBestMatch(prog.GetType(), prog, "HasFeature", flagValue);
        return res is bool b && b;
    }

    private static Dictionary<string, bool> CaptureAllFeatureFlags(GameState game)
    {
        var map = new Dictionary<string, bool>(StringComparer.Ordinal);
        Type? flagsType = FindCoreType("Dracokith.Core.Models.CanonicalFeatureFlags");
        if (flagsType is null) return map;

        foreach (string name in CanonicalFlagNames)
        {
            FieldInfo? f = flagsType.GetField(name, BindingFlags.Public | BindingFlags.Static);
            if (f?.GetRawConstantValue() is string val)
            {
                map[val] = HasFeatureFlag(game, val);
            }
        }
        return map;
    }

    private static bool IsZoneAccessible(GameState game, BalanceDatabase db, string zoneId)
    {
        Type? eng = FindCoreType("Dracokith.Core.Progression.StoryProgressionEngine");
        object? res = InvokeBestMatch(eng, null, "IsZoneAccessible", game, db, zoneId);
        return res is bool b && b;
    }

    private static void AdvanceStage(GameState game, BalanceDatabase db, int stage)
    {
        Type? eng = FindCoreType("Dracokith.Core.Progression.StoryProgressionEngine");
        InvokeBestMatch(eng, null, "AdvanceToStoryStage", game, db, stage);
    }

    private static void UnlockAllProgression(GameState game, BalanceDatabase db)
    {
        Type? eng = FindCoreType("Dracokith.Core.Progression.StoryProgressionEngine");
        InvokeBestMatch(eng, null, "UnlockAllCampaignProgression", game, db);
    }

    private static object? RecruitHero(GameState game, BalanceDatabase db, string heroId, int? levelOverride = null)
    {
        Type? eng = FindCoreType("Dracokith.Core.Progression.StoryProgressionEngine");
        if (levelOverride.HasValue)
        {
            return InvokeBestMatch(eng, null, "RecruitHero", game, db, heroId, levelOverride);
        }
        return InvokeBestMatch(eng, null, "RecruitHero", game, db, heroId);
    }

    private static object? CompleteBeat(GameState game, BalanceDatabase db, string beatId)
    {
        Type? eng = FindCoreType("Dracokith.Core.Progression.StoryProgressionEngine");
        return InvokeBestMatch(eng, null, "CompleteStoryBeat", game, db, beatId);
    }

    private static List<string> EvaluatePendingBeatIds(GameState game, BalanceDatabase db, string triggerName, string? targetId)
    {
        Type? eng = FindCoreType("Dracokith.Core.Progression.StoryProgressionEngine");
        Type? trigType = FindCoreType("Dracokith.Core.Models.StoryBeatTriggerType");
        if (trigType is null || !TryParseEnum(trigType, triggerName, out object? trigVal) || trigVal is null)
        {
            throw new MissingMemberException($"StoryBeatTriggerType.{triggerName} missing.");
        }
        object? raw = InvokeBestMatch(eng, null, "EvaluatePendingStoryBeats", game, db, trigVal, targetId);
        var ids = new List<string>();
        if (raw is IEnumerable seq)
        {
            foreach (object? item in seq)
            {
                string? id = GetStringProp(item, "Id");
                if (!string.IsNullOrWhiteSpace(id)) ids.Add(id);
            }
        }
        return ids;
    }

    private static bool PartyHasHero(PartyState party, string heroId)
    {
        object? res = InvokeBestMatch(typeof(PartyState), party, "HasHero", heroId);
        return res is bool b && b;
    }

    private static int PartyGetHeroSlot(PartyState party, string heroId)
    {
        object? res = InvokeBestMatch(typeof(PartyState), party, "GetHeroSlotIndex", heroId);
        return res is int idx ? idx : -99;
    }

    private static void PartyEnsureNormalized(PartyState party)
    {
        InvokeBestMatch(typeof(PartyState), party, "EnsureSlotArraysNormalized");
    }

    private static string? GetStartModeName(GameState game)
    {
        object? prog = GetProp(game, "Progression");
        return GetStringProp(prog, "StartMode", "Mode");
    }

    private static List<string> GetCompletedBeatIds(GameState game)
    {
        object? prog = GetProp(game, "Progression");
        object? raw = GetProp(prog, "CompletedBeatIds", "CompletedStoryBeatIds");
        var list = new List<string>();
        if (raw is IEnumerable seq)
        {
            foreach (object? item in seq)
            {
                if (item is string s) list.Add(s);
            }
        }
        return list.OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 1: Canonical Symbols
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbeCanonicalSymbols()
    {
        Type? startModeType = FindCoreType("Dracokith.Core.Models.GameStartMode");
        Type? triggerType = FindCoreType("Dracokith.Core.Models.StoryBeatTriggerType");
        Type? flagsType = FindCoreType("Dracokith.Core.Models.CanonicalFeatureFlags");
        Type? engType = FindCoreType("Dracokith.Core.Progression.StoryProgressionEngine");

        var flags = new Dictionary<string, string>(StringComparer.Ordinal);
        if (flagsType is not null)
        {
            foreach (FieldInfo f in flagsType.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (f.IsLiteral && f.FieldType == typeof(string) && f.GetRawConstantValue() is string val)
                {
                    flags[f.Name] = val;
                }
            }
        }

        FieldInfo? emptySlotField = typeof(PartyState).GetField("EmptySlot", BindingFlags.Public | BindingFlags.Static);
        int? emptySlotVal = emptySlotField?.GetRawConstantValue() is int iv ? iv : null;

        string[] expectedEngMethods =
        [
            "RecruitHero", "EvaluatePendingStoryBeats", "CompleteStoryBeat",
            "GetCurrentObjective", "IsZoneAccessible", "AdvanceToStoryStage",
            "UnlockAllCampaignProgression"
        ];
        var engMethodsPresent = expectedEngMethods.ToDictionary(
            m => m,
            m => engType?.GetMethods(BindingFlags.Public | BindingFlags.Static).Any(mi => mi.Name == m) == true
        );

        string[] expectedPartyMethods =
        [
            "HasHero", "GetHeroSlotIndex", "EnsureSlotArraysNormalized", "AssignHeroToFirstOpenSlot"
        ];
        var partyMethodsPresent = expectedPartyMethods.ToDictionary(
            m => m,
            m => typeof(PartyState).GetMethods(BindingFlags.Public | BindingFlags.Instance).Any(mi => mi.Name == m)
        );

        return new Dictionary<string, object?>
        {
            ["game_start_mode_values"] = startModeType is not null ? Enum.GetNames(startModeType).ToList() : new List<string>(),
            ["story_beat_trigger_values"] = triggerType is not null ? Enum.GetNames(triggerType).ToList() : new List<string>(),
            ["canonical_feature_flags"] = flags,
            ["party_empty_slot"] = emptySlotVal,
            ["has_gamestate_progression_prop"] = typeof(GameState).GetProperty("Progression") is not null,
            ["has_create_story_campaign_start"] = typeof(GameState).GetMethods(BindingFlags.Public | BindingFlags.Static).Any(m => m.Name == "CreateStoryCampaignStart"),
            ["story_progression_engine_methods"] = engMethodsPresent,
            ["party_state_methods"] = partyMethodsPresent
        };
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 2: StoryCampaign vs VerticalSliceSandbox
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbeStoryCampaignVsSandbox(BalanceDatabase db)
    {
        GameState campaign = CreateCampaign(db);
        GameState sandbox = GameState.CreateVerticalSliceDefault(db);

        return new Dictionary<string, object?>
        {
            ["campaign"] = new Dictionary<string, object?>
            {
                ["start_mode"] = GetStartModeName(campaign),
                ["party_count"] = campaign.Party.Heroes.Count,
                ["hero_ids"] = campaign.Party.Heroes.Select(h => h.HeroId).ToList(),
                ["kael_level"] = campaign.Party.GetHero("hero_kael")?.Level,
                ["front_indices"] = campaign.Party.FrontIndices.ToList(),
                ["back_indices"] = campaign.Party.BackIndices.ToList(),
                ["features"] = CaptureAllFeatureFlags(campaign),
                ["zones_accessible"] = CanonicalZones.ToDictionary(z => z, z => IsZoneAccessible(campaign, db, z)),
                ["unknown_zone_accessible"] = IsZoneAccessible(campaign, db, "zone_nonexistent")
            },
            ["sandbox"] = new Dictionary<string, object?>
            {
                ["start_mode"] = GetStartModeName(sandbox),
                ["party_count"] = sandbox.Party.Heroes.Count,
                ["hero_ids"] = sandbox.Party.Heroes.Select(h => h.HeroId).ToList(),
                ["levels"] = sandbox.Party.Heroes.Select(h => h.Level).ToList(),
                ["front_indices"] = sandbox.Party.FrontIndices.ToList(),
                ["back_indices"] = sandbox.Party.BackIndices.ToList(),
                ["features"] = CaptureAllFeatureFlags(sandbox),
                ["zones_accessible"] = CanonicalZones.ToDictionary(z => z, z => IsZoneAccessible(sandbox, db, z))
            }
        };
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 3: Party Sizes 1..6 Combat & Solo Kael Victory Log Check
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbePartySizes1To6(BalanceDatabase db)
    {
        var sizes = new Dictionary<string, object?>();
        for (int size = 1; size <= 6; size++)
        {
            GameState game = CreateCampaign(db);
            if (size > 1)
            {
                AdvanceStage(game, db, size - 1);
            }

            var engine = new CombatEngine(db, new NeutralDeterministicRng(0.5));
            string packId = size == 1 && db.EncounterPacks.ContainsKey("pack_valley_scout")
                ? "pack_valley_scout"
                : "pack_valley_boars";

            CombatState combat = engine.StartBattle(game, packId);
            for (int slot = 0; slot < 3; slot++)
            {
                CombatantState? hero = FormationRules.GetHeroAtSlot(combat, slot);
                if (hero is not null && hero.IsAlive)
                {
                    engine.QueueFrontOrder(game, combat, slot, new CombatOrder
                    {
                        ActionType = CombatActionType.Attack,
                        TargetIndex = 0
                    });
                }
            }

            RoundExecutionResult roundRes = engine.ExecuteRound(game, combat);
            var aggro = FormationRules.GetAggroProbabilities(combat.ActiveFormation, combat.Heroes);
            double aggroSum = aggro.Sum(a => a.Probability);

            sizes[size.ToString()] = new Dictionary<string, object?>
            {
                ["party_count"] = game.Party.Heroes.Count,
                ["front_len"] = game.Party.FrontIndices.Length,
                ["back_len"] = game.Party.BackIndices.Length,
                ["front_indices"] = game.Party.FrontIndices.ToList(),
                ["back_indices"] = game.Party.BackIndices.ToList(),
                ["vacant_slot_count"] = game.Party.FrontIndices.Count(x => x == -1) + game.Party.BackIndices.Count(x => x == -1),
                ["round_completed"] = roundRes.CompletedRoundNumber,
                ["outcome_after_r1"] = roundRes.Outcome.ToString(),
                ["aggro_sum"] = Math.Round(aggroSum, 6)
            };
        }

        // Full Solo Kael battle vs pack_valley_scout to Victory
        GameState soloGame = CreateCampaign(db);
        bool canInstantClearScout = MicroContinentEngine.CanInstantFieldClear(soloGame, db, "pack_valley_scout");
        var soloEngine = new CombatEngine(db, new NeutralDeterministicRng(0.5));
        CombatState soloCombat = soloEngine.StartBattle(soloGame, "pack_valley_scout");

        RoundExecutionResult? lastRes = null;
        int safety = 0;
        while (soloCombat.Outcome == CombatOutcome.Ongoing && safety < 15)
        {
            safety++;
            int targetIdx = soloCombat.Enemies.FindIndex(e => e.IsAlive);
            if (targetIdx < 0) break;
            soloEngine.QueueFrontOrder(soloGame, soloCombat, 0, new CombatOrder
            {
                ActionType = CombatActionType.Skill,
                SkillId = "skill_kael_ember_cut",
                TargetIndex = targetIdx
            });
            lastRes = soloEngine.ExecuteRound(soloGame, soloCombat);
        }

        List<string> logMessages = soloCombat.RoundLog.Select(e => e.Message).ToList();
        List<string> allTelemetrySummaries = soloGame.Telemetry.Entries
            .Select(e => e.Summary)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();
        List<string> combatSummaryEntries = soloGame.Telemetry.Entries
            .Where(e => e.EventType == TelemetryEventType.CombatSummary && !string.IsNullOrWhiteSpace(e.Summary))
            .Select(e => e.Summary)
            .ToList();
        string victorySummary = combatSummaryEntries
            .LastOrDefault(s => s.Contains("Victory", StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
        bool hasVictorySummary = !string.IsNullOrWhiteSpace(victorySummary);
        bool victoryReflectsSingleHero = victorySummary.Contains("1 hero", StringComparison.OrdinalIgnoreCase);
        bool victoryMentionsAll6 = logMessages
            .Concat(allTelemetrySummaries)
            .Any(m => m.Contains("(all 6)", StringComparison.OrdinalIgnoreCase));

        return new Dictionary<string, object?>
        {
            ["by_size"] = sizes,
            ["solo_kael_vs_scout"] = new Dictionary<string, object?>
            {
                ["can_instant_field_clear"] = canInstantClearScout,
                ["outcome"] = soloCombat.Outcome.ToString(),
                ["rounds"] = lastRes?.CompletedRoundNumber ?? soloCombat.RoundNumber,
                ["has_victory_summary"] = hasVictorySummary,
                ["victory_summary"] = victorySummary,
                ["victory_reflects_single_hero"] = victoryReflectsSingleHero,
                ["victory_mentions_all_6"] = victoryMentionsAll6,
                ["victory_log_tail"] = combatSummaryEntries.Concat(logMessages.TakeLast(5)).ToList()
            }
        };
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 4: Slot Swaps, Empty-Front Guard & Normalization
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbeSlotSwapsAndNormalization(BalanceDatabase db)
    {
        var engine = new CombatEngine(db, new NeutralDeterministicRng(0.5));

        // 1. Solo Kael (Stage 0) empty-front guard + empty-to-empty + OOB + empty slot queue
        GameState g0 = CreateCampaign(db);
        CombatState c0 = engine.StartBattle(g0, "pack_valley_scout");
        bool soloCanSwapFrontToEmptyBack = FormationRules.CanSwapSlots(c0, 0, 3);
        bool soloTrySwapFrontToEmptyBack = FormationRules.TrySwapSlots(c0, 0, 3);
        int kaelSlotAfterRejectedSwap = c0.Heroes[0].SlotIndex;

        bool emptyToEmptyCanSwap = FormationRules.CanSwapSlots(c0, 1, 4);
        bool emptyToEmptyTrySwap = FormationRules.TrySwapSlots(c0, 1, 4);
        bool sameSlotCanSwap = FormationRules.CanSwapSlots(c0, 0, 0);
        bool negSlotCanSwap = FormationRules.CanSwapSlots(c0, -1, 0);
        bool oob6CanSwap = FormationRules.CanSwapSlots(c0, 0, 6);
        bool oob99CanSwap = FormationRules.CanSwapSlots(c0, 0, 99);

        OrderQueueResult emptyFrontSlotOrder = engine.QueueFrontOrder(g0, c0, 1, new CombatOrder
        {
            ActionType = CombatActionType.Attack,
            TargetIndex = 0
        });

        // 2. Stage 1 (2 heroes: Front [0, 1, -1], Back [-1, -1, -1], feature_reserve_lanes LOCKED):
        //    Hero<->empty Front swap (1 <-> 2) succeeds, while Back-Row swap (2 <-> 3) MUST be blocked!
        GameState g1 = CreateCampaign(db);
        AdvanceStage(g1, db, 1);
        CombatState c1 = engine.StartBattle(g1, "pack_valley_boars");
        bool duoCanSwapHeroToEmptyFront = FormationRules.CanSwapSlots(c1, 1, 2);
        bool duoTrySwapHeroToEmptyFront = FormationRules.TrySwapSlots(c1, 1, 2);
        bool duoBackSwapBlockedWhenReserveLocked = !FormationRules.CanSwapSlots(c1, 2, 3)
            && !FormationRules.TrySwapSlots(c1, 2, 3);

        // 3. Stage 3 (4 heroes: Front [0,1,2], Back [3,-1,-1], feature_reserve_lanes UNLOCKED):
        //    (a) Hero<->empty Back-Row swap (2 <-> 4) succeeds leaving 2 living Front heroes.
        //    (b) Genuine empty-Front-Row guard (NOT short-circuited by !IsReserveLanesAllowed):
        //        KO Front Slot 1 so ONLY Slot 0 is alive in Front while Back Slot 5 is empty (-1),
        //        and verify CanSwapSlots(c3Empty, 0, 5) == false & TrySwapSlots(c3Empty, 0, 5) == false!
        GameState g3Empty = CreateCampaign(db);
        AdvanceStage(g3Empty, db, 3);
        CombatState c3Empty = engine.StartBattle(g3Empty, "pack_valley_boars");
        bool stage3ReserveLanesAllowed = c3Empty.IsReserveLanesAllowed;
        bool stage3CanSwapHeroToEmptyBack = FormationRules.CanSwapSlots(c3Empty, 2, 4);
        bool stage3TrySwapHeroToEmptyBack = FormationRules.TrySwapSlots(c3Empty, 2, 4);
        c3Empty.Heroes[1].CurrentHp = 0; // Front now has ONLY Slot 0 alive; Back Slot 5 is -1 empty
        bool lastFrontHeroBlockedFromEmptyBack = !FormationRules.CanSwapSlots(c3Empty, 0, 5)
            && !FormationRules.TrySwapSlots(c3Empty, 0, 5)
            && c3Empty.FrontIndices[0] == 0
            && c3Empty.Heroes[0].SlotIndex == 0;

        // 4. Stage 3 inline Phase-0 CombatEngine.SwapSlots(c3, 0, 3) 0 AP cost
        GameState g3 = CreateCampaign(db);
        AdvanceStage(g3, db, 3);
        CombatState c3 = engine.StartBattle(g3, "pack_valley_boars");
        int apBeforeSwap = c3.Heroes[0].CurrentAp;
        bool stage3InlineSwapOk = engine.SwapSlots(c3, 0, 3);
        int apAfterSwap = c3.Heroes[0].CurrentAp;
        string phaseAfterSwap = c3.Phase.ToString();
        int front0HeroIdxAfterSwap = c3.FrontIndices[0];
        int back0HeroIdxAfterSwap = c3.BackIndices[0];

        // 4. Out-of-combat PartyState swap persistence & empty-front guard
        GameState gOut = CreateCampaign(db);
        AdvanceStage(gOut, db, 3);
        int origF0 = gOut.Party.FrontIndices[0];
        int origB0 = gOut.Party.BackIndices[0];
        gOut.Party.FrontIndices[0] = origB0;
        gOut.Party.BackIndices[0] = origF0;
        PartyEnsureNormalized(gOut.Party);
        bool outOfCombatSwapPersisted = gOut.Party.FrontIndices[0] == origB0 && gOut.Party.BackIndices[0] == origF0;

        // Corrupt solo party with empty front row and verify EnsureSlotArraysNormalized repairs it cleanly
        GameState gRepair = CreateCampaign(db);
        AdvanceStage(gRepair, db, 2); // 3 heroes
        gRepair.Party.FrontIndices = [0, 0, 99, 5]; // duplicate, OOB, oversized
        gRepair.Party.BackIndices = [1]; // short
        PartyEnsureNormalized(gRepair.Party);
        int[] repairedFront = gRepair.Party.FrontIndices.ToArray();
        int[] repairedBack = gRepair.Party.BackIndices.ToArray();
        int[] allNonEmpty = repairedFront.Concat(repairedBack).Where(x => x != -1).ToArray();
        bool repairUniqueAndComplete = repairedFront.Length == 3
            && repairedBack.Length == 3
            && allNonEmpty.Length == 3
            && allNonEmpty.Distinct().Count() == 3
            && allNonEmpty.All(x => x >= 0 && x < 3);

        // Out-of-combat empty front repair (move sole hero to back, normalize -> must restore to front!)
        GameState gSoloNorm = CreateCampaign(db);
        gSoloNorm.Party.FrontIndices = [-1, -1, -1];
        gSoloNorm.Party.BackIndices = [0, -1, -1];
        PartyEnsureNormalized(gSoloNorm.Party);
        bool soloEmptyFrontRepaired = gSoloNorm.Party.FrontIndices.Any(x => x == 0);

        return new Dictionary<string, object?>
        {
            ["solo_can_swap_front_to_empty_back"] = soloCanSwapFrontToEmptyBack,
            ["solo_try_swap_front_to_empty_back"] = soloTrySwapFrontToEmptyBack,
            ["kael_slot_after_rejected_swap"] = kaelSlotAfterRejectedSwap,
            ["empty_to_empty_can_swap"] = emptyToEmptyCanSwap,
            ["empty_to_empty_try_swap"] = emptyToEmptyTrySwap,
            ["same_slot_can_swap"] = sameSlotCanSwap,
            ["neg_slot_can_swap"] = negSlotCanSwap,
            ["oob_6_can_swap"] = oob6CanSwap,
            ["oob_99_can_swap"] = oob99CanSwap,
            ["empty_front_slot_order_success"] = emptyFrontSlotOrder.Success,
            ["duo_can_swap_hero_to_empty_front"] = duoCanSwapHeroToEmptyFront,
            ["duo_try_swap_hero_to_empty_front"] = duoTrySwapHeroToEmptyFront,
            ["duo_back_swap_blocked_when_reserve_locked"] = duoBackSwapBlockedWhenReserveLocked,
            ["stage3_reserve_lanes_allowed"] = stage3ReserveLanesAllowed,
            ["stage3_can_swap_hero_to_empty_back"] = stage3CanSwapHeroToEmptyBack,
            ["stage3_try_swap_hero_to_empty_back"] = stage3TrySwapHeroToEmptyBack,
            ["last_front_hero_blocked_from_empty_back"] = lastFrontHeroBlockedFromEmptyBack,
            ["stage3_inline_swap_ok"] = stage3InlineSwapOk,
            ["stage3_inline_swap_zero_ap"] = apBeforeSwap == apAfterSwap,
            ["stage3_phase_after_swap"] = phaseAfterSwap,
            ["stage3_front0_after_swap"] = front0HeroIdxAfterSwap,
            ["stage3_back0_after_swap"] = back0HeroIdxAfterSwap,
            ["out_of_combat_swap_persisted"] = outOfCombatSwapPersisted,
            ["repaired_front"] = repairedFront,
            ["repaired_back"] = repairedBack,
            ["repair_unique_and_complete"] = repairUniqueAndComplete,
            ["solo_empty_front_repaired"] = soloEmptyFrontRepaired
        };
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 5: Emergency Vault Boundaries (0, 1, 2, 3 Back-Row Reserves)
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbeEmergencyVault(BalanceDatabase db)
    {
        var results = new Dictionary<string, object?>();
        int[] partySizes = [1, 2, 3, 4, 5, 6];

        foreach (int size in partySizes)
        {
            GameState game = CreateCampaign(db);
            if (size > 1)
            {
                AdvanceStage(game, db, size - 1);
            }

            var engine = new CombatEngine(db, new NeutralDeterministicRng(0.5));
            CombatState combat = engine.StartBattle(game, "pack_valley_boars");

            // KO all Front-Row heroes
            for (int s = 0; s < 3; s++)
            {
                CombatantState? fh = FormationRules.GetHeroAtSlot(combat, s);
                if (fh is not null)
                {
                    fh.CurrentHp = 0;
                }
            }

            bool shouldVault = FormationRules.ShouldTriggerEmergencyVault(combat);
            int promotedCount = 0;
            bool allPromotedRattled = true;
            string? outcomeWhenNoVault = null;

            if (shouldVault)
            {
                IReadOnlyList<CombatantState> vaulted = FormationRules.ExecuteEmergencyVault(combat);
                promotedCount = vaulted.Count;
                allPromotedRattled = vaulted.All(h => h.HasStatus(StatusId.StatusRattled));
            }
            else
            {
                // Execute round so CombatEngine resolves clean Defeat without crashing
                RoundExecutionResult res = engine.ExecuteRound(game, combat);
                outcomeWhenNoVault = res.Outcome.ToString();
            }

            results[size.ToString()] = new Dictionary<string, object?>
            {
                ["expected_back_reserves"] = Math.Max(0, size - 3),
                ["should_trigger_vault"] = shouldVault,
                ["promoted_count"] = promotedCount,
                ["all_promoted_rattled"] = allPromotedRattled,
                ["outcome_when_no_vault"] = outcomeWhenNoVault,
                ["front_after"] = combat.FrontIndices.ToList(),
                ["back_after"] = combat.BackIndices.ToList()
            };
        }

        return results;
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 6: Unrecruited-Hero Isolation (Meals, Vignettes, Banter, Moral)
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbeUnrecruitedHeroIsolation(BalanceDatabase db)
    {
        // Stage 0 (Solo Kael): compute affinity total strictly after meal calls (zero cross-contamination)
        GameState g0 = CreateCampaign(db);
        var s0MealAwards = BondEngine.RecordFavoriteMealBond(g0, db, "meal_gilded_broth");
        var s0UnknownMeal = BondEngine.RecordFavoriteMealBond(g0, db, "meal_nonexistent_xyz");
        int s0UnrecruitedAffinityTotal = new[] { "hero_torin", "hero_lyra", "hero_brenna", "hero_juno", "hero_nyssa" }
            .Sum(id => g0.Bonds.GetAffinityScore(id));
        var s0Vignettes = BondEngine.GetAvailableVignettes(g0, db, hubId: null, includeSeen: true);
        var s0CampVignettes = BondEngine.GetAvailableVignettes(g0, db, hubId: "camp_alder_hearth", includeSeen: true);
        var s0Banter = BondEngine.GetAvailableCampfireBanter(g0, db, includeTriggered: true);

        // Stage 1 (Kael + Torin)
        GameState g1 = CreateCampaign(db);
        AdvanceStage(g1, db, 1);
        var s1MealAwards = BondEngine.RecordFavoriteMealBond(g1, db, "meal_gilded_broth");
        var s1Vignettes = BondEngine.GetAvailableVignettes(g1, db, hubId: null, includeSeen: true);
        var s1Banter = BondEngine.GetAvailableCampfireBanter(g1, db, includeTriggered: true);
        var s1MoralArchive = MicroContinentEngine.SelectMoralChoice(g1, db, "choice_reliquary_seal", "moral_preserve_archive");
        int s1TorinAffinity = g1.Bonds.GetAffinityScore("hero_torin");
        int s1UnrecruitedAffinity = new[] { "hero_lyra", "hero_brenna", "hero_juno", "hero_nyssa" }
            .Sum(id => g1.Bonds.GetAffinityScore(id));

        // Stage 2 (Kael + Torin + Lyra)
        GameState g2 = CreateCampaign(db);
        AdvanceStage(g2, db, 2);
        var s2Vignettes = BondEngine.GetAvailableVignettes(g2, db, hubId: null, includeSeen: true);
        var s2Banter = BondEngine.GetAvailableCampfireBanter(g2, db, includeTriggered: true);
        var s2MoralRelease = MicroContinentEngine.SelectMoralChoice(g2, db, "choice_reliquary_seal", "moral_release_remnants");
        int s2LyraAffinity = g2.Bonds.GetAffinityScore("hero_lyra");
        int s2BrennaAffinity = g2.Bonds.GetAffinityScore("hero_brenna");

        // Stage 3 (Kael + Torin + Lyra + Brenna) with 60% Strain -> banter_ruins_strain still blocked (missing Juno)
        GameState g3 = CreateCampaign(db);
        AdvanceStage(g3, db, 3);
        g3.Party.DelveLingeringStrain = 60;
        var s3BanterHighStrain = BondEngine.GetAvailableCampfireBanter(g3, db, includeTriggered: true);

        // Stage 4 (+Juno) with 60% Strain -> banter_ruins_strain available; moral_preserve_archive awards Juno only (Nyssa=0)
        GameState g4 = CreateCampaign(db);
        AdvanceStage(g4, db, 4);
        g4.Party.DelveLingeringStrain = 60;
        var s4BanterHighStrain = BondEngine.GetAvailableCampfireBanter(g4, db, includeTriggered: true);
        var s4MoralArchive = MicroContinentEngine.SelectMoralChoice(g4, db, "choice_reliquary_seal", "moral_preserve_archive");
        int s4JunoAffinity = g4.Bonds.GetAffinityScore("hero_juno");
        int s4NyssaAffinity = g4.Bonds.GetAffinityScore("hero_nyssa");

        // Stage 5 (all 6 heroes)
        GameState g5 = CreateCampaign(db);
        AdvanceStage(g5, db, 5);
        var s5Vignettes = BondEngine.GetAvailableVignettes(g5, db, hubId: null, includeSeen: true);
        var s5MoralRelease = MicroContinentEngine.SelectMoralChoice(g5, db, "choice_reliquary_seal", "moral_release_remnants");

        return new Dictionary<string, object?>
        {
            ["stage0"] = new Dictionary<string, object?>
            {
                ["meal_award_count"] = s0MealAwards.Count,
                ["unknown_meal_award_count"] = s0UnknownMeal.Count,
                ["vignette_ids"] = s0Vignettes.Select(v => v.Id).ToList(),
                ["camp_vignette_ids"] = s0CampVignettes.Select(v => v.Id).ToList(),
                ["banter_ids"] = s0Banter.Select(b => b.Id).ToList(),
                ["unrecruited_affinity_total"] = s0UnrecruitedAffinityTotal
            },
            ["stage1"] = new Dictionary<string, object?>
            {
                ["meal_award_hero_ids"] = s1MealAwards.Select(a => a.HeroId).ToList(),
                ["torin_affinity"] = s1TorinAffinity,
                ["unrecruited_affinity_total"] = s1UnrecruitedAffinity,
                ["vignette_ids"] = s1Vignettes.Select(v => v.Id).ToList(),
                ["banter_ids"] = s1Banter.Select(b => b.Id).ToList(),
                ["moral_archive_success"] = s1MoralArchive.Success,
                ["moral_archive_ending_flag"] = s1MoralArchive.EndingFlag,
                ["moral_archive_bond_award_count"] = s1MoralArchive.AffirmingBondAwards.Count,
                ["juno_affinity"] = g1.Bonds.GetAffinityScore("hero_juno"),
                ["nyssa_affinity"] = g1.Bonds.GetAffinityScore("hero_nyssa")
            },
            ["stage2"] = new Dictionary<string, object?>
            {
                ["vignette_ids"] = s2Vignettes.Select(v => v.Id).ToList(),
                ["banter_ids"] = s2Banter.Select(b => b.Id).ToList(),
                ["moral_release_lyra_affinity"] = s2LyraAffinity,
                ["moral_release_brenna_affinity"] = s2BrennaAffinity
            },
            ["stage3_high_strain"] = new Dictionary<string, object?>
            {
                ["banter_ids"] = s3BanterHighStrain.Select(b => b.Id).ToList()
            },
            ["stage4_high_strain"] = new Dictionary<string, object?>
            {
                ["banter_ids"] = s4BanterHighStrain.Select(b => b.Id).ToList(),
                ["moral_archive_juno_affinity"] = s4JunoAffinity,
                ["moral_archive_nyssa_affinity"] = s4NyssaAffinity
            },
            ["stage5"] = new Dictionary<string, object?>
            {
                ["vignette_ids"] = s5Vignettes.Select(v => v.Id).ToList(),
                ["moral_release_award_hero_ids"] = s5MoralRelease.AffirmingBondAwards.Select(a => a.HeroId).ToList()
            }
        };
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 7: 6-Stage Recruitment, Leader Level Sync & Beat Evaluation
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbeSixStageRecruitment(BalanceDatabase db)
    {
        // A. Zero bench rot: Level Kael to Lv 12 before recruiting Torin
        GameState gLv = CreateCampaign(db);
        HeroRuntimeState kaelLv = gLv.Party.GetHero("hero_kael")!;
        kaelLv.Level = 12;
        kaelLv.MentorHistory = [new MentorLevelSegment { MentorId = null, Levels = 11 }];
        RecruitHero(gLv, db, "hero_torin");
        HeroRuntimeState? torinJoined = gLv.Party.GetHero("hero_torin");
        int torinSlot = PartyGetHeroSlot(gLv.Party, "hero_torin");

        // Duplicate recruit idempotency + unknown hero safety
        int countBeforeDupRecruit = gLv.Party.Heroes.Count;
        RecruitHero(gLv, db, "hero_torin");
        RecruitHero(gLv, db, "hero_kael");
        int countAfterDupRecruit = gLv.Party.Heroes.Count;
        object? unknownRecruitRes = RecruitHero(gLv, db, "hero_does_not_exist");
        int countAfterUnknownRecruit = gLv.Party.Heroes.Count;

        // B. Step Beats 0..5 sequentially from fresh Stage 0 campaign
        GameState g = CreateCampaign(db);
        var beats = GetStoryBeatsFromDatabase(db);
        var stages = new List<Dictionary<string, object?>>();

        // Check out-of-order evaluation at Stage 0 (Beat 2 Lyra & Beat 5 Nyssa must NOT surface!)
        var beat2 = beats.FirstOrDefault(b => GetStringProp(b, "Id") == "beat_02_recruit_lyra_loom");
        var beat5 = beats.FirstOrDefault(b => GetStringProp(b, "Id") == "beat_05_recruit_nyssa_bond");
        var outOfOrderBeat2 = beat2 is not null
            ? EvaluatePendingBeatIds(g, db, GetStringProp(beat2, "TriggerType") ?? "OnInteractLandmark", GetStringProp(beat2, "TriggerTargetId"))
            : new List<string>();
        var outOfOrderBeat5 = beat5 is not null
            ? EvaluatePendingBeatIds(g, db, GetStringProp(beat5, "TriggerType") ?? "OnInteractLandmark", GetStringProp(beat5, "TriggerTargetId"))
            : new List<string>();
        var wrongTargetPending = EvaluatePendingBeatIds(g, db, "OnInteractLandmark", "npc_nonexistent_target");

        foreach (object beat in beats)
        {
            string bid = GetStringProp(beat, "Id") ?? "";
            string trig = GetStringProp(beat, "TriggerType") ?? "Manual";
            string? target = GetStringProp(beat, "TriggerTargetId");
            string? beatZoneId = GetStringProp(beat, "ZoneId");
            if (!string.IsNullOrWhiteSpace(beatZoneId))
            {
                g.ActiveZoneId = beatZoneId;
            }

            var pendingBefore = EvaluatePendingBeatIds(g, db, trig, target);
            CompleteBeat(g, db, bid);

            // Verify objective summary strictly from explicit candidate properties (no ToString() fallback)
            Type? eng = FindCoreType("Dracokith.Core.Progression.StoryProgressionEngine");
            object? objSummary = InvokeBestMatch(eng, null, "GetCurrentObjective", g, db);
            string? objText = GetStringProp(objSummary, "ObjectiveText", "NextObjectiveText", "Text", "Description", "Summary", "Title");

            var slotMap = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (HeroRuntimeState h in g.Party.Heroes)
            {
                slotMap[h.HeroId] = PartyGetHeroSlot(g.Party, h.HeroId);
            }

            stages.Add(new Dictionary<string, object?>
            {
                ["beat_id"] = bid,
                ["trigger_type"] = trig,
                ["trigger_target_id"] = target,
                ["pending_matched_before_complete"] = pendingBefore.Contains(bid),
                ["party_count"] = g.Party.Heroes.Count,
                ["hero_ids"] = g.Party.Heroes.Select(h => h.HeroId).ToList(),
                ["has_heroes"] = g.Party.Heroes.ToDictionary(h => h.HeroId, h => PartyHasHero(g.Party, h.HeroId)),
                ["slots_by_hero"] = slotMap,
                ["front_indices"] = g.Party.FrontIndices.ToList(),
                ["back_indices"] = g.Party.BackIndices.ToList(),
                ["completed_beats"] = GetCompletedBeatIds(g),
                ["features"] = CaptureAllFeatureFlags(g),
                ["zones_accessible"] = CanonicalZones.ToDictionary(z => z, z => IsZoneAccessible(g, db, z)),
                ["unlocked_aspects"] = g.Party.UnlockedAspectIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
                ["unlocked_mentors"] = g.Mentors.UnlockedMentorIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
                ["objective_text"] = objText
            });
        }

        // Duplicate CompleteStoryBeat + unknown beat
        int countAfterAllBeats = g.Party.Heroes.Count;
        CompleteBeat(g, db, "beat_01_recruit_torin");
        int countAfterDupBeat = g.Party.Heroes.Count;
        object? unknownBeatRes = CompleteBeat(g, db, "beat_99_invalid");
        bool? unknownBeatSuccess = GetBoolProp(unknownBeatRes, "Success", "Succeeded");

        // Evaluate all 7 trigger types after all 6 beats complete -> must be empty!
        var postAllPending = new List<string>();
        Type? trigEnumType = FindCoreType("Dracokith.Core.Models.StoryBeatTriggerType");
        if (trigEnumType is not null)
        {
            foreach (string trigName in Enum.GetNames(trigEnumType))
            {
                postAllPending.AddRange(EvaluatePendingBeatIds(g, db, trigName, null));
            }
        }

        return new Dictionary<string, object?>
        {
            ["leader_level_sync"] = new Dictionary<string, object?>
            {
                ["kael_level"] = kaelLv.Level,
                ["torin_joined"] = torinJoined is not null,
                ["torin_level"] = torinJoined?.Level,
                ["torin_hp"] = torinJoined?.CurrentHp,
                ["torin_ap"] = torinJoined?.CurrentAp,
                ["torin_slot"] = torinSlot,
                ["count_before_dup"] = countBeforeDupRecruit,
                ["count_after_dup"] = countAfterDupRecruit,
                ["count_after_unknown"] = countAfterUnknownRecruit,
                ["unknown_recruit_success"] = GetBoolProp(unknownRecruitRes, "Success", "Succeeded")
            },
            ["out_of_order_beat2_pending"] = outOfOrderBeat2,
            ["out_of_order_beat5_pending"] = outOfOrderBeat5,
            ["wrong_target_pending"] = wrongTargetPending,
            ["stages"] = stages,
            ["count_after_all_beats"] = countAfterAllBeats,
            ["count_after_dup_beat"] = countAfterDupBeat,
            ["unknown_beat_success"] = unknownBeatSuccess,
            ["post_all_pending_count"] = postAllPending.Count
        };
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 8: Mechanic & Zone Guardrails + Obstacles
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbeMechanicAndZoneGuardrails(BalanceDatabase db)
    {
        var engine = new CombatEngine(db, new NeutralDeterministicRng(0.5));

        // Stage 0 blocked mechanics
        GameState g0 = CreateCampaign(db);
        CombatState c0 = engine.StartBattle(g0, "pack_valley_scout");
        c0.ActiveStrain = 50;
        bool s0SwitchForm = engine.SwitchFormation(g0, c0, FormationType.Vanguard);
        string s0FormAfter = c0.ActiveFormation.ToString();
        ScanActionResult s0Scan = engine.ExecuteFreeScan(g0, c0, 0);
        OrderQueueResult s0Transform = engine.QueueFrontOrder(g0, c0, 0, new CombatOrder
        {
            ActionType = CombatActionType.Transform,
            ChassisId = "chassis_whelp"
        });
        OrderQueueResult s0Vent = engine.QueueReserveVent(g0, c0, "hero_kael", "vent_kael_steady_hearth");

        // Stage 0 zone travel blocked
        ZoneTravelResult s0TravelHaven = MicroContinentEngine.TravelToZone(g0, db, "zone_frontier_haven");
        ZoneTravelResult s0TravelRuins = MicroContinentEngine.TravelToZone(g0, db, "zone_ancient_ruins");
        string s0ActiveZoneAfterBlocked = g0.ActiveZoneId;

        // Stage 0 obstacles: Kael's bramble gate succeeds, all 5 companion Valley obstacles fail cleanly
        ObstacleResolutionResult s0Bramble = MicroContinentEngine.TryResolveObstacle(g0, db, "obs_valley_bramble_gate");
        string[] companionValleyObstacles =
        [
            "obs_valley_cliff_chasm",
            "obs_valley_locked_cache",
            "obs_valley_cracked_boulder",
            "obs_valley_distant_winch",
            "obs_valley_sunken_pool"
        ];
        var s0BlockedObstacles = companionValleyObstacles.ToDictionary(
            obs => obs,
            obs =>
            {
                ObstacleResolutionResult r = MicroContinentEngine.TryResolveObstacle(g0, db, obs);
                return new Dictionary<string, object?>
                {
                    ["success"] = r.Success,
                    ["has_error"] = !string.IsNullOrWhiteSpace(r.Error)
                };
            }
        );

        // Stage 1: Free Scan allowed + boundary checks (-1, 99, idempotent repeat, no round advance)
        GameState g1 = CreateCampaign(db);
        AdvanceStage(g1, db, 1);
        CombatState c1 = engine.StartBattle(g1, "pack_valley_boars");
        int roundBeforeScan = c1.RoundNumber;
        ScanActionResult s1ScanOk = engine.ExecuteFreeScan(g1, c1, 0);
        int roundAfterScan = c1.RoundNumber;
        int bestiaryCountAfter1 = g1.Party.ScannedEnemyIds.Count;
        ScanActionResult s1ScanRepeat = engine.ExecuteFreeScan(g1, c1, 0);
        int bestiaryCountAfter2 = g1.Party.ScannedEnemyIds.Count;
        ScanActionResult s1ScanNeg = engine.ExecuteFreeScan(g1, c1, -1);
        ScanActionResult s1ScanOob = engine.ExecuteFreeScan(g1, c1, 99);
        ZoneTravelResult s1TravelHaven = MicroContinentEngine.TravelToZone(g1, db, "zone_frontier_haven");
        // Locked KithArt at Stage 1
        c1.ActiveStrain = 50;
        OrderQueueResult s1KithBlocked = engine.QueueFrontOrder(g1, c1, 1, new CombatOrder
        {
            ActionType = CombatActionType.KithArt,
            SkillId = "kith_torin_gale_rend",
            TargetIndex = 0
        });

        // Stage 2: Formation, Transform, KithArt allowed; ReserveVent still blocked; Haven still blocked
        GameState g2 = CreateCampaign(db);
        AdvanceStage(g2, db, 2);
        CombatState c2 = engine.StartBattle(g2, "pack_valley_kites");
        c2.ActiveStrain = 50;
        bool s2SwitchForm = engine.SwitchFormation(g2, c2, FormationType.Vanguard);
        OrderQueueResult s2Transform = engine.QueueFrontOrder(g2, c2, 0, new CombatOrder
        {
            ActionType = CombatActionType.Transform,
            ChassisId = "chassis_whelp"
        });
        OrderQueueResult s2Kith = engine.QueueFrontOrder(g2, c2, 1, new CombatOrder
        {
            ActionType = CombatActionType.KithArt,
            SkillId = "kith_torin_gale_rend",
            TargetIndex = 0
        });
        OrderQueueResult s2VentBlocked = engine.QueueReserveVent(g2, c2, "hero_torin", "vent_torin_slipstream_vent");
        ZoneTravelResult s2TravelHaven = MicroContinentEngine.TravelToZone(g2, db, "zone_frontier_haven");

        // Counterfactual Back-Row feature_reserve_lanes gate check:
        // Put hero_brenna genuinely in Back Row Slot 3 with Strain = 60 and feature_kith_resonance unlocked,
        // remove feature_reserve_lanes -> MUST fail; restore feature_reserve_lanes -> exact same call SUCCEEDS!
        GameState gVentGate = CreateCampaign(db);
        AdvanceStage(gVentGate, db, 3);
        object? ventGateProg = GetProp(gVentGate, "Progression");
        object? ventGateFlags = GetProp(ventGateProg, "UnlockedFeatureFlags");
        if (ventGateFlags is not null)
        {
            InvokeBestMatch(ventGateFlags.GetType(), ventGateFlags, "Remove", "feature_reserve_lanes");
        }
        CombatState cVentGate = engine.StartBattle(gVentGate, "pack_valley_kites");
        cVentGate.ActiveStrain = 60;
        OrderQueueResult backRowVentBlockedWithoutFlag = engine.QueueReserveVent(
            gVentGate, cVentGate, "hero_brenna", "vent_brenna_stonewall_vent");
        if (ventGateFlags is not null)
        {
            InvokeBestMatch(ventGateFlags.GetType(), ventGateFlags, "Add", "feature_reserve_lanes");
        }
        OrderQueueResult backRowVentAllowedWithFlag = engine.QueueReserveVent(
            gVentGate, cVentGate, "hero_brenna", "vent_brenna_stonewall_vent");
        bool ventFeatureGateCounterfactualPassed = !backRowVentBlockedWithoutFlag.Success && backRowVentAllowedWithFlag.Success;

        // Stage 3: ReserveVent allowed (Back Row), Front Row hero Vent rejected, Haven allowed, Ruins blocked
        GameState g3 = CreateCampaign(db);
        AdvanceStage(g3, db, 3);
        CombatState c3 = engine.StartBattle(g3, "pack_valley_kites");
        c3.ActiveStrain = 50;
        OrderQueueResult s3FrontVentRejected = engine.QueueReserveVent(g3, c3, "hero_kael", "vent_kael_steady_hearth");
        OrderQueueResult s3BackVentOk = engine.QueueReserveVent(g3, c3, "hero_brenna", "vent_brenna_stonewall_vent");
        // Verify 2nd Reserve Vent blocked by ValidateReserveVentOrder when ignoreExistingQueuedVent == false
        var secondVentVal = KithResonanceEngine.ValidateReserveVentOrder(
            db, c3, "hero_brenna", "vent_brenna_stonewall_vent", g3, ignoreExistingQueuedVent: false);
        ZoneTravelResult s3TravelHaven = MicroContinentEngine.TravelToZone(g3, db, "zone_frontier_haven");
        ZoneTravelResult s3TravelRuinsBlocked = MicroContinentEngine.TravelToZone(g3, db, "zone_ancient_ruins");

        // Stage 4: Ruins STILL blocked; CozyLoops unlocked
        GameState g4 = CreateCampaign(db);
        AdvanceStage(g4, db, 4);
        ZoneTravelResult s4TravelRuinsBlocked = MicroContinentEngine.TravelToZone(g4, db, "zone_ancient_ruins");

        // Stage 5: Ruins allowed
        GameState g5 = CreateCampaign(db);
        AdvanceStage(g5, db, 5);
        ZoneTravelResult s5TravelRuinsOk = MicroContinentEngine.TravelToZone(g5, db, "zone_ancient_ruins");

        return new Dictionary<string, object?>
        {
            ["stage0"] = new Dictionary<string, object?>
            {
                ["switch_formation_allowed"] = s0SwitchForm,
                ["formation_after"] = s0FormAfter,
                ["scan_success"] = s0Scan.Success,
                ["transform_success"] = s0Transform.Success,
                ["vent_success"] = s0Vent.Success,
                ["travel_haven_success"] = s0TravelHaven.Success,
                ["travel_ruins_success"] = s0TravelRuins.Success,
                ["active_zone_after_blocked"] = s0ActiveZoneAfterBlocked,
                ["bramble_gate_success"] = s0Bramble.Success,
                ["companion_obstacles"] = s0BlockedObstacles
            },
            ["stage1"] = new Dictionary<string, object?>
            {
                ["scan_success"] = s1ScanOk.Success,
                ["round_unchanged_after_scan"] = roundBeforeScan == roundAfterScan,
                ["scanned_enemy_recorded"] = g1.Party.ScannedEnemyIds.Contains("enemy_thorn_boar"),
                ["repeat_scan_idempotent"] = s1ScanRepeat.Success && bestiaryCountAfter1 == bestiaryCountAfter2,
                ["scan_neg_success"] = s1ScanNeg.Success,
                ["scan_oob_success"] = s1ScanOob.Success,
                ["kith_blocked"] = !s1KithBlocked.Success,
                ["travel_haven_success"] = s1TravelHaven.Success
            },
            ["stage2"] = new Dictionary<string, object?>
            {
                ["switch_formation_success"] = s2SwitchForm,
                ["transform_success"] = s2Transform.Success,
                ["kith_success"] = s2Kith.Success,
                ["vent_blocked"] = !s2VentBlocked.Success && !backRowVentBlockedWithoutFlag.Success,
                ["vent_feature_gate_counterfactual_passed"] = ventFeatureGateCounterfactualPassed,
                ["travel_haven_success"] = s2TravelHaven.Success
            },
            ["stage3"] = new Dictionary<string, object?>
            {
                ["front_vent_rejected"] = !s3FrontVentRejected.Success,
                ["back_vent_success"] = s3BackVentOk.Success,
                ["reserved_strain_after_brenna_vent"] = s3BackVentOk.ReservedStrainAfter,
                ["second_vent_blocked_when_queued"] = !secondVentVal.IsValid,
                ["travel_haven_success"] = s3TravelHaven.Success,
                ["travel_ruins_success"] = s3TravelRuinsBlocked.Success
            },
            ["stage4"] = new Dictionary<string, object?>
            {
                ["cozy_loops_unlocked"] = HasFeatureFlag(g4, "feature_cozy_loops"),
                ["haven_accessible"] = IsZoneAccessible(g4, db, "zone_frontier_haven"),
                ["ruins_accessible"] = IsZoneAccessible(g4, db, "zone_ancient_ruins"),
                ["travel_ruins_success"] = s4TravelRuinsBlocked.Success
            },
            ["stage5"] = new Dictionary<string, object?>
            {
                ["travel_ruins_success"] = s5TravelRuinsOk.Success
            }
        };
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 9: Strain Boundaries (0/19/20/24/25/49/50/79/80/95/100%) & Combos
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbeStrainAndCombos(BalanceDatabase db)
    {
        var rng = new NeutralDeterministicRng(0.5);
        var engine = new CombatEngine(db, rng);

        // A. Exact Vent Strain boundaries (Torin=20%, Brenna=25%) in Sandbox 6-hero combat
        GameState sb = GameState.CreateVerticalSliceDefault(db);
        CombatState cs = engine.StartBattle(sb, "pack_valley_boars");

        // In Sandbox default, Torin is Back Slot 3 (cost 20). Let's also check Brenna in Back Row (cost 25).
        cs.ActiveStrain = 0;
        bool torinAt0 = engine.QueueReserveVent(sb, cs, "hero_torin", "vent_torin_slipstream_vent").Success;
        cs.ActiveStrain = 19;
        bool torinAt19 = engine.QueueReserveVent(sb, cs, "hero_torin", "vent_torin_slipstream_vent").Success;
        cs.ActiveStrain = 20;
        OrderQueueResult torinAt20Res = engine.QueueReserveVent(sb, cs, "hero_torin", "vent_torin_slipstream_vent");
        engine.ClearReserveVent(cs);

        // Swap Brenna (Front Slot 1) with Juno (Back Slot 4) so Brenna is in Back Row
        engine.SwapSlots(cs, 1, 4);
        cs.ActiveStrain = 24;
        bool brennaAt24 = engine.QueueReserveVent(sb, cs, "hero_brenna", "vent_brenna_stonewall_vent").Success;
        cs.ActiveStrain = 25;
        bool brennaAt25 = engine.QueueReserveVent(sb, cs, "hero_brenna", "vent_brenna_stonewall_vent").Success;
        engine.ClearReserveVent(cs);

        // B. Band & multiplier boundaries: 49, 50, 79, 80
        var rules = db.StrainRules;
        var bandChecks = new Dictionary<string, object?>
        {
            ["band_49"] = StrainEngine.GetBand(49, rules).ToString(),
            ["off_49"] = StrainEngine.GetDragonOffenseMultiplier(49, rules),
            ["inc_49"] = StrainEngine.GetDragonIncomingDamageMultiplier(49, rules),
            ["pierce_49"] = StrainEngine.DoesDragonPierceFlatBarrier(49, true, rules),
            ["band_50"] = StrainEngine.GetBand(50, rules).ToString(),
            ["off_50"] = StrainEngine.GetDragonOffenseMultiplier(50, rules),
            ["inc_50"] = StrainEngine.GetDragonIncomingDamageMultiplier(50, rules),
            ["pierce_50"] = StrainEngine.DoesDragonPierceFlatBarrier(50, true, rules),
            ["band_79"] = StrainEngine.GetBand(79, rules).ToString(),
            ["pierce_79"] = StrainEngine.DoesDragonPierceFlatBarrier(79, true, rules),
            ["band_80"] = StrainEngine.GetBand(80, rules).ToString(),
            ["off_80"] = StrainEngine.GetDragonOffenseMultiplier(80, rules),
            ["inc_80"] = StrainEngine.GetDragonIncomingDamageMultiplier(80, rules),
            ["pierce_80"] = StrainEngine.DoesDragonPierceFlatBarrier(80, true, rules)
        };

        // C. Human form carryover cap at 95% and siphoning in next fight while human
        GameState gCap = GameState.CreateVerticalSliceDefault(db);
        CombatState cCap = engine.StartBattle(gCap, "pack_valley_boars");
        cCap.ActiveStrain = 90;
        StrainChangeResult humanAdd = StrainEngine.AddStrain(db, gCap, cCap, 30, StrainGainSource.Raw, rng);
        gCap.Party.DelveLingeringStrain = Math.Min(100, 120); // overshoot test
        CombatState cCarry = engine.StartBattle(gCap, "pack_valley_boars");
        int carryInitialized = cCarry.ActiveStrain;
        // Siphon while Kael is human via Reserve Vent (Torin cost 20)
        bool humanCarrySiphonOk = engine.QueueReserveVent(gCap, cCarry, "hero_torin", "vent_torin_slipstream_vent").Success;

        // D. 100% Overburn in Normal vs Ironbound
        GameState gNorm = GameState.CreateVerticalSliceDefault(db, DifficultyPreset.Normal);
        CombatState cNorm = engine.StartBattle(gNorm, "pack_valley_boars");
        TransformResult trNorm = AspectLoomEngine.Transform(db, gNorm, cNorm, "chassis_whelp", null, null, null, rng);
        cNorm.ActiveStrain = 95;
        StrainChangeResult obNorm = StrainEngine.AddStrain(db, gNorm, cNorm, 20, StrainGainSource.Raw, rng);

        GameState gIron = GameState.CreateVerticalSliceDefault(db, DifficultyPreset.Ironbound);
        CombatState cIron = engine.StartBattle(gIron, "pack_valley_boars");
        TransformResult trIron = AspectLoomEngine.Transform(db, gIron, cIron, "chassis_whelp", null, null, null, rng);
        cIron.ActiveStrain = 95;
        StrainChangeResult obIron = StrainEngine.AddStrain(db, gIron, cIron, 20, StrainGainSource.Raw, rng);

        // E. Combo Preview:
        //    (1) Stage 1 Duo (Kael Fire -> Torin Gale Fang Wind) resolves as Tier-2 SignatureFinisher (finisher_phoenix_volley),
        //        with unambiguous AGL margin (Kael 120 -> Init 116 vs Torin 60 +10 prio -2 wt -> Init 68).
        //    (2) Stage 2 (Kael Fire -> Lyra Gale Needle Wind, Torin Guard) resolves as pure Tier-3 DirectionalFusion (combo_fire_wind).
        //    (3) Enemy-split (Kael 120 -> Enemy0 90 -> Ally2 50) yields 0 multi-actor chain brackets.
        //    (4) Counter-clockwise (Ally2 120 -> Kael 60 -> Enemies 10) emits neither combo_fire_wind nor finisher_phoenix_volley.
        GameState gComboDuo = CreateCampaign(db);
        AdvanceStage(gComboDuo, db, 1); // Kael (Slot 0) + Torin (Slot 1), ElementalCombos unlocked
        CombatState cComboDuo = engine.StartBattle(gComboDuo, "pack_valley_boars");
        cComboDuo.Heroes[0].Agl = 120; // Init = 120 - 4 + 0 = 116
        cComboDuo.Heroes[1].Agl = 60;  // Init = 60 - 2 + 10 = 68
        foreach (CombatantState e in cComboDuo.Enemies) e.Agl = 10;

        engine.QueueFrontOrder(gComboDuo, cComboDuo, 0, new CombatOrder
        {
            ActionType = CombatActionType.Skill,
            SkillId = "skill_kael_ember_cut", // Fire (priority 0)
            TargetIndex = 0
        });
        engine.QueueFrontOrder(gComboDuo, cComboDuo, 1, new CombatOrder
        {
            ActionType = CombatActionType.Skill,
            SkillId = "skill_torin_gale_fang", // Wind (priority +10, closes finisher_phoenix_volley)
            TargetIndex = 0
        });
        RoundInitiativePreview previewDuoClockwise = engine.PreviewRound(gComboDuo, cComboDuo);
        ComboBracketPreview? duoComboBracket = previewDuoClockwise.ChainBrackets.FirstOrDefault(b =>
            (b.HighestResolutionType == ComboResolutionType.SignatureFinisher
             || b.HighestResolutionType == ComboResolutionType.DirectionalFusion)
            && !string.IsNullOrWhiteSpace(b.OutputComboId));
        bool duoClockwiseHasCombo = duoComboBracket is not null;
        string duoClockwiseOutputId = duoComboBracket?.OutputComboId ?? string.Empty;

        // Stage 1 Duo enemy-split: Kael (Init 116) -> Enemy0 (Init 90) -> Torin (Init 58)
        cComboDuo.Heroes[0].Agl = 120;
        cComboDuo.Enemies[0].Agl = 90;
        cComboDuo.Heroes[1].Agl = 50;
        RoundInitiativePreview previewDuoBlockedByEnemy = engine.PreviewRound(gComboDuo, cComboDuo);
        int blockedMultiActorBrackets = previewDuoBlockedByEnemy.ChainBrackets.Count(b => b.ActorIds.Count >= 2);

        // Stage 1 Duo counter-clockwise: Torin (Init 128) -> Kael (Init 56) -> Enemies (10)
        cComboDuo.Heroes[1].Agl = 120;
        cComboDuo.Heroes[0].Agl = 60;
        foreach (CombatantState e in cComboDuo.Enemies) e.Agl = 10;
        RoundInitiativePreview previewDuoCounterClockwise = engine.PreviewRound(gComboDuo, cComboDuo);
        bool duoCounterClockwiseSpurious = previewDuoCounterClockwise.ChainBrackets.Any(b =>
            string.Equals(b.OutputComboId, "combo_fire_wind", StringComparison.Ordinal)
            || string.Equals(b.OutputComboId, "finisher_phoenix_volley", StringComparison.Ordinal)
            || b.HighestResolutionType == ComboResolutionType.DirectionalFusion
            || b.HighestResolutionType == ComboResolutionType.SignatureFinisher);

        // Stage 2 Pure Clockwise DirectionalFusion: Kael (Fire) -> Lyra (Wind, skill_lyra_gale_needle, prio 0)
        GameState gComboFusion = CreateCampaign(db);
        AdvanceStage(gComboFusion, db, 2); // Slot 0=Kael, Slot 1=Torin, Slot 2=Lyra
        CombatState cComboFusion = engine.StartBattle(gComboFusion, "pack_valley_boars");
        cComboFusion.Heroes[0].Agl = 120; // Kael Init = 116
        cComboFusion.Heroes[2].Agl = 60;  // Lyra Init ~ 58
        foreach (CombatantState e in cComboFusion.Enemies) e.Agl = 10;

        engine.QueueFrontOrder(gComboFusion, cComboFusion, 0, new CombatOrder
        {
            ActionType = CombatActionType.Skill,
            SkillId = "skill_kael_ember_cut", // Fire
            TargetIndex = 0
        });
        engine.QueueFrontOrder(gComboFusion, cComboFusion, 1, new CombatOrder
        {
            ActionType = CombatActionType.Guard // Guard stance does not enter or break subsequent chain
        });
        engine.QueueFrontOrder(gComboFusion, cComboFusion, 2, new CombatOrder
        {
            ActionType = CombatActionType.Skill,
            SkillId = "skill_lyra_gale_needle", // Wind (pure DirectionalFusion -> combo_fire_wind)
            TargetIndex = 0
        });
        RoundInitiativePreview previewFusionClockwise = engine.PreviewRound(gComboFusion, cComboFusion);
        ComboBracketPreview? fusionBracket = previewFusionClockwise.ChainBrackets.FirstOrDefault(b =>
            b.HighestResolutionType == ComboResolutionType.DirectionalFusion
            && string.Equals(b.OutputComboId, "combo_fire_wind", StringComparison.Ordinal));
        bool clockwiseHasFusion = fusionBracket is not null;
        string clockwiseFusionOutputId = fusionBracket?.OutputComboId ?? string.Empty;

        // Stage 2 enemy-split: Kael (116) -> Enemy0 (90) -> Lyra (~48)
        cComboFusion.Heroes[0].Agl = 120;
        cComboFusion.Enemies[0].Agl = 90;
        cComboFusion.Heroes[2].Agl = 50;
        RoundInitiativePreview previewFusionBlockedByEnemy = engine.PreviewRound(gComboFusion, cComboFusion);
        int fusionBlockedMultiActorBrackets = previewFusionBlockedByEnemy.ChainBrackets.Count(b => b.ActorIds.Count >= 2);

        // Stage 2 counter-clockwise: Lyra (Wind, 120) -> Kael (Fire, 60) -> Enemies (10)
        cComboFusion.Heroes[2].Agl = 120;
        cComboFusion.Heroes[0].Agl = 60;
        foreach (CombatantState e in cComboFusion.Enemies) e.Agl = 10;
        RoundInitiativePreview previewFusionCounterClockwise = engine.PreviewRound(gComboFusion, cComboFusion);
        bool fusionCounterClockwiseSpurious = previewFusionCounterClockwise.ChainBrackets.Any(b =>
            string.Equals(b.OutputComboId, "combo_fire_wind", StringComparison.Ordinal)
            || string.Equals(b.OutputComboId, "finisher_phoenix_volley", StringComparison.Ordinal)
            || b.HighestResolutionType == ComboResolutionType.DirectionalFusion
            || b.HighestResolutionType == ComboResolutionType.SignatureFinisher);
        bool counterClockwiseEmitsFireWind = duoCounterClockwiseSpurious || fusionCounterClockwiseSpurious;

        return new Dictionary<string, object?>
        {
            ["vent_boundaries"] = new Dictionary<string, object?>
            {
                ["torin_at_0"] = torinAt0,
                ["torin_at_19"] = torinAt19,
                ["torin_at_20"] = torinAt20Res.Success,
                ["torin_reserved_at_20"] = torinAt20Res.ReservedStrainAfter,
                ["brenna_at_24"] = brennaAt24,
                ["brenna_at_25"] = brennaAt25
            },
            ["bands"] = bandChecks,
            ["carryover"] = new Dictionary<string, object?>
            {
                ["human_add_after"] = humanAdd.StrainAfter,
                ["human_add_capped"] = humanAdd.CappedByHumanForm,
                ["carry_initialized"] = carryInitialized,
                ["human_carry_siphon_ok"] = humanCarrySiphonOk
            },
            ["overburn_normal"] = new Dictionary<string, object?>
            {
                ["transformed"] = trNorm.Success,
                ["triggered"] = obNorm.TriggeredOverburn,
                ["is_ironbound_collapse"] = obNorm.OverburnResult?.IsIronboundCollapse,
                ["dragon_active_after"] = cNorm.Dragon.IsActive,
                ["resulting_battle_strain"] = obNorm.OverburnResult?.ResultingBattleStrain,
                ["resulting_delve_strain"] = obNorm.OverburnResult?.ResultingDelveStrain,
                ["applied_drained"] = obNorm.OverburnResult?.AppliedDrained,
                ["outcome"] = cNorm.Outcome.ToString()
            },
            ["overburn_ironbound"] = new Dictionary<string, object?>
            {
                ["transformed"] = trIron.Success,
                ["triggered"] = obIron.TriggeredOverburn,
                ["is_ironbound_collapse"] = obIron.OverburnResult?.IsIronboundCollapse,
                ["outcome"] = cIron.Outcome.ToString()
            },
            ["combos"] = new Dictionary<string, object?>
            {
                ["duo_clockwise_has_combo"] = duoClockwiseHasCombo,
                ["duo_clockwise_output_id"] = duoClockwiseOutputId,
                ["duo_clockwise_bracket_count"] = previewDuoClockwise.ChainBrackets.Count,
                ["clockwise_has_fusion"] = clockwiseHasFusion,
                ["clockwise_fusion_output_id"] = clockwiseFusionOutputId,
                ["clockwise_bracket_count"] = previewFusionClockwise.ChainBrackets.Count,
                ["blocked_by_enemy_multi_brackets"] = blockedMultiActorBrackets,
                ["fusion_blocked_by_enemy_multi_brackets"] = fusionBlockedMultiActorBrackets,
                ["counter_clockwise_emits_fire_wind"] = counterClockwiseEmitsFireWind
            }
        };
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 10: Aspect Loom Progressive Unlocks & Bond Hybrid Boundaries
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbeAspectLoom(BalanceDatabase db)
    {
        var rng = new NeutralDeterministicRng(0.5);
        var engine = new CombatEngine(db, rng);

        // Stage 2: chassis_whelp + affinity_ember + affinity_gale unlocked; vanguard/stone/anchor locked
        GameState g2 = CreateCampaign(db);
        AdvanceStage(g2, db, 2);
        CombatState c2 = engine.StartBattle(g2, "pack_valley_kites");
        AspectSplicePreview s2OneSlot = AspectLoomEngine.PreviewSplice(db, g2, c2, "chassis_whelp");
        AspectSplicePreview s2TwoSlot = AspectLoomEngine.PreviewSplice(db, g2, c2, "chassis_whelp", "affinity_ember");
        AspectSplicePreview s2LockedVanguard = AspectLoomEngine.PreviewSplice(db, g2, c2, "chassis_vanguard");
        AspectSplicePreview s2LockedStone = AspectLoomEngine.PreviewSplice(db, g2, c2, "chassis_whelp", "affinity_stone");
        AspectSplicePreview s2LockedAnchor = AspectLoomEngine.PreviewSplice(db, g2, c2, "chassis_whelp", "affinity_ember", "catalyst_anchor");
        TransformResult s2Transform = AspectLoomEngine.Transform(db, g2, c2, "chassis_whelp", "affinity_ember", null, null, rng);

        // Zero AP transform rejection
        GameState gZeroAp = CreateCampaign(db);
        AdvanceStage(gZeroAp, db, 2);
        CombatState cZeroAp = engine.StartBattle(gZeroAp, "pack_valley_kites");
        cZeroAp.Heroes[0].CurrentAp = 0;
        int strainBeforeZeroAp = cZeroAp.ActiveStrain;
        TransformResult zeroApTransform = AspectLoomEngine.Transform(db, gZeroAp, cZeroAp, "chassis_whelp", null, null, null, rng);
        int strainAfterZeroAp = cZeroAp.ActiveStrain;

        // Stage 3: chassis_vanguard + chassis_bond unlocked; living Front partner valid; unrecruited/Back/self/KO invalid
        GameState g3 = CreateCampaign(db);
        AdvanceStage(g3, db, 3); // Front: Kael, Torin, Lyra; Back: Brenna
        CombatState c3 = engine.StartBattle(g3, "pack_valley_kites");
        AspectSplicePreview s3BondFrontValid = AspectLoomEngine.PreviewSplice(db, g3, c3, "chassis_bond", "affinity_ember", null, "hero_lyra");
        AspectSplicePreview s3BondUnrecruited = AspectLoomEngine.PreviewSplice(db, g3, c3, "chassis_bond", null, null, "hero_juno");
        AspectSplicePreview s3BondBackRow = AspectLoomEngine.PreviewSplice(db, g3, c3, "chassis_bond", null, null, "hero_brenna");
        AspectSplicePreview s3BondSelf = AspectLoomEngine.PreviewSplice(db, g3, c3, "chassis_bond", null, null, "hero_kael");

        // KO both Front partners so LivingFront == 1 -> bond rejected
        c3.Heroes[1].CurrentHp = 0;
        c3.Heroes[2].CurrentHp = 0;
        AspectSplicePreview s3BondLivingFrontOne = AspectLoomEngine.PreviewSplice(db, g3, c3, "chassis_bond", null, null, "hero_lyra");

        // Also test Solo Kael with chassis_bond unlocked -> LivingFront == 1 rejected
        GameState gSoloBond = CreateCampaign(db);
        gSoloBond.Party.UnlockedAspectIds.Add("chassis_bond");
        CombatState cSoloBond = engine.StartBattle(gSoloBond, "pack_valley_scout");
        AspectSplicePreview soloBondNullPartner = AspectLoomEngine.PreviewSplice(db, gSoloBond, cSoloBond, "chassis_bond", null, null, null);

        // Stage 4: catalyst_invert & catalyst_ascend -> valid 3-slot splice
        GameState g4 = CreateCampaign(db);
        AdvanceStage(g4, db, 4);
        CombatState c4 = engine.StartBattle(g4, "pack_valley_kites");
        AspectSplicePreview s4ThreeSlot = AspectLoomEngine.PreviewSplice(db, g4, c4, "chassis_vanguard", "affinity_ember", "catalyst_invert");

        // Stage 5: affinity_tide unlocked
        GameState g5 = CreateCampaign(db);
        AdvanceStage(g5, db, 5);

        return new Dictionary<string, object?>
        {
            ["stage2_unlocked"] = g2.Party.UnlockedAspectIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            ["stage2_1slot_valid"] = s2OneSlot.IsValid,
            ["stage2_2slot_valid"] = s2TwoSlot.IsValid,
            ["stage2_transform_success"] = s2Transform.Success,
            ["stage2_locked_vanguard_valid"] = s2LockedVanguard.IsValid,
            ["stage2_locked_stone_valid"] = s2LockedStone.IsValid,
            ["stage2_locked_anchor_valid"] = s2LockedAnchor.IsValid,
            ["zero_ap_transform_success"] = zeroApTransform.Success,
            ["zero_ap_strain_unchanged"] = strainBeforeZeroAp == strainAfterZeroAp,
            ["stage3_unlocked"] = g3.Party.UnlockedAspectIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            ["stage3_bond_front_valid"] = s3BondFrontValid.IsValid,
            ["stage3_bond_unrecruited_valid"] = s3BondUnrecruited.IsValid,
            ["stage3_bond_back_row_valid"] = s3BondBackRow.IsValid,
            ["stage3_bond_self_valid"] = s3BondSelf.IsValid,
            ["stage3_bond_ko_partner_valid"] = s3BondLivingFrontOne.IsValid,
            ["solo_bond_null_partner_valid"] = soloBondNullPartner.IsValid,
            ["stage4_unlocked"] = g4.Party.UnlockedAspectIds.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            ["stage4_3slot_valid"] = s4ThreeSlot.IsValid,
            ["stage5_unlocked"] = g5.Party.UnlockedAspectIds.OrderBy(x => x, StringComparer.Ordinal).ToList()
        };
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 11: Field Leader Cycling, Camp Rest, Stage Jumper & Unlock All
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbeWorldCampAndStageJump(BalanceDatabase db)
    {
        // A. Field Leader cycling (+1 and -1) across party sizes 1..6
        var leaderCycling = new Dictionary<string, object?>();
        for (int size = 1; size <= 6; size++)
        {
            GameState g = CreateCampaign(db);
            if (size > 1) AdvanceStage(g, db, size - 1);
            g.ActiveFieldLeaderIndex = 0;

            var fwd = new List<int>();
            for (int step = 0; step < size + 1; step++)
            {
                MicroContinentEngine.CycleFieldLeader(g, +1);
                fwd.Add(g.ActiveFieldLeaderIndex);
            }

            g.ActiveFieldLeaderIndex = 0;
            MicroContinentEngine.CycleFieldLeader(g, -1);
            int backFromZero = g.ActiveFieldLeaderIndex;

            leaderCycling[size.ToString()] = new Dictionary<string, object?>
            {
                ["forward_indices"] = fwd,
                ["back_from_zero"] = backFromZero
            };
        }

        // B. Camp Rest at Stage 2 with 45% Strain & damaged heroes, plus 0% Strain no-op
        GameState gCamp = CreateCampaign(db);
        AdvanceStage(gCamp, db, 2); // 3 heroes
        gCamp.Party.DelveLingeringStrain = 45;
        foreach (HeroRuntimeState h in gCamp.Party.Heroes)
        {
            h.CurrentHp = 10;
            h.CurrentAp = 5;
        }
        RestResult rest1 = MicroContinentEngine.RestAtCamp(gCamp, db);
        int strainAfterRest1 = gCamp.Party.DelveLingeringStrain;
        bool allThreeHealed = gCamp.Party.Heroes.Count == 3
            && gCamp.Party.Heroes.All(h => h.CurrentHp > 10 && h.CurrentAp > 5);

        RestResult restZero = MicroContinentEngine.RestAtCamp(gCamp, db);
        int strainAfterZeroRest = gCamp.Party.DelveLingeringStrain;

        // C. AdvanceToStoryStage(0..5), repeated jumps, OOB clamping (-1, 99), UnlockAll idempotency
        var jumpStages = new Dictionary<string, object?>();
        for (int s = 0; s <= 5; s++)
        {
            GameState gj = CreateCampaign(db);
            AdvanceStage(gj, db, s);
            jumpStages[s.ToString()] = new Dictionary<string, object?>
            {
                ["party_count"] = gj.Party.Heroes.Count,
                ["unique_hero_count"] = gj.Party.Heroes.Select(h => h.HeroId).Distinct().Count(),
                ["features"] = CaptureAllFeatureFlags(gj),
                ["zones_accessible"] = CanonicalZones.ToDictionary(z => z, z => IsZoneAccessible(gj, db, z))
            };
        }

        GameState gRepeat = CreateCampaign(db);
        AdvanceStage(gRepeat, db, 3);
        int countAfterFirst3 = gRepeat.Party.Heroes.Count;
        AdvanceStage(gRepeat, db, 3);
        int countAfterSecond3 = gRepeat.Party.Heroes.Count;
        AdvanceStage(gRepeat, db, 5);
        int countAfter5 = gRepeat.Party.Heroes.Count;
        int uniqueAfter5 = gRepeat.Party.Heroes.Select(h => h.HeroId).Distinct().Count();

        GameState gNeg = CreateCampaign(db);
        AdvanceStage(gNeg, db, -1);
        GameState gHigh = CreateCampaign(db);
        AdvanceStage(gHigh, db, 99);

        GameState gUnlock = CreateCampaign(db);
        AdvanceStage(gUnlock, db, 3);
        UnlockAllProgression(gUnlock, db);
        UnlockAllProgression(gUnlock, db); // call twice for idempotency

        return new Dictionary<string, object?>
        {
            ["leader_cycling"] = leaderCycling,
            ["camp_rest"] = new Dictionary<string, object?>
            {
                ["prev_strain"] = rest1.PreviousDelveStrain,
                ["strain_after_rest"] = strainAfterRest1,
                ["all_recruited_healed"] = allThreeHealed,
                ["zero_rest_strain_after"] = strainAfterZeroRest,
                ["zero_rest_prev_strain"] = restZero.PreviousDelveStrain
            },
            ["jump_stages"] = jumpStages,
            ["repeated_jump"] = new Dictionary<string, object?>
            {
                ["after_first_3"] = countAfterFirst3,
                ["after_second_3"] = countAfterSecond3,
                ["after_5"] = countAfter5,
                ["unique_after_5"] = uniqueAfter5
            },
            ["oob_clamping"] = new Dictionary<string, object?>
            {
                ["neg1_party_count"] = gNeg.Party.Heroes.Count,
                ["neg1_unique_count"] = gNeg.Party.Heroes.Select(h => h.HeroId).Distinct().Count(),
                ["high99_party_count"] = gHigh.Party.Heroes.Count,
                ["high99_unique_count"] = gHigh.Party.Heroes.Select(h => h.HeroId).Distinct().Count()
            },
            ["unlock_all_twice"] = new Dictionary<string, object?>
            {
                ["party_count"] = gUnlock.Party.Heroes.Count,
                ["unique_hero_count"] = gUnlock.Party.Heroes.Select(h => h.HeroId).Distinct().Count(),
                ["front_len"] = gUnlock.Party.FrontIndices.Length,
                ["back_len"] = gUnlock.Party.BackIndices.Length,
                ["features"] = CaptureAllFeatureFlags(gUnlock),
                ["zones_accessible"] = CanonicalZones.ToDictionary(z => z, z => IsZoneAccessible(gUnlock, db, z))
            }
        };
    }

    // -------------------------------------------------------------------------
    // Sub-Probe 12: v1 Legacy Save Compat, Round-Trip, Corrupt JSON & Hot-Reload Negative
    // -------------------------------------------------------------------------

    private static Dictionary<string, object?> ProbeSavesAndHotReload(BalanceDatabase db, string dataDir, string cacheDir)
    {
        // A. Dynamic v1 legacy save (strip both "progression" and "Progression" from Sandbox JSON and reload)
        GameState sandboxOrig = GameState.CreateVerticalSliceDefault(db);
        JsonNode? rootNode = JsonNode.Parse(sandboxOrig.ToJson(indented: false));
        if (rootNode is JsonObject obj)
        {
            obj.Remove("progression");
            obj.Remove("Progression");
        }
        string legacyV1Json = rootNode!.ToJsonString();
        GameState restoredV1 = GameState.FromJson(legacyV1Json);

        // B. Stage 0 & Stage 3 round-trip JSON fidelity
        GameState g0 = CreateCampaign(db);
        string g0Json1 = g0.ToJson(indented: false);
        GameState g0Reloaded = GameState.FromJson(g0Json1);
        string g0Json2 = g0Reloaded.ToJson(indented: false);

        GameState g3 = CreateCampaign(db);
        AdvanceStage(g3, db, 3);
        string g3Json1 = g3.ToJson(indented: false);
        GameState g3Reloaded = GameState.FromJson(g3Json1);
        string g3Json2 = g3Reloaded.ToJson(indented: false);

        // C. Corrupt JSON rejection
        bool corruptThrewJsonException = false;
        try
        {
            _ = GameState.FromJson("{corrupt");
        }
        catch (JsonException)
        {
            corruptThrewJsonException = true;
        }

        // D. Isolated temp-dir BalanceDataLoader.ReloadFromDirectory negative validation
        string badDataDir = Path.Combine(cacheDir, "bad_data_hot_reload");
        if (Directory.Exists(badDataDir)) Directory.Delete(badDataDir, recursive: true);
        Directory.CreateDirectory(badDataDir);

        foreach (string srcFile in Directory.GetFiles(dataDir, "*.json"))
        {
            File.Copy(srcFile, Path.Combine(badDataDir, Path.GetFileName(srcFile)), overwrite: true);
        }

        string badWorldPath = Path.Combine(badDataDir, "world_slice.json");
        JsonNode? worldNode = JsonNode.Parse(File.ReadAllText(badWorldPath));
        if (worldNode is JsonObject worldObj && worldObj["story_beats"] is JsonArray beatsArr && beatsArr.Count > 1)
        {
            if (beatsArr[1] is JsonObject beat1Obj)
            {
                beat1Obj["recruit_hero_id"] = "hero_nonexistent";
            }
        }
        File.WriteAllText(badWorldPath, worldNode!.ToJsonString());

        BalanceReloadResult badReload = BalanceDataLoader.ReloadFromDirectory(badDataDir);
        Directory.Delete(badDataDir, recursive: true);

        return new Dictionary<string, object?>
        {
            ["v1_legacy"] = new Dictionary<string, object?>
            {
                ["start_mode"] = GetStartModeName(restoredV1),
                ["party_count"] = restoredV1.Party.Heroes.Count,
                ["features"] = CaptureAllFeatureFlags(restoredV1),
                ["zones_accessible"] = CanonicalZones.ToDictionary(z => z, z => IsZoneAccessible(restoredV1, db, z))
            },
            ["stage0_roundtrip"] = new Dictionary<string, object?>
            {
                ["byte_exact"] = string.Equals(g0Json1, g0Json2, StringComparison.Ordinal),
                ["party_count"] = g0Reloaded.Party.Heroes.Count,
                ["front_indices"] = g0Reloaded.Party.FrontIndices.ToList(),
                ["back_indices"] = g0Reloaded.Party.BackIndices.ToList()
            },
            ["stage3_roundtrip"] = new Dictionary<string, object?>
            {
                ["byte_exact"] = string.Equals(g3Json1, g3Json2, StringComparison.Ordinal),
                ["party_count"] = g3Reloaded.Party.Heroes.Count,
                ["front_indices"] = g3Reloaded.Party.FrontIndices.ToList(),
                ["back_indices"] = g3Reloaded.Party.BackIndices.ToList(),
                ["completed_beats"] = GetCompletedBeatIds(g3Reloaded),
                ["features"] = CaptureAllFeatureFlags(g3Reloaded),
                ["zones_accessible"] = CanonicalZones.ToDictionary(z => z, z => IsZoneAccessible(g3Reloaded, db, z))
            },
            ["corrupt_json_threw_json_exception"] = corruptThrewJsonException,
            ["bad_reload_success"] = badReload.Success,
            ["bad_reload_error_count"] = badReload.Errors.Count
        };
    }
}
