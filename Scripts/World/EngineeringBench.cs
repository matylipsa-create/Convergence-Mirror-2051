using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Convergence.Core;

namespace Convergence.World;

[GlobalClass]
public partial class EngineeringBench : Node
{
    public readonly record struct CraftingRecipe(
        string Id,
        string Name,
        int PointCost,
        string MaterialKey,
        int MaterialAmount,
        int MaximumRank);

    private static readonly CraftingRecipe[] Recipes =
    {
        new("speed", "OVERCLOCKED SERVOS", 500, "material:scrap", 10, 5),
        new("armor", "HARDENED PLATING", 800, "material:plating", 5, 5),
        new("damage", "INK INJECTOR", 1_200, "material:core", 1, 5)
    };

    public IReadOnlyList<CraftingRecipe> AvailableRecipes => Recipes;

    public Task<bool> CraftAsync(string recipeId)
    {
        CraftingRecipe recipe = Array.Find(Recipes, candidate =>
            string.Equals(candidate.Id, recipeId, StringComparison.Ordinal))
            is CraftingRecipe match && !string.IsNullOrEmpty(match.Id)
                ? match
                : throw new ArgumentException($"Unknown engineering recipe '{recipeId}'.", nameof(recipeId));

        return LootRewardManager.Instance.TryCraftUpgradeAsync(
            recipe.Id,
            recipe.PointCost,
            recipe.MaterialKey,
            recipe.MaterialAmount,
            recipe.MaximumRank);
    }
}
