using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;

namespace Dracokith.Core.MetaLoops;

/// <summary>
/// Result of advancing deterministic Haven battle ticks (1 battle / discovery = 1 tick; zero real-time timers).
/// </summary>
public sealed record HavenTickResult(
    int TicksApplied,
    int TotalBattleTicks,
    IReadOnlyList<string> CompletedPlotIds,
    IReadOnlyList<MentorFeatUnlock> UnlockedMentorFeats);

/// <summary>
/// Result of starting a Haven plot tier upgrade.
/// </summary>
public sealed record PlotUpgradeStartResult(
    bool Success,
    string PlotId,
    int TargetTier,
    int RequiredTicks,
    int GoldPaid,
    bool HasSpecialtyResidentBonus,
    string? Error = null);

/// <summary>
/// Result of freely reassigning one of the 4 Haven residents (0 cost, zero permadeath/lockouts).
/// </summary>
public sealed record ResidentAssignResult(
    bool Success,
    string ResidentId,
    string? PreviousPlotId,
    string NewPlotId,
    bool IsSpecialtyMatch,
    string? Error = null);

/// <summary>
/// Priced stock item currently available at a Haven plot shop (incorporating specialty resident discounts).
/// </summary>
public sealed record PlotStockEntry(
    string ItemId,
    int BaseGoldPrice,
    int EffectiveGoldPrice,
    bool DiscountApplied);

/// <summary>
/// Result of purchasing a stock item from a Haven plot shop.
/// </summary>
public sealed record PlotPurchaseResult(
    bool Success,
    string PlotId,
    string ItemId,
    int Quantity,
    int TotalGoldPaid,
    bool DiscountApplied,
    string? Error = null);

/// <summary>
/// Result of crafting a recipe at the Artisan Forge (<c>plot_forge</c>).
/// </summary>
public sealed record ForgeCraftResult(
    bool Success,
    string RecipeId,
    string OutputItemId,
    int GoldPaid,
    bool DiscountApplied,
    string? Error = null);

/// <summary>
/// Result of clearing a Combat Arena / Boss Rush challenge (<c>plot_arena</c>).
/// </summary>
public sealed record ArenaClearResult(
    bool Success,
    string ChallengeId,
    bool IsFirstClear,
    IReadOnlyList<string> RewardItemIds,
    int GoldAwarded,
    int PartyXpBankAwarded,
    HavenTickResult? TickResult,
    string? Error = null);

/// <summary>
/// Manages Hearthward Haven (<c>zone_frontier_haven</c>): deterministic battle-ticked construction
/// (ZERO real-time idle timers!), 4 buildable plots, 4 freely reassignable multi-clan residents
/// (zero permadeath/lockouts), Forge crafting &amp; shop stock, Combat Arena / Boss Rush challenges,
/// Practice Golem mode configuration, and <c>mentor_halda</c> Haven feats (§4.4 of Cast Spec, §9.3 &amp; §10.7).
/// </summary>
public static class HavenEngine
{
    public const string ForgePlotId = "plot_forge";
    public const string FieldcraftPlotId = "plot_fieldcraft";
    public const string ArenaPlotId = "plot_arena";
    public const string RespecShrinePlotId = "plot_respec_shrine";
    public const double CorvoArenaBonusMult = 1.15;

    /// <summary>
    /// Advances Hearthward Haven by <paramref name="ticks"/> deterministic battle/discovery ticks
    /// (1 battle or first-time secret = 1 tick; ZERO real-time clocks), completing any plot upgrades
    /// reaching 0 remaining ticks and updating <c>haven_ticks_earned</c> &amp; <c>haven_plots_tier2</c> Mentor feats (§9.3).
    /// </summary>
    public static HavenTickResult AdvanceBattleTicks(
        GameState game,
        BalanceDatabase db,
        int ticks = 1)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (ticks <= 0)
        {
            return new HavenTickResult(0, game.Haven.TotalBattleTicks, [], []);
        }

        game.Haven.TotalBattleTicks += ticks;
        var completedPlots = new List<string>();

