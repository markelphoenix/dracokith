using Dracokith.Core.Data;
using Dracokith.Core.Models;

namespace Dracokith.Core.Progression;

/// <summary>
/// Outcome of recruiting a playable hero into the active party via <see cref="StoryProgressionEngine.RecruitHero"/>.
/// </summary>
public sealed record HeroRecruitResult(
    bool Success,
    bool AlreadyRecruited,
    string HeroId,
    string HeroName,
    int Level,
    int AssignedSlotIndex,
    bool AssignedToBackRow,
    string? Error = null);

/// <summary>
/// Outcome of completing an authored story beat in <c>data/world_slice.json</c>.
/// </summary>
public sealed record StoryBeatCompletionResult(
    bool Success,
    bool AlreadyCompleted,
    string BeatId,
    int StageIndex,
    string Title,
    HeroRecruitResult? RecruitedHero,
    IReadOnlyList<string> NewlyUnlockedFeatureFlags,
    IReadOnlyList<string> NewlyUnlockedZoneIds,
    IReadOnlyList<string> NewlyUnlockedAspectIds,
    IReadOnlyList<string> NewlyUnlockedMentorIds,
    string? NextObjectiveText,
    string? MechanicSpotlightTitle,
    string? MechanicSpotlightBody,
    string? Error = null);

/// <summary>
/// UI-ready summary of the active campaign objective and next story target.
/// </summary>
public sealed record StoryObjectiveSummary(
    int CurrentStageIndex,
    string? NextBeatId,
    string? TargetZoneId,
    string? TargetId,
    string Title,
    string ObjectiveText,
    bool IsCampaignArcComplete);

/// <summary>
/// Pure deterministic engine driving Dracokith's 6-stage organic <c>Travel -&gt; Story Beat -&gt; Recruit</c>
/// onboarding loop (Stage 0 Solo Kael -&gt; Stage 5 Full 3+3 Party) while preserving full backward compatibility
/// with <see cref="GameStartMode.VerticalSliceSandbox"/>.
/// </summary>
public static class StoryProgressionEngine
{
    private const string KaelHeroId = "hero_kael";
    private const int DefaultCampaignStartingLevel = 10;

    /// <summary>
    /// Idempotently recruits <paramref name="heroId"/> at leader level (zero bench rot!) or
    /// <paramref name="levelOverride"/>, equips default gear, initializes full effective HP/AP,
    /// seeds Bond rank 1 for bondable companions, and assigns the hero to the first open Front (0..2)
    /// then Back (3..5) slot.
    /// </summary>
    public static HeroRecruitResult RecruitHero(
        GameState game,
        BalanceDatabase db,
        string heroId,
        int? levelOverride = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        game.Party.EnsureSlotArraysNormalized();

        if (string.IsNullOrWhiteSpace(heroId) || !db.Heroes.TryGetValue(heroId, out HeroDefinition? def))
        {
            return new HeroRecruitResult(
                false,
                false,
                heroId ?? string.Empty,
                string.Empty,
                0,
                PartyState.EmptySlot,
                false,
                $"Hero '{heroId}' does not exist in BalanceDatabase.");
        }

        HeroRuntimeState? existing = game.Party.GetHero(def.Id);
        if (existing is not null)
        {
            int existingSlot = game.Party.GetHeroSlotIndex(def.Id);
            if (existingSlot == PartyState.EmptySlot)
            {
                int existingIdx = game.Party.Heroes.IndexOf(existing);
                existingSlot = game.Party.AssignHeroToFirstOpenSlot(existingIdx);
            }

            return new HeroRecruitResult(
                true,
                true,
                def.Id,
                def.Name,
                existing.Level,
                existingSlot,
                existingSlot >= PartyState.SlotsPerRow);
        }

        int targetLevel = ResolveRecruitmentLevel(game, levelOverride);
        int totalLevelUps = Math.Max(0, targetLevel - 1);

        var heroState = new HeroRuntimeState
        {
            HeroId = def.Id,
            Level = targetLevel,
            Exp = 0,
            ExhaustionStacks = 0,
            HasDrained = false,
            ActiveMentorId = null,
            MentorHistory = totalLevelUps > 0
                ? [new MentorLevelSegment { MentorId = null, Levels = totalLevelUps }]
                : []
        };

        game.Party.Heroes.Add(heroState);
        game.Party.EquippedWeapons[def.Id] = def.DefaultEquipment.WeaponId;
        game.Party.EquippedArmor[def.Id] = def.DefaultEquipment.ArmorId;
        game.Party.EquippedAccessories[def.Id] = def.DefaultEquipment.AccessoryId;
        game.Mentors.CumulativeMentorGrowthDeltas[def.Id] = StatBlock.Zero;

        heroState.CurrentHp = MentorEngine.ComputeEffectiveMaxHp(game, db, heroState);
        heroState.CurrentAp = MentorEngine.ComputeEffectiveMaxAp(game, db, heroState);

        if (def.Romanceable || def.BroBond)
        {
            game.Bonds.AffinityScores.TryAdd(def.Id, 0);
            game.Bonds.BondRanks.TryAdd(def.Id, 1);
        }

        int assignedSlot = game.Party.AssignHeroToFirstOpenSlot(game.Party.Heroes.Count - 1);
        game.Party.EnsureSlotArraysNormalized();
        assignedSlot = game.Party.GetHeroSlotIndex(def.Id);

        return new HeroRecruitResult(
            true,
            false,
            def.Id,
            def.Name,
            targetLevel,
            assignedSlot,
            assignedSlot >= PartyState.SlotsPerRow);
    }

