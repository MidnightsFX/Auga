using AugaUnity;
using HarmonyLib;
using JetBrains.Annotations;

namespace Auga
{
    [HarmonyPatch(typeof(Player), nameof(Player.EatFood))]
    public static class Player_EatFood_Patch
    {
        // last, so the time is read after the food-duration mods' own EatFood patches have set it
        [UsedImplicitly]
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(Player __instance, ItemDrop.ItemData item, bool __result)
        {
            if (!__result || __instance != Player.m_localPlayer || item == null)
                return;
            foreach (var food in __instance.m_foods)
            {
                if (food.m_item.m_shared.m_name == item.m_shared.m_name)
                    FoodDuration.Eaten(food);
            }
        }
    }
}