        foreach (HavenPlotDefinition plot in db.HavenPlots.Values.OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            if (game.Haven.PlotUpgradeInProgress.TryGetValue(plot.Id, out bool inProgress) && inProgress)
            {
                int currentRemaining = game.Haven.PlotUpgradeTicksRemaining.TryGetValue(plot.Id, out int rem) ? rem : 0;
                int nextRemaining = Math.Max(0, currentRemaining - ticks);
                game.Haven.PlotUpgradeTicksRemaining[plot.Id] = nextRemaining;

                if (nextRemaining == 0)
                {
                    int currentLevel = game.Haven.GetPlotLevel(plot.Id);
                    int nextLevel = Math.Min(plot.MaxTier, currentLevel + 1);
                    game.Haven.PlotLevels[plot.Id] = nextLevel;
                    game.Haven.PlotUpgradeInProgress[plot.Id] = false;
                    completedPlots.Add(plot.Id);
                }
            }
        }

        var unlockedFeats = new List<MentorFeatUnlock>();

        MentorFeatProgressResult ticksFeat = MentorEngine.SetFeatMetricValue(
            game,
            db,
            CanonicalFeatMetrics.HavenTicksEarned,
            game.Haven.TotalBattleTicks);
        unlockedFeats.AddRange(ticksFeat.NewlyUnlockedFeats);

        int tier2Count = CountPlotsAtTierOrHigher(game, db, 2);
        MentorFeatProgressResult tier2Feat = MentorEngine.SetFeatMetricValue(
            game,
            db,
            CanonicalFeatMetrics.HavenPlotsTier2,
            tier2Count);
        unlockedFeats.AddRange(tier2Feat.NewlyUnlockedFeats);

