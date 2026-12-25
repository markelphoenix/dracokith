using Dracokith.Core.Data;
using Dracokith.Core.Models;

namespace Dracokith.Core.MetaLoops;

/// <summary>
/// Availability status for a hunting or foraging node inside <c>grove_alder_glade</c>.
/// </summary>
public sealed record ForageNodeStatus(
    ForageNodeDefinition Node,
    bool IsAvailable,
    string? ExecutingHeroId);

/// <summary>
/// Result of resolving a hunting or foraging grove node via a companion field verb.
/// </summary>
public sealed record ForageGatherResult(
    bool Success,
    string NodeId,
    string? ExecutingHeroId,
    string RequiredVerbId,
    string ReagentId,
    int QuantityGained,
    string? Error = null);

/// <summary>
/// Resolves wildlife hunting and foraging nodes (<c>grove_alder_glade</c>, <c>forage_*</c>) using
/// zero-backtrack companion field verbs, awarding culinary &amp; Forge reagents and refreshing cleanly
/// on Camp rest or Zone re-entry (§4.2 of Cast &amp; Slice Spec).
/// </summary>
public static class HuntingForagingEngine
{
    public const string DefaultGroveHubId = "grove_alder_glade";

    /// <summary>
    /// Finds the first hero in the active 6-hero party whose field verb matches <paramref name="requiredVerbId"/>.
    /// </summary>
    public static string? FindHeroWithFieldVerb(GameState game, BalanceDatabase db, string requiredVerbId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(requiredVerbId))
        {
            return null;
        }

        for (int i = 0; i < game.Party.Heroes.Count; i++)
        {
            string heroId = game.Party.Heroes[i].HeroId;
            if (db.Heroes.TryGetValue(heroId, out HeroDefinition? heroDef) &&
                string.Equals(heroDef.FieldVerbId, requiredVerbId, StringComparison.Ordinal))
            {
                return heroId;
            }
        }

        return null;
    }

    /// <summary>
    /// Checks whether a hunting/foraging node can currently be gathered by the party.
    /// </summary>
    public static bool CanGatherNode(
        GameState game,
        BalanceDatabase db,
        string nodeId,
        out string? executingHeroId,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        executingHeroId = null;
        error = null;

        if (string.IsNullOrWhiteSpace(nodeId) || !db.ForageNodes.TryGetValue(nodeId, out ForageNodeDefinition? node))
        {
            error = $"Forage node '{nodeId}' does not exist.";
            return false;
        }

        if (game.WorldSlice.LootedForageNodeIds.Contains(node.Id))
        {
            error = $"Forage node '{node.Id}' has already been gathered and awaits Camp rest or zone re-entry.";
            return false;
        }

        executingHeroId = FindHeroWithFieldVerb(game, db, node.RequiredVerbId);
        if (executingHeroId is null)
        {
            error = $"No hero in the party possesses required field verb '{node.RequiredVerbId}'.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Resolves a hunting or foraging node (<c>forage_sun_hare</c>, <c>forage_truffle_patch</c>,
    /// <c>forage_orchard_tree</c>, <c>forage_dew_spring</c>) using the matching companion's field verb
    /// and awards the configured reagent quantity to inventory.
    /// </summary>
    public static ForageGatherResult GatherNode(GameState game, BalanceDatabase db, string nodeId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(nodeId) || !db.ForageNodes.TryGetValue(nodeId, out ForageNodeDefinition? node))
        {
            return new ForageGatherResult(false, nodeId, null, string.Empty, string.Empty, 0, $"Forage node '{nodeId}' does not exist.");
        }

        if (!CanGatherNode(game, db, node.Id, out string? executingHeroId, out string? error))
        {
            return new ForageGatherResult(false, node.Id, executingHeroId, node.RequiredVerbId, node.ReagentId, 0, error);
        }

        game.WorldSlice.LootedForageNodeIds.Add(node.Id);
        int quantity = Math.Max(1, node.Quantity);
        game.Party.AddItem(node.ReagentId, quantity);

        return new ForageGatherResult(
            true,
            node.Id,
            executingHeroId,
            node.RequiredVerbId,
            node.ReagentId,
            quantity);
    }

    /// <summary>
    /// Respawns previously gathered hunting/foraging nodes (all nodes, or those in <paramref name="zoneId"/>)
    /// when resting at Camp/Inn or re-entering a zone.
    /// </summary>
    public static int RespawnForageNodes(GameState game, BalanceDatabase db, string? zoneId = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(zoneId))
        {
            int clearedAll = game.WorldSlice.LootedForageNodeIds.Count;
            game.WorldSlice.LootedForageNodeIds.Clear();
            return clearedAll;
        }

        int cleared = 0;
        var toRemove = new List<string>();
        foreach (string lootedId in game.WorldSlice.LootedForageNodeIds)
        {
            if (db.ForageNodes.TryGetValue(lootedId, out ForageNodeDefinition? node) &&
                string.Equals(node.ZoneId, zoneId, StringComparison.Ordinal))
            {
                toRemove.Add(lootedId);
            }
        }

        for (int i = 0; i < toRemove.Count; i++)
        {
            if (game.WorldSlice.LootedForageNodeIds.Remove(toRemove[i]))
            {
                cleared++;
            }
        }

        return cleared;
    }

    /// <summary>
    /// Returns status summaries for all hunting/foraging nodes in the specified hub (default <c>grove_alder_glade</c>).
    /// </summary>
    public static IReadOnlyList<ForageNodeStatus> GetGroveNodes(
        GameState game,
        BalanceDatabase db,
        string hubId = DefaultGroveHubId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        return db.ForageNodes.Values
            .Where(n => string.IsNullOrWhiteSpace(hubId) || string.Equals(n.HubId, hubId, StringComparison.Ordinal))
            .OrderBy(n => n.Id, StringComparer.Ordinal)
            .Select(n => new ForageNodeStatus(
                n,
                !game.WorldSlice.LootedForageNodeIds.Contains(n.Id),
                FindHeroWithFieldVerb(game, db, n.RequiredVerbId)))
            .ToList();
    }
}