    /// <summary>
    /// Evaluates which uncompleted <see cref="StoryBeatDefinition"/> entries are eligible to fire for
    /// <paramref name="triggerType"/> and optional <paramref name="targetId"/> given current zone and prerequisites.
    /// Returns an empty list in <see cref="GameStartMode.VerticalSliceSandbox"/>.
    /// </summary>
    public static IReadOnlyList<StoryBeatDefinition> EvaluatePendingStoryBeats(
        GameState game,
        BalanceDatabase db,
        StoryBeatTriggerType triggerType,
        string? targetId = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (game.Progression.StartMode == GameStartMode.VerticalSliceSandbox)
        {
            return [];
        }

        var pending = new List<StoryBeatDefinition>();
        for (int i = 0; i < db.OrderedStoryBeats.Count; i++)
        {
            StoryBeatDefinition beat = db.OrderedStoryBeats[i];
            if (game.Progression.IsBeatCompleted(beat.Id))
            {
                continue;
            }

            if (triggerType != StoryBeatTriggerType.Manual &&
                !string.Equals(beat.ZoneId, game.ActiveZoneId, StringComparison.Ordinal))
            {
                continue;
            }

            bool primaryMatch = MatchesTrigger(beat.TriggerType, beat.TriggerTargetId, triggerType, targetId);
            bool alternateMatch = beat.AlternateTriggerType is { } altType &&
                                  MatchesTrigger(altType, beat.AlternateTriggerTargetId, triggerType, targetId);

            if (!primaryMatch && !alternateMatch)
            {
                continue;
            }

            if (!ArePrerequisitesMet(game, beat))
            {
                continue;
            }

            pending.Add(beat);
        }

        return pending;
    }

    /// <summary>
    /// Completes <paramref name="beatId"/> idempotently, enforcing prerequisites, recruiting any linked hero,
    /// unlocking features/zones/aspects/mentors, and updating the active objective.
    /// </summary>
    public static StoryBeatCompletionResult CompleteStoryBeat(
        GameState game,
        BalanceDatabase db,
        string beatId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(beatId) || !db.StoryBeats.TryGetValue(beatId, out StoryBeatDefinition? beat))
        {
            return new StoryBeatCompletionResult(
                false,
                false,
                beatId ?? string.Empty,
                game.Progression.CurrentStoryStage,
                string.Empty,
                null,
                [],
                [],
                [],
                [],
                null,
                null,
                null,
                $"Story beat '{beatId}' does not exist in BalanceDatabase.");
        }