        return new HavenTickResult(ticks, game.Haven.TotalBattleTicks, completedPlots, unlockedFeats);
    }

    /// <summary>
    /// Returns whether <paramref name="plotId"/> currently has its matching specialty resident assigned.
    /// </summary>
    public static bool IsSpecialtyResidentAssigned(GameState game, BalanceDatabase db, string plotId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(plotId) || !db.HavenPlots.TryGetValue(plotId, out HavenPlotDefinition? plot))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(plot.SpecialtyResidentId))
        {
            return false;
        }

        return game.Haven.ResidentAssignments.TryGetValue(plot.SpecialtyResidentId, out string? assignedPlotId) &&
               string.Equals(assignedPlotId, plot.Id, StringComparison.Ordinal);
    }

    /// <summary>
    /// Computes the effective discount percentage [0.0..1.0] active on <paramref name="plotId"/>
    /// from its assigned specialty resident.
    /// </summary>
    public static double GetSpecialtyResidentDiscount(GameState game, BalanceDatabase db, string plotId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (!IsSpecialtyResidentAssigned(game, db, plotId))
        {
            return 0.0;
        }

        HavenPlotDefinition plot = db.HavenPlots[plotId];
        if (db.HavenResidents.TryGetValue(plot.SpecialtyResidentId, out HavenResidentDefinition? resident))
        {
            return Math.Clamp(resident.DiscountPct, 0.0, 1.0);
        }

        return 0.0;
    }

    /// <summary>
    /// Computes the required battle ticks to upgrade <paramref name="plotId"/>: base ticks minus 1 (min 1)
    /// when the matching specialty resident is assigned (§9.3).
    /// </summary>
    public static int GetEffectiveUpgradeTicks(GameState game, BalanceDatabase db, string plotId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (!db.HavenPlots.TryGetValue(plotId, out HavenPlotDefinition? plot))
        {
            throw new KeyNotFoundException($"Haven plot '{plotId}' was not found in BalanceDatabase.");
        }

        bool hasSpecialty = IsSpecialtyResidentAssigned(game, db, plot.Id);
        int reduced = hasSpecialty ? plot.BaseUpgradeTicks - 1 : plot.BaseUpgradeTicks;
        return Math.Max(1, reduced);
    }

    /// <summary>
    /// Starts a battle-ticked tier upgrade on <paramref name="plotId"/> (paying its Zenny cost and
    /// queuing its deterministic tick countdown).
    /// </summary>
    public static PlotUpgradeStartResult StartPlotUpgrade(
        GameState game,
        BalanceDatabase db,
        string plotId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(plotId) || !db.HavenPlots.TryGetValue(plotId, out HavenPlotDefinition? plot))
        {
            return new PlotUpgradeStartResult(false, plotId, 0, 0, 0, false, $"Haven plot '{plotId}' does not exist.");
        }

        int currentTier = game.Haven.GetPlotLevel(plot.Id);
        if (currentTier >= plot.MaxTier)
        {
            return new PlotUpgradeStartResult(false, plot.Id, currentTier, 0, 0, false, $"Plot '{plot.Id}' is already at max tier ({plot.MaxTier}).");
        }

        if (game.Haven.PlotUpgradeInProgress.TryGetValue(plot.Id, out bool inProgress) && inProgress)
        {
            int existingTicks = game.Haven.PlotUpgradeTicksRemaining.TryGetValue(plot.Id, out int rem) ? rem : 0;
            return new PlotUpgradeStartResult(false, plot.Id, currentTier + 1, existingTicks, 0, false, $"Plot '{plot.Id}' already has an upgrade in progress.");
        }

        int cost = Math.Max(0, plot.UpgradeGoldCost);
        if (game.Zenny < cost)
        {
            return new PlotUpgradeStartResult(
                false,
                plot.Id,
                currentTier + 1,
                0,
                0,
                false,
                $"Insufficient Zenny to upgrade '{plot.Id}' (requires {cost}, have {game.Zenny}).");
        }

        bool hasSpecialty = IsSpecialtyResidentAssigned(game, db, plot.Id);
        int requiredTicks = GetEffectiveUpgradeTicks(game, db, plot.Id);

        game.Zenny -= cost;
        game.Haven.PlotUpgradeInProgress[plot.Id] = true;
        game.Haven.PlotUpgradeTicksRemaining[plot.Id] = requiredTicks;

        return new PlotUpgradeStartResult(
            true,
            plot.Id,
            currentTier + 1,
            requiredTicks,
            cost,
            hasSpecialty);
    }

    /// <summary>
    /// Freely assigns or reassigns one of the 4 multi-clan Haven residents to any plot (0 cost, zero lockouts) (§9.3).
    /// </summary>
    public static ResidentAssignResult AssignResident(
        GameState game,
        BalanceDatabase db,
        string residentId,
        string plotId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(residentId) || !db.HavenResidents.TryGetValue(residentId, out HavenResidentDefinition? resident))
        {
            return new ResidentAssignResult(false, residentId, null, plotId, false, $"Haven resident '{residentId}' does not exist.");
        }

        if (string.IsNullOrWhiteSpace(plotId) || !db.HavenPlots.TryGetValue(plotId, out HavenPlotDefinition? plot))
        {
            return new ResidentAssignResult(false, resident.Id, null, plotId, false, $"Haven plot '{plotId}' does not exist.");
        }

        game.Haven.ResidentAssignments.TryGetValue(resident.Id, out string? previousPlotId);
        game.Haven.ResidentAssignments[resident.Id] = plot.Id;

        bool isSpecialtyMatch = string.Equals(resident.SpecialtyPlotId, plot.Id, StringComparison.Ordinal);

        // If an upgrade is already running on the specialty plot, cap remaining ticks cleanly to the reduced max.
        if (isSpecialtyMatch &&
            game.Haven.PlotUpgradeInProgress.TryGetValue(plot.Id, out bool inProgress) &&
            inProgress &&
            game.Haven.PlotUpgradeTicksRemaining.TryGetValue(plot.Id, out int remaining))
        {
            int maxWithBonus = GetEffectiveUpgradeTicks(game, db, plot.Id);
            if (remaining > maxWithBonus)
            {
                game.Haven.PlotUpgradeTicksRemaining[plot.Id] = maxWithBonus;
            }
        }

        return new ResidentAssignResult(true, resident.Id, previousPlotId, plot.Id, isSpecialtyMatch);
    }

    /// <summary>
    /// Crafts an Artisan Forge recipe (<c>plot_forge</c>), checking plot tier, ingredient counts, and Zenny
    /// (applying <c>resident_bram</c>'s 15% discount when assigned to <c>plot_forge</c>).
    /// </summary>
    public static ForgeCraftResult CraftForgeRecipe(
        GameState game,
        BalanceDatabase db,
        string recipeId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(recipeId) || !db.ForgeRecipes.TryGetValue(recipeId, out ForgeRecipeDefinition? recipe))
        {
            return new ForgeCraftResult(false, recipeId, string.Empty, 0, false, $"Forge recipe '{recipeId}' does not exist.");
        }

        int forgeTier = game.Haven.GetPlotLevel(ForgePlotId);
        if (forgeTier < recipe.RequiresPlotTier)
        {
            return new ForgeCraftResult(
                false,
                recipe.Id,
                recipe.OutputItemId,
                0,
                false,
                $"Forge recipe '{recipe.Id}' requires plot_forge Tier {recipe.RequiresPlotTier} (current Tier {forgeTier}).");
        }

        double discountPct = GetSpecialtyResidentDiscount(game, db, ForgePlotId);
        int effectiveCost = ApplyDiscount(recipe.GoldCost, discountPct);
        bool discountApplied = discountPct > 0.0 && effectiveCost < recipe.GoldCost;

        if (game.Zenny < effectiveCost)
        {
            return new ForgeCraftResult(
                false,
                recipe.Id,
                recipe.OutputItemId,
                0,
                discountApplied,
                $"Insufficient Zenny to craft '{recipe.Id}' (requires {effectiveCost}, have {game.Zenny}).");
        }

        Dictionary<string, int> required = CountItems(recipe.IngredientIds);
        foreach (KeyValuePair<string, int> kvp in required)
        {
            int owned = game.Party.GetItemCount(kvp.Key);
            if (owned < kvp.Value)
            {
                return new ForgeCraftResult(
                    false,
                    recipe.Id,
                    recipe.OutputItemId,
                    0,
                    discountApplied,
                    $"Missing ingredient '{kvp.Key}' (requires {kvp.Value}, have {owned}).");
            }
        }

        game.Zenny -= effectiveCost;
        foreach (KeyValuePair<string, int> kvp in required)
        {
            game.Party.TryConsumeItem(kvp.Key, kvp.Value);
        }

        GrantItem(game, db, recipe.OutputItemId, 1);

        return new ForgeCraftResult(true, recipe.Id, recipe.OutputItemId, effectiveCost, discountApplied);
    }

    /// <summary>
    /// Lists all shop items currently stocked at <paramref name="plotId"/> (Tier 1 + Tier 2 if upgraded)
    /// along with specialty-resident discounted prices.
    /// </summary>
    public static IReadOnlyList<PlotStockEntry> GetAvailablePlotStock(
        GameState game,
        BalanceDatabase db,
        string plotId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(plotId) || !db.HavenPlots.TryGetValue(plotId, out HavenPlotDefinition? plot))
        {
            return [];
        }

        int tier = game.Haven.GetPlotLevel(plot.Id);
        double discountPct = GetSpecialtyResidentDiscount(game, db, plot.Id);

        var stockIds = new List<string>(plot.Tier1StockIds.Count + plot.Tier2StockIds.Count);
        stockIds.AddRange(plot.Tier1StockIds);
        if (tier >= 2)
        {
            stockIds.AddRange(plot.Tier2StockIds);
        }

        var entries = new List<PlotStockEntry>(stockIds.Count);
        for (int i = 0; i < stockIds.Count; i++)
        {
            string itemId = stockIds[i];
            int basePrice = GetItemBaseGoldPrice(db, itemId);
            int effectivePrice = ApplyDiscount(basePrice, discountPct);
            entries.Add(new PlotStockEntry(itemId, basePrice, effectivePrice, discountPct > 0.0 && effectivePrice < basePrice));
        }

        return entries;
    }

    /// <summary>
    /// Purchases a stocked item from a Haven plot shop (e.g., <c>plot_forge</c> or <c>plot_fieldcraft</c>).
    /// </summary>
    public static PlotPurchaseResult PurchasePlotStockItem(
        GameState game,
        BalanceDatabase db,
        string plotId,
        string itemId,
        int quantity = 1)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (quantity <= 0)
        {
            return new PlotPurchaseResult(false, plotId, itemId, 0, 0, false, "Purchase quantity must be positive.");
        }

        IReadOnlyList<PlotStockEntry> stock = GetAvailablePlotStock(game, db, plotId);
        PlotStockEntry? entry = null;
        for (int i = 0; i < stock.Count; i++)
        {
            if (string.Equals(stock[i].ItemId, itemId, StringComparison.Ordinal))
            {
                entry = stock[i];
                break;
            }
        }

        if (entry is null)
        {
            return new PlotPurchaseResult(false, plotId, itemId, 0, 0, false, $"Item '{itemId}' is not currently stocked at '{plotId}'.");
        }

        int totalCost = entry.EffectiveGoldPrice * quantity;
        if (game.Zenny < totalCost)
        {
            return new PlotPurchaseResult(false, plotId, itemId, 0, 0, entry.DiscountApplied, $"Insufficient Zenny (requires {totalCost}, have {game.Zenny}).");
        }

        game.Zenny -= totalCost;
        GrantItem(game, db, itemId, quantity);

        return new PlotPurchaseResult(true, plotId, itemId, quantity, totalCost, entry.DiscountApplied);
    }

    /// <summary>
    /// Returns whether Tier-2 Fieldcraft has decoded the Aspect Lore Tablet pointing to <c>shrine_stone_bastion</c>.
    /// </summary>
    public static bool IsAspectLoreTabletDecoded(GameState game)
    {
        ArgumentNullException.ThrowIfNull(game);
        return game.Haven.GetPlotLevel(FieldcraftPlotId) >= 2;
    }

    /// <summary>
    /// Returns all Combat Arena / Boss Rush challenges currently unlocked by <c>plot_arena</c>'s tier.
    /// </summary>
    public static IReadOnlyList<ArenaChallengeDefinition> GetAvailableArenaChallenges(
        GameState game,
        BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int arenaTier = game.Haven.GetPlotLevel(ArenaPlotId);
        return db.ArenaChallenges.Values
            .Where(c => arenaTier >= c.RequiresPlotTier)
            .OrderBy(c => c.RequiresPlotTier)
            .ThenBy(c => c.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Records clearing an Arena challenge (e.g. <c>arena_boss_rush</c>), granting first-clear rewards
    /// (such as <c>acc_arena_crest</c>), applying <c>resident_corvo</c>'s +15% Gold/PartyXpBank payout bonus
    /// when Corvo is assigned to <c>plot_arena</c>, and advancing +1 Haven Battle Tick.
    /// </summary>
    public static ArenaClearResult RecordArenaClear(
        GameState game,
        BalanceDatabase db,
        string challengeId,
        int baseGoldReward = 0,
        int basePartyXpBankReward = 0)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(challengeId) || !db.ArenaChallenges.TryGetValue(challengeId, out ArenaChallengeDefinition? challenge))
        {
            return new ArenaClearResult(false, challengeId, false, [], 0, 0, null, $"Arena challenge '{challengeId}' does not exist.");
        }

        int arenaTier = game.Haven.GetPlotLevel(ArenaPlotId);
        if (arenaTier < challenge.RequiresPlotTier)
        {
            return new ArenaClearResult(
                false,
                challenge.Id,
                false,
                [],
                0,
                0,
                null,
                $"Arena challenge '{challenge.Id}' requires plot_arena Tier {challenge.RequiresPlotTier} (current Tier {arenaTier}).");
        }

        bool isFirstClear = game.Haven.ClearedArenaChallengeIds.Add(challenge.Id);
        var grantedItems = new List<string>();

        if (isFirstClear)
        {
            for (int i = 0; i < challenge.RewardItemIds.Count; i++)
            {
                string rewardItemId = challenge.RewardItemIds[i];
                GrantItem(game, db, rewardItemId, 1);
                grantedItems.Add(rewardItemId);
            }
        }

        bool hasCorvoBonus = IsSpecialtyResidentAssigned(game, db, ArenaPlotId);
        double payoutMult = hasCorvoBonus ? CorvoArenaBonusMult : 1.0;

        int goldAwarded = baseGoldReward > 0
            ? (int)Math.Round(baseGoldReward * payoutMult, MidpointRounding.AwayFromZero)
            : 0;
        int bankExpAwarded = basePartyXpBankReward > 0
            ? (int)Math.Round(basePartyXpBankReward * payoutMult, MidpointRounding.AwayFromZero)
            : 0;

        game.Zenny += goldAwarded;
        game.PartyXpBank += bankExpAwarded;

        HavenTickResult tickResult = AdvanceBattleTicks(game, db, 1);

        return new ArenaClearResult(
            true,
            challenge.Id,
            isFirstClear,
            grantedItems,
            goldAwarded,
            bankExpAwarded,
            tickResult);
    }

    /// <summary>
    /// Configures the Hearthward Tactics Practice Golem mode (<c>"neutral"</c>, <c>"flat_barrier_100"</c>,
    /// or <c>"disrupt_test"</c>).
    /// </summary>
    public static bool SetPracticeGolemMode(GameState game, BalanceDatabase db, string mode)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(mode))
        {
            return false;
        }

        IReadOnlyList<string> allowedModes = db.PracticeGolemConfig is { Modes.Count: > 0 } cfg
            ? cfg.Modes
            : ["neutral", "flat_barrier_100", "disrupt_test"];

        bool isValid = false;
        for (int i = 0; i < allowedModes.Count; i++)
        {
            if (string.Equals(allowedModes[i], mode, StringComparison.Ordinal))
            {
                isValid = true;
                break;
            }
        }

        if (!isValid)
        {
            return false;
        }

        game.Haven.PracticeGolemMode = mode;
        return true;
    }

    /// <summary>
    /// Counts how many Haven plots have reached at least <paramref name="minTier"/>.
    /// </summary>
    public static int CountPlotsAtTierOrHigher(GameState game, BalanceDatabase db, int minTier)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int count = 0;
        foreach (string plotId in db.HavenPlots.Keys)
        {
            if (game.Haven.GetPlotLevel(plotId) >= minTier)
            {
                count++;
            }
        }

        return count;
    }

    private static int ApplyDiscount(int baseCost, double discountPct)
    {
        int clampedCost = Math.Max(0, baseCost);
        if (discountPct <= 0.0)
        {
            return clampedCost;
        }

        return Math.Max(0, (int)Math.Floor(clampedCost * (1.0 - Math.Clamp(discountPct, 0.0, 1.0))));
    }

    private static int GetItemBaseGoldPrice(BalanceDatabase db, string itemId)
    {
        if (db.Equipment.TryGetValue(itemId, out EquipmentDefinition? eq)) return eq.PriceGold;
        if (db.Consumables.TryGetValue(itemId, out ConsumableDefinition? con)) return con.PriceGold;
        if (db.Reagents.TryGetValue(itemId, out ReagentDefinition? r)) return r.PriceGold;
        if (db.FishingRods.TryGetValue(itemId, out FishingRodDefinition? rod)) return rod.PriceGold;
        if (db.FishingLures.TryGetValue(itemId, out FishingLureDefinition? lure)) return lure.PriceGold;
        return 0;
    }

    private static void GrantItem(GameState game, BalanceDatabase db, string itemId, int quantity)
    {
        if (db.FishingRods.ContainsKey(itemId))
        {
            game.Fishing.UnlockedRodIds.Add(itemId);
        }

        game.Party.AddItem(itemId, quantity);
    }

    private static Dictionary<string, int> CountItems(IReadOnlyList<string> itemIds)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < itemIds.Count; i++)
        {
            string id = itemIds[i];
            counts[id] = (counts.TryGetValue(id, out int existing) ? existing : 0) + 1;
        }

        return counts;
    }
}
