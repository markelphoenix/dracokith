using Dracokith.Core.Data;
using Dracokith.Core.Models;

namespace Dracokith.Core.Progression;

/// <summary>
/// Current party-wide Insight Pip progress for a single Azure Rune enemy skill (§7.1).
/// </summary>
public sealed record SkillInsightStatus(
    string SkillId,
    int CurrentPips,
    int RequiredPips,
    bool IsLearned);

/// <summary>
/// Result of registering a free <c>Scan</c> on an enemy bestiary entry (§7.1).
/// </summary>
public sealed record ScanResult(
    bool Success,
    bool WasNewlyScanned,
    string EnemyId,
    int TotalScannedCount,
    IReadOnlyList<SkillInsightStatus> AzureRuneSkills,
    IReadOnlyList<MentorFeatUnlock> UnlockedMentorFeats,
    string? Error = null);

/// <summary>
/// Result of advancing Insight Pips on an Azure Rune enemy skill via Guard-Observe or Weakness-Break (§7.1).
/// </summary>
public sealed record SkillInsightResult(
    bool Success,
    string SkillId,
    int PipsAdded,
    int CurrentPips,
    int RequiredPips,
    bool NewlyLearned,
    bool AlreadyLearned,
    IReadOnlyList<MentorFeatUnlock> UnlockedMentorFeats,
    string? Error = null);

/// <summary>
/// Result of equipping or unequipping a skill from the open Party Skill Codex (0 cost, zero singleton caps).
/// </summary>
public sealed record CodexEquipResult(
    bool Success,
    string HeroId,
    string SkillId,
    int EquippedSlotCount,
    int MaxSlots,
    string? Error = null);

/// <summary>
/// Manages free Bestiary <c>Scan</c> registration, deterministic Guard-Observe and Weakness-Break
/// Insight Pip skill learning, and the completely open Party Skill Codex (up to 8 slots per hero,
/// zero Skill Ink cost, zero singleton caps) (§7.1).
/// </summary>
public static class SkillCodexEngine
{
    /// <summary>
    /// Registers a free <c>Scan</c> for <paramref name="enemyId"/> into <see cref="PartyState.ScannedEnemyIds"/>,
    /// returning current Azure Rune Insight Pip progress and unlocking any qualified Mentor scan feats.
    /// </summary>
    public static ScanResult RegisterScan(GameState game, BalanceDatabase db, string enemyId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(enemyId) || !db.Enemies.TryGetValue(enemyId, out EnemyDefinition? enemy))
        {
            return new ScanResult(false, false, enemyId, game.Party.ScannedEnemyIds.Count, [], [], $"Enemy '{enemyId}' does not exist.");
        }

        bool wasNew = game.Party.ScannedEnemyIds.Add(enemyId);
        MentorFeatProgressResult featProgress = MentorEngine.SetFeatMetricValue(
            game,
            db,
            CanonicalFeatMetrics.BestiaryEntriesScanned,
            game.Party.ScannedEnemyIds.Count);

        IReadOnlyList<SkillInsightStatus> azureSkills = GetEnemyAzureRuneStatuses(game, db, enemy);