        if (game.Progression.IsBeatCompleted(beat.Id))
        {
            return new StoryBeatCompletionResult(
                true,
                true,
                beat.Id,
                beat.StageIndex,
                beat.Title,
                null,
                [],
                [],
                [],
                [],
                beat.NextObjectiveText,
                beat.MechanicSpotlightTitle,
                beat.MechanicSpotlightBody);
        }

        List<string> missingPrereqs = GetMissingPrerequisites(game, beat);
        if (missingPrereqs.Count > 0)
        {
            return new StoryBeatCompletionResult(
                false,
                false,
                beat.Id,
                beat.StageIndex,
                beat.Title,
                null,
                [],
                [],
                [],
                [],
                null,
                null,
                null,
                $"Story beat '{beat.Id}' requires uncompleted prerequisite beat(s): {string.Join(", ", missingPrereqs)}.");
        }

        game.Progression.CompletedStoryBeatIds.Add(beat.Id);
        game.Progression.CurrentStoryStage = Math.Max(game.Progression.CurrentStoryStage, beat.StageIndex);

        HeroRecruitResult? recruitResult = null;
        if (!string.IsNullOrWhiteSpace(beat.RecruitHeroId))
        {
            recruitResult = RecruitHero(game, db, beat.RecruitHeroId);
        }

        var newlyUnlockedFeatures = new List<string>();
        for (int i = 0; i < beat.UnlocksFeatureFlags.Count; i++)
        {
            string flag = beat.UnlocksFeatureFlags[i];
            if (game.Progression.UnlockedFeatureFlags.Add(flag))
            {
                newlyUnlockedFeatures.Add(flag);
            }
        }

        var newlyUnlockedZones = new List<string>();
        for (int i = 0; i < beat.UnlocksZoneIds.Count; i++)
        {
            string zoneId = beat.UnlocksZoneIds[i];
            if (game.Progression.UnlockedZoneIds.Add(zoneId))
            {
                newlyUnlockedZones.Add(zoneId);
            }
        }

        var newlyUnlockedAspects = new List<string>();
        for (int i = 0; i < beat.UnlocksAspectIds.Count; i++)
        {
            string aspectId = beat.UnlocksAspectIds[i];
            if (game.Party.UnlockedAspectIds.Add(aspectId))
            {
                newlyUnlockedAspects.Add(aspectId);
            }
        }

        var newlyUnlockedMentors = new List<string>();
        for (int i = 0; i < beat.UnlocksMentorIds.Count; i++)
        {
            string mentorId = beat.UnlocksMentorIds[i];
            if (MentorEngine.UnlockMentor(game, db, mentorId))
            {
                newlyUnlockedMentors.Add(mentorId);
            }
        }

        if (!string.IsNullOrWhiteSpace(beat.NextObjectiveText))
        {
            game.Progression.CurrentObjectiveText = beat.NextObjectiveText;
        }

        StoryBeatDefinition? nextUncompleted = FindNextUncompletedBeat(game, db);
        game.Progression.ActiveObjectiveBeatId = nextUncompleted?.Id;

