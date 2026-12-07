using System;
using System.Collections.Generic;
using System.Linq;
using BitCraft.Spacetime;

namespace BitCraft.StaticData
{
    internal static class ProductionBalance
    {
        internal static bool IsActiveStationCraft(bool passive, int stationId, string name)
        {
            // Well, Scrap Bench and Heart Workshop are utility interactions, not production stations.
            return !passive && stationId is not (0 or 26 or 127749503 or 1913947152)
                && !(name ?? "").StartsWith("Refine ", StringComparison.Ordinal);
        }

        internal static bool IsCommonMaterial(Rarity rarity, string tag)
        {
            return (rarity == Rarity.Default || rarity == Rarity.Common) &&
                tag is "Wood Log" or "Wood Log Output" or "Trunk" or "Stick" or "Ore Output" or "Ore Chunk"
                    or "Chunk" or "Rock Output" or "Flint" or "Roots" or "Fiber Output" or "Clay Output" or "Clay"
                    or "Sand" or "Sand Output" or "Berry" or "Berry Output" or "Mushroom" or "Salt";
        }

        internal static bool IsCommonMaterial(Stack stack)
        {
            return stack.type == ItemType.Item
                ? stack.item != null && IsCommonMaterial(stack.item.rarity, stack.item.tag)
                : stack.cargo != null && IsCommonMaterial(stack.cargo.rarity, stack.cargo.tag);
        }

        internal static bool IsOrdinaryExtraction(int skillId, string verb)
        {
            return skillId is (int)SkillType.Forestry or (int)SkillType.Mining or (int)SkillType.Foraging
                && verb is "Chop" or "Mine" or "Gather" or "Dig" or "Chip";
        }

        internal static bool IsMixedMaterialList(ItemList list)
        {
            return list != null && list.possibilities != null
                && list.possibilities.Any(p => p.itemStacks?.Any(IsCommonMaterial) == true)
                && list.possibilities.Any(p => p.itemStacks?.Any(s => !IsCommonMaterial(s)) == true);
        }

        internal static bool IsMixedGatheringOutputList(ItemList list)
        {
            if (!IsMixedMaterialList(list) || string.IsNullOrEmpty(list.listName))
                return false;

            for (int tier = 1; tier <= 10; tier++)
                if (string.Equals(list.listName, $"T{tier} Berry", StringComparison.Ordinal)
                    || string.Equals(list.listName, $"Tier {tier} Clay Drop", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(list.listName, $"Tier {tier} Sand Drop", StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        internal static void BoostXp(List<ExperienceStackF32> xp, float multiplier)
        {
            foreach (var entry in xp)
                if (entry.Quantity > 0)
                    entry.Quantity *= multiplier;
        }
    }
}