        return new ScanResult(
            true,
            wasNew,
            enemyId,
            game.Party.ScannedEnemyIds.Count,
            azureSkills,
            featProgress.NewlyUnlockedFeats);
    }

    /// <summary>
    /// Records an enemy defeat in the party Bestiary kill log.
    /// </summary>
    public static bool RecordBestiaryKill(GameState game, BalanceDatabase db, string enemyId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(enemyId) || !db.Enemies.ContainsKey(enemyId))
        {
            return false;
        }

        return game.Party.BestiaryKilledEnemyIds.Add(enemyId);
    }

    /// <summary>
    /// Computes how many Guard-Observe Insight Pips a single guarding hero contributes:
    /// base <c>1</c>, <c>+1</c> if apprenticed to <c>mentor_osric</c> (<c>creed_field_scholar</c>),
    /// and <c>+1</c> if <c>meal_sweet_orchard_tart</c> (<c>guard_insight_bonus</c>) is active (stacking up to <c>+3</c>) (§7.1).
    /// </summary>
    public static int GetGuardInsightPipsForHero(GameState game, BalanceDatabase db, string heroId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int pips = 1;

        if (MentorEngine.HeroHasCreed(game, db, heroId, CanonicalCreedIds.FieldScholar))
        {
            pips += 1;
        }

        if (!string.IsNullOrWhiteSpace(game.Party.ActiveMealId) &&
            db.Meals.TryGetValue(game.Party.ActiveMealId, out MealDefinition? activeMeal) &&
            activeMeal.Buffs.GuardInsightBonus > 0)
        {
            pips += activeMeal.Buffs.GuardInsightBonus;
        }

        return pips;
    }

    /// <summary>
    /// Processes Guard-Observe learning when an enemy uses an Azure Rune skill while one or more
    /// living Front-Row heroes are guarding (§7.1).
    /// </summary>
    public static SkillInsightResult RecordGuardObserve(
        GameState game,
        BalanceDatabase db,
        string skillId,
        IEnumerable<string> guardingHeroIds)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(guardingHeroIds);

        if (string.IsNullOrWhiteSpace(skillId) || !db.Skills.TryGetValue(skillId, out SkillDefinition? skill))
        {
            return new SkillInsightResult(false, skillId, 0, 0, 0, false, false, [], $"Skill '{skillId}' does not exist.");
        }

        if (!skill.AzureRune)
        {
            return new SkillInsightResult(false, skillId, 0, 0, 0, false, false, [], $"Skill '{skillId}' is not an Azure Rune learnable skill.");
        }

        var distinctHeroes = new HashSet<string>(StringComparer.Ordinal);
        int totalPips = 0;

        foreach (string heroId in guardingHeroIds)
        {
            if (string.IsNullOrWhiteSpace(heroId) || !distinctHeroes.Add(heroId))
            {
                continue;
            }

            if (game.Party.GetHero(heroId) is not null)
            {
                totalPips += GetGuardInsightPipsForHero(game, db, heroId);
            }
        }

        return AddInsightPipsInternal(game, db, skill, totalPips);
    }

    /// <summary>
    /// Convenience overload processing Guard-Observe learning for a single guarding hero (§7.1).
    /// </summary>
    public static SkillInsightResult RecordGuardObserve(
        GameState game,
        BalanceDatabase db,
        string skillId,
        string guardingHeroId)
    {
        return RecordGuardObserve(game, db, skillId, [guardingHeroId]);
    }

    /// <summary>
    /// Processes deterministic Weakness-Break / Stagger-Break skill learning on <paramref name="enemyId"/>:
    /// grants <paramref name="pipsPerSkill"/> (default <c>1</c>) Insight Pip to every Azure Rune skill
    /// carried by that enemy—completing 1-pip skills instantaneously and 2-pip skills in 2 breaks
    /// or 1 Guard + 1 Break (§7.1).
    /// </summary>
    public static IReadOnlyList<SkillInsightResult> RecordWeaknessBreak(
        GameState game,
        BalanceDatabase db,
        string enemyId,
        int pipsPerSkill = 1)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (pipsPerSkill <= 0 || string.IsNullOrWhiteSpace(enemyId) || !db.Enemies.TryGetValue(enemyId, out EnemyDefinition? enemy))
        {
            return [];
        }

        var results = new List<SkillInsightResult>(enemy.AzureRuneSkillIds.Count);
        for (int i = 0; i < enemy.AzureRuneSkillIds.Count; i++)
        {
            string skillId = enemy.AzureRuneSkillIds[i];
            if (db.Skills.TryGetValue(skillId, out SkillDefinition? skill) && skill.AzureRune)
            {
                results.Add(AddInsightPipsInternal(game, db, skill, pipsPerSkill));
            }
        }

        return results;
    }

    /// <summary>
    /// Directly unlocks a codex skill into the open Party Skill Codex (used by rewards or debug tools)
    /// and synchronizes <see cref="CanonicalFeatMetrics.EnemyCodexSkillsLearned"/> when applicable.
    /// </summary>
    public static SkillInsightResult UnlockCodexSkill(GameState game, BalanceDatabase db, string skillId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(skillId) || !db.Skills.TryGetValue(skillId, out SkillDefinition? skill))
        {
            return new SkillInsightResult(false, skillId, 0, 0, 0, false, false, [], $"Skill '{skillId}' does not exist.");
        }

        int requiredPips = Math.Max(0, skill.InsightPipsRequired);
        bool alreadyLearned = IsSkillUnlockedInCodex(game, skillId);

        if (requiredPips > 0)
        {
            int currentPips = GetCurrentInsightPips(game, skillId);
            game.Party.SkillInsightPips[skillId] = Math.Max(currentPips, requiredPips);
        }

        bool added = game.Party.LearnedCodexSkillIds.Add(skillId);
        if (skill.Category == SkillCategory.CodexMentor)
        {
            game.Mentors.UnlockedMentorSkillIds.Add(skillId);
        }

        IReadOnlyList<MentorFeatUnlock> featUnlocks = [];
        if (skill.Category == SkillCategory.CodexEnemy)
        {
            featUnlocks = SyncEnemyCodexSkillsLearnedFeat(game, db);
        }

        return new SkillInsightResult(
            true,
            skillId,
            alreadyLearned ? 0 : requiredPips,
            GetCurrentInsightPips(game, skillId),
            requiredPips,
            !alreadyLearned && added,
            alreadyLearned,
            featUnlocks);
    }

    /// <summary>
    /// Returns whether <paramref name="skillId"/> is unlocked in the shared Party Skill Codex.
    /// </summary>
    public static bool IsSkillUnlockedInCodex(GameState game, string skillId)
    {
        ArgumentNullException.ThrowIfNull(game);
        return !string.IsNullOrWhiteSpace(skillId) &&
               (game.Party.LearnedCodexSkillIds.Contains(skillId) ||
                game.Mentors.UnlockedMentorSkillIds.Contains(skillId));
    }

    /// <summary>
    /// Returns all unlocked skills in the shared open Party Skill Codex, sorted deterministically.
    /// </summary>
    public static IReadOnlyList<string> GetAllUnlockedCodexSkills(GameState game)
    {
        ArgumentNullException.ThrowIfNull(game);

        var combined = new HashSet<string>(game.Party.LearnedCodexSkillIds, StringComparer.Ordinal);
        foreach (string mentorSkill in game.Mentors.UnlockedMentorSkillIds)
        {
            combined.Add(mentorSkill);
        }

        return combined.OrderBy(id => id, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Returns current Insight Pip progress for <paramref name="skillId"/>.
    /// </summary>
    public static SkillInsightStatus GetInsightStatus(GameState game, BalanceDatabase db, string skillId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int required = db.Skills.TryGetValue(skillId, out SkillDefinition? skill)
            ? Math.Max(1, skill.InsightPipsRequired)
            : 1;
        int current = GetCurrentInsightPips(game, skillId);
        bool learned = IsSkillUnlockedInCodex(game, skillId);

        return new SkillInsightStatus(skillId, learned ? Math.Max(current, required) : current, required, learned);
    }

    /// <summary>
    /// Returns Insight Pip statuses for every Azure Rune skill carried by <paramref name="enemy"/>.
    /// </summary>
    public static IReadOnlyList<SkillInsightStatus> GetEnemyAzureRuneStatuses(
        GameState game,
        BalanceDatabase db,
        EnemyDefinition enemy)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(enemy);

        var list = new List<SkillInsightStatus>(enemy.AzureRuneSkillIds.Count);
        for (int i = 0; i < enemy.AzureRuneSkillIds.Count; i++)
        {
            list.Add(GetInsightStatus(game, db, enemy.AzureRuneSkillIds[i]));
        }

        return list;
    }

    /// <summary>
    /// Equips an unlocked Codex skill onto <paramref name="heroId"/> (up to 8 slots per hero,
    /// ZERO Skill Ink cost, ZERO singleton caps — all 6 heroes may simultaneously equip the same skill!) (§7.1).
    /// </summary>
    public static CodexEquipResult EquipSkill(
        GameState game,
        BalanceDatabase db,
        string heroId,
        string skillId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        HeroRuntimeState? hero = game.Party.GetHero(heroId);
        if (hero is null)
        {
            return new CodexEquipResult(false, heroId, skillId, 0, HeroRuntimeState.MaxEquippedCodexSkills, $"Hero '{heroId}' not found in party.");
        }

        if (string.IsNullOrWhiteSpace(skillId) || !db.Skills.ContainsKey(skillId))
        {
            return new CodexEquipResult(
                false,
                heroId,
                skillId,
                hero.EquippedCodexSkillIds.Count,
                HeroRuntimeState.MaxEquippedCodexSkills,
                $"Skill '{skillId}' does not exist.");
        }

        if (!IsSkillUnlockedInCodex(game, skillId))
        {
            return new CodexEquipResult(
                false,
                heroId,
                skillId,
                hero.EquippedCodexSkillIds.Count,
                HeroRuntimeState.MaxEquippedCodexSkills,
                $"Skill '{skillId}' is not unlocked in the Party Skill Codex.");
        }

        if (hero.EquippedCodexSkillIds.Contains(skillId, StringComparer.Ordinal))
        {
            return new CodexEquipResult(
                false,
                heroId,
                skillId,
                hero.EquippedCodexSkillIds.Count,
                HeroRuntimeState.MaxEquippedCodexSkills,
                $"Hero '{heroId}' already has '{skillId}' equipped.");
        }

        if (hero.EquippedCodexSkillIds.Count >= HeroRuntimeState.MaxEquippedCodexSkills)
        {
            return new CodexEquipResult(
                false,
                heroId,
                skillId,
                hero.EquippedCodexSkillIds.Count,
                HeroRuntimeState.MaxEquippedCodexSkills,
                $"Hero '{heroId}' already has the maximum {HeroRuntimeState.MaxEquippedCodexSkills} Codex skills equipped.");
        }

        hero.EquippedCodexSkillIds.Add(skillId);
        return new CodexEquipResult(
            true,
            heroId,
            skillId,
            hero.EquippedCodexSkillIds.Count,
            HeroRuntimeState.MaxEquippedCodexSkills);
    }

    /// <summary>
    /// Unequips a Codex skill from <paramref name="heroId"/> freely (0 cost).
    /// </summary>
    public static CodexEquipResult UnequipSkill(GameState game, string heroId, string skillId)
    {
        ArgumentNullException.ThrowIfNull(game);

        HeroRuntimeState? hero = game.Party.GetHero(heroId);
        if (hero is null)
        {
            return new CodexEquipResult(false, heroId, skillId, 0, HeroRuntimeState.MaxEquippedCodexSkills, $"Hero '{heroId}' not found in party.");
        }

        int index = hero.EquippedCodexSkillIds.FindIndex(id => string.Equals(id, skillId, StringComparison.Ordinal));
        if (index < 0)
        {
            return new CodexEquipResult(
                false,
                heroId,
                skillId,
                hero.EquippedCodexSkillIds.Count,
                HeroRuntimeState.MaxEquippedCodexSkills,
                $"Hero '{heroId}' does not have '{skillId}' equipped.");
        }

        hero.EquippedCodexSkillIds.RemoveAt(index);
        return new CodexEquipResult(
            true,
            heroId,
            skillId,
            hero.EquippedCodexSkillIds.Count,
            HeroRuntimeState.MaxEquippedCodexSkills);
    }

    /// <summary>
    /// Returns all active combat skills available to <paramref name="heroId"/> in human form:
    /// innate base skills plus equipped open-codex skills (deduplicated, preserving order).
    /// </summary>
    public static IReadOnlyList<string> GetHeroAvailableCombatSkills(
        GameState game,
        BalanceDatabase db,
        string heroId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        HeroRuntimeState? hero = game.Party.GetHero(heroId);
        if (hero is null || !db.Heroes.TryGetValue(heroId, out HeroDefinition? heroDef))
        {
            return [];
        }

        var result = new List<string>(heroDef.BaseSkillIds.Count + hero.EquippedCodexSkillIds.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < heroDef.BaseSkillIds.Count; i++)
        {
            string id = heroDef.BaseSkillIds[i];
            if (seen.Add(id))
            {
                result.Add(id);
            }
        }

        for (int i = 0; i < hero.EquippedCodexSkillIds.Count; i++)
        {
            string id = hero.EquippedCodexSkillIds[i];
            if (seen.Add(id))
            {
                result.Add(id);
            }
        }

        return result;
    }

    private static int GetCurrentInsightPips(GameState game, string skillId) =>
        game.Party.SkillInsightPips.TryGetValue(skillId, out int pips) ? pips : 0;

    private static SkillInsightResult AddInsightPipsInternal(
        GameState game,
        BalanceDatabase db,
        SkillDefinition skill,
        int pipsToAdd)
    {
        int requiredPips = Math.Max(1, skill.InsightPipsRequired);
        if (IsSkillUnlockedInCodex(game, skill.Id))
        {
            int existing = Math.Max(GetCurrentInsightPips(game, skill.Id), requiredPips);
            return new SkillInsightResult(true, skill.Id, 0, existing, requiredPips, false, true, []);
        }

        if (pipsToAdd <= 0)
        {
            return new SkillInsightResult(true, skill.Id, 0, GetCurrentInsightPips(game, skill.Id), requiredPips, false, false, []);
        }

        int newPips = Math.Min(requiredPips, GetCurrentInsightPips(game, skill.Id) + pipsToAdd);
        game.Party.SkillInsightPips[skill.Id] = newPips;

        bool newlyLearned = false;
        IReadOnlyList<MentorFeatUnlock> featUnlocks = [];

        if (newPips >= requiredPips)
        {
            newlyLearned = game.Party.LearnedCodexSkillIds.Add(skill.Id);
            if (skill.Category == SkillCategory.CodexEnemy)
            {
                featUnlocks = SyncEnemyCodexSkillsLearnedFeat(game, db);
            }
        }

        return new SkillInsightResult(
            true,
            skill.Id,
            pipsToAdd,
            newPips,
            requiredPips,
            newlyLearned,
            false,
            featUnlocks);
    }

    private static IReadOnlyList<MentorFeatUnlock> SyncEnemyCodexSkillsLearnedFeat(
        GameState game,
        BalanceDatabase db)
    {
        int enemyCodexCount = 0;
        foreach (string learnedId in game.Party.LearnedCodexSkillIds)
        {
            if (db.Skills.TryGetValue(learnedId, out SkillDefinition? skill) &&
                skill.Category == SkillCategory.CodexEnemy)
            {
                enemyCodexCount++;
            }
        }

        MentorFeatProgressResult progress = MentorEngine.SetFeatMetricValue(
            game,
            db,
            CanonicalFeatMetrics.EnemyCodexSkillsLearned,
            enemyCodexCount);
        return progress.NewlyUnlockedFeats;
    }
}
