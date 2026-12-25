using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;

namespace Dracokith.Core.MetaLoops;

/// <summary>
/// Result of cooking an active Campfire Meal (replaces prior meal; lasts until next Camp/Inn; zero permanent stat exploits).
/// </summary>
public sealed record CookMealResult(
    bool Success,
    string MealId,
    string? ReplacedMealId,
    MealBuffSpec ActiveBuffs,
    IReadOnlyList<BondAwardResult> FavoriteBondAwards,
    IReadOnlyList<MentorFeatUnlock> UnlockedMentorFeats,
    string? Error = null);

/// <summary>
/// Manages Campfire Cooking from caught fish &amp; forage reagents: 1 active per-delve party meal
/// at a time (replacing any prior meal), zero permanent stat exploits, companion favorite meal
/// bond XP (+10), and <c>mentor_halda</c>'s <c>unique_meals_cooked</c> feat tracking (§9.2).
/// </summary>
public static class CookingEngine
{
    /// <summary>
    /// Returns whether the party possesses all fish and reagent ingredients required to cook <paramref name="mealId"/>.
    /// </summary>
    public static bool CanCookMeal(GameState game, BalanceDatabase db, string mealId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(mealId) || !db.Meals.TryGetValue(mealId, out MealDefinition? meal))
        {
            return false;
        }

        Dictionary<string, int> required = CountIngredients(meal.IngredientIds);
        foreach (KeyValuePair<string, int> kvp in required)
        {
            if (game.Party.GetItemCount(kvp.Key) < kvp.Value)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Cooks <paramref name="mealId"/> from inventory ingredients, replacing any prior active Campfire Meal,
    /// awarding +10 Bond XP to favorite companions, and updating <see cref="CanonicalFeatMetrics.UniqueMealsCooked"/> (§9.2).
    /// </summary>
    public static CookMealResult CookMeal(GameState game, BalanceDatabase db, string mealId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(mealId) || !db.Meals.TryGetValue(mealId, out MealDefinition? meal))
        {
            return new CookMealResult(false, mealId, game.Party.ActiveMealId, MealBuffSpec.Neutral, [], [], $"Meal '{mealId}' does not exist.");
        }

        Dictionary<string, int> required = CountIngredients(meal.IngredientIds);
        foreach (KeyValuePair<string, int> kvp in required)
        {
            int owned = game.Party.GetItemCount(kvp.Key);
            if (owned < kvp.Value)
            {
                return new CookMealResult(
                    false,
                    meal.Id,
                    game.Party.ActiveMealId,
                    GetActiveMealBuffs(game, db),
                    [],
                    [],
                    $"Missing ingredient '{kvp.Key}' (requires {kvp.Value}, have {owned}).");
            }
        }

        foreach (KeyValuePair<string, int> kvp in required)
        {
            game.Party.TryConsumeItem(kvp.Key, kvp.Value);
        }

        string? replacedMealId = game.Party.ActiveMealId;
        game.Party.ActiveMealId = meal.Id;

        game.Mentors.UniqueMealsCooked.Add(meal.Id);
        MentorFeatProgressResult featProgress = MentorEngine.SetFeatMetricValue(
            game,
            db,
            CanonicalFeatMetrics.UniqueMealsCooked,
            game.Mentors.UniqueMealsCooked.Count);

        IReadOnlyList<BondAwardResult> bondAwards = BondEngine.RecordFavoriteMealBond(game, db, meal.Id);

        return new CookMealResult(
            true,
            meal.Id,
            replacedMealId,
            meal.Buffs,
            bondAwards,
            featProgress.NewlyUnlockedFeats);
    }

    /// <summary>
    /// Returns the currently active Campfire Meal definition, or <c>null</c> if none is active.
    /// </summary>
    public static MealDefinition? GetActiveMeal(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(game.Party.ActiveMealId))
        {
            return null;
        }

        return db.Meals.TryGetValue(game.Party.ActiveMealId, out MealDefinition? meal) ? meal : null;
    }

    /// <summary>
    /// Returns the active party meal buff spec, or <see cref="MealBuffSpec.Neutral"/> when no meal is active.
    /// </summary>
    public static MealBuffSpec GetActiveMealBuffs(GameState game, BalanceDatabase db) =>
        GetActiveMeal(game, db)?.Buffs ?? MealBuffSpec.Neutral;

    /// <summary>
    /// Clears the active Campfire Meal (called on Camp/Inn rest) and returns the cleared meal ID, if any.
    /// </summary>
    public static string? ClearActiveMeal(GameState game)
    {
        ArgumentNullException.ThrowIfNull(game);

        string? previous = game.Party.ActiveMealId;
        game.Party.ActiveMealId = null;
        return previous;
    }

    /// <summary>
    /// Returns all Campfire Meals the party currently has ingredients to cook, ordered deterministically.
    /// </summary>
    public static IReadOnlyList<MealDefinition> GetCookableMeals(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        return db.Meals.Values
            .Where(m => CanCookMeal(game, db, m.Id))
            .OrderBy(m => m.Id, StringComparer.Ordinal)
            .ToList();
    }

    private static Dictionary<string, int> CountIngredients(IReadOnlyList<string> ingredientIds)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < ingredientIds.Count; i++)
        {
            string id = ingredientIds[i];
            counts[id] = (counts.TryGetValue(id, out int existing) ? existing : 0) + 1;
        }

        return counts;
    }
}