        return new StoryBeatCompletionResult(
            true,
            false,
            beat.Id,
            beat.StageIndex,
            beat.Title,
            recruitResult,
            newlyUnlockedFeatures,
            newlyUnlockedZones,
            newlyUnlockedAspects,
            newlyUnlockedMentors,
            beat.NextObjectiveText,
            beat.MechanicSpotlightTitle,
            beat.MechanicSpotlightBody);
    }

    /// <summary>
    /// Returns the active campaign objective summary for Exploration HUD / World Map pin rendering.
    /// </summary>
    public static StoryObjectiveSummary? GetCurrentObjective(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (game.Progression.StartMode == GameStartMode.VerticalSliceSandbox)
        {
            string sandboxObjective = !string.IsNullOrWhiteSpace(game.Progression.CurrentObjectiveText)
                ? game.Progression.CurrentObjectiveText
                : "All 6 heroes and Sunspire Reach zones are unlocked. Explore Alderbrook Vale, Hearthward Haven, and the Sunken Reliquary of Veyl freely.";

            return new StoryObjectiveSummary(
                game.Progression.CurrentStoryStage,
                null,
                "zone_ancient_ruins",
                null,
                "Full-Roster Sandbox",
                sandboxObjective,
                true);
        }

        StoryBeatDefinition? nextBeat = FindNextUncompletedBeat(game, db);
        if (nextBeat is not null)
        {
            string objectiveText = !string.IsNullOrWhiteSpace(game.Progression.CurrentObjectiveText)
                ? game.Progression.CurrentObjectiveText
                : nextBeat.NextObjectiveText;

            return new StoryObjectiveSummary(
                game.Progression.CurrentStoryStage,
                nextBeat.Id,
                nextBeat.ZoneId,
                nextBeat.TriggerTargetId,
                nextBeat.Title,
                objectiveText,
                false);
        }

        StoryBeatDefinition? finalBeat = db.OrderedStoryBeats.Count > 0 ? db.OrderedStoryBeats[^1] : null;
        string finalObjective = !string.IsNullOrWhiteSpace(game.Progression.CurrentObjectiveText)
            ? game.Progression.CurrentObjectiveText
            : finalBeat?.NextObjectiveText
              ?? "Enter the Sunken Reliquary of Veyl and challenge its three guardians.";

        return new StoryObjectiveSummary(
            game.Progression.CurrentStoryStage,
            null,
            "zone_ancient_ruins",
            null,
            "Sunken Reliquary of Veyl",
            finalObjective,
            true);
    }

    /// <summary>
    /// Returns whether <paramref name="zoneId"/> exists and is currently accessible in the active progression mode.
    /// </summary>
    public static bool IsZoneAccessible(GameState game, BalanceDatabase db, string zoneId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(zoneId) || !db.Zones.ContainsKey(zoneId))
        {
            return false;
        }

        return game.Progression.StartMode == GameStartMode.VerticalSliceSandbox ||
               game.Progression.IsZoneUnlocked(zoneId);
    }

    /// <summary>
    /// Deterministically and idempotently advances <paramref name="game"/> through every story beat
    /// with <see cref="StoryBeatDefinition.StageIndex"/> less than or equal to <paramref name="targetStageIndex"/>.
    /// </summary>
    public static void AdvanceToStoryStage(GameState game, BalanceDatabase db, int targetStageIndex)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int maxStage = db.OrderedStoryBeats.Count > 0 ? db.OrderedStoryBeats[^1].StageIndex : 5;
        int clamped = Math.Clamp(targetStageIndex, 0, maxStage);

        bool progressed;
        do
        {
            progressed = false;
            for (int i = 0; i < db.OrderedStoryBeats.Count; i++)
            {
                StoryBeatDefinition beat = db.OrderedStoryBeats[i];
                if (beat.StageIndex <= clamped && !game.Progression.IsBeatCompleted(beat.Id))
                {
                    StoryBeatCompletionResult res = CompleteStoryBeat(game, db, beat.Id);
                    if (res.Success && !res.AlreadyCompleted)
                    {
                        progressed = true;
                    }
                }
            }
        }
        while (progressed);

        game.Progression.CurrentStoryStage = Math.Max(game.Progression.CurrentStoryStage, clamped);
        game.Party.EnsureSlotArraysNormalized();
    }

    /// <summary>
    /// Idempotently completes all story beats, recruits all 6 heroes in canonical slot order,
    /// and unlocks all 13 canonical feature flags and all zones.
    /// </summary>
    public static void UnlockAllCampaignProgression(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        bool progressed;
        do
        {
            progressed = false;
            for (int i = 0; i < db.OrderedStoryBeats.Count; i++)
            {
                StoryBeatDefinition beat = db.OrderedStoryBeats[i];
                if (!game.Progression.IsBeatCompleted(beat.Id))
                {
                    StoryBeatCompletionResult res = CompleteStoryBeat(game, db, beat.Id);
                    if (res.Success && !res.AlreadyCompleted)
                    {
                        progressed = true;
                    }
                }
            }
        }
        while (progressed);

        List<HeroDefinition> orderedHeroes = db.Heroes.Values
            .OrderBy(h => h.StartingSlot)
            .ThenBy(h => h.Id, StringComparer.Ordinal)
            .ToList();

        for (int i = 0; i < orderedHeroes.Count; i++)
        {
            if (!game.Party.HasHero(orderedHeroes[i].Id))
            {
                RecruitHero(game, db, orderedHeroes[i].Id);
            }
        }

        for (int i = 0; i < CanonicalFeatureFlags.AllList.Count; i++)
        {
            game.Progression.UnlockedFeatureFlags.Add(CanonicalFeatureFlags.AllList[i]);
        }

        foreach (string zoneId in db.Zones.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            game.Progression.UnlockedZoneIds.Add(zoneId);
        }

        int maxStage = db.OrderedStoryBeats.Count > 0 ? db.OrderedStoryBeats[^1].StageIndex : 5;
        game.Progression.CurrentStoryStage = Math.Max(game.Progression.CurrentStoryStage, maxStage);
        game.Progression.ActiveObjectiveBeatId = null;
        if (db.OrderedStoryBeats.Count > 0 && string.IsNullOrWhiteSpace(game.Progression.CurrentObjectiveText))
        {
            game.Progression.CurrentObjectiveText = db.OrderedStoryBeats[^1].NextObjectiveText;
        }

        game.Party.EnsureSlotArraysNormalized();
    }

    private static int ResolveRecruitmentLevel(GameState game, int? levelOverride)
    {
        int rawLevel;
        if (levelOverride.HasValue)
        {
            rawLevel = levelOverride.Value;
        }
        else if (game.Party.GetHero(KaelHeroId) is { } kael)
        {
            rawLevel = kael.Level;
        }
        else if (game.Party.Heroes.Count > 0)
        {
            int max = 1;
            for (int i = 0; i < game.Party.Heroes.Count; i++)
            {
                if (game.Party.Heroes[i].Level > max)
                {
                    max = game.Party.Heroes[i].Level;
                }
            }

            rawLevel = max;
        }
        else
        {
            rawLevel = DefaultCampaignStartingLevel;
        }

        return Math.Clamp(rawLevel, 1, MentorEngine.MaxHeroLevel);
    }

    private static bool MatchesTrigger(
        StoryBeatTriggerType expectedType,
        string? expectedTargetId,
        StoryBeatTriggerType actualType,
        string? actualTargetId)
    {
        if (expectedType != actualType)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(expectedTargetId))
        {
            return true;
        }

        return string.Equals(expectedTargetId, actualTargetId, StringComparison.Ordinal);
    }

    private static bool ArePrerequisitesMet(GameState game, StoryBeatDefinition beat)
    {
        for (int i = 0; i < beat.PrerequisiteBeatIds.Count; i++)
        {
            if (!game.Progression.IsBeatCompleted(beat.PrerequisiteBeatIds[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static List<string> GetMissingPrerequisites(GameState game, StoryBeatDefinition beat)
    {
        var missing = new List<string>();
        for (int i = 0; i < beat.PrerequisiteBeatIds.Count; i++)
        {
            string prereqId = beat.PrerequisiteBeatIds[i];
            if (!game.Progression.IsBeatCompleted(prereqId))
            {
                missing.Add(prereqId);
            }
        }

        return missing;
    }

    private static StoryBeatDefinition? FindNextUncompletedBeat(GameState game, BalanceDatabase db)
    {
        for (int i = 0; i < db.OrderedStoryBeats.Count; i++)
        {
            StoryBeatDefinition beat = db.OrderedStoryBeats[i];
            if (!game.Progression.IsBeatCompleted(beat.Id))
            {
                return beat;
            }
        }

        return null;
    }
}
