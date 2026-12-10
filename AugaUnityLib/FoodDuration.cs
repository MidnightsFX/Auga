using System.Collections.Generic;
using UnityEngine;

namespace AugaUnity
{
    // Mods that make food last longer (FoodDurationMultiplier and others) set the time left when a food is eaten and
    // leave the item's burn time alone, so a food's full duration is the time it had when eaten. A food loaded with a
    // save was not seen being eaten: the most time it has been seen with stands in.
    public static class FoodDuration
    {
        private static readonly Dictionary<string, float> Durations = new Dictionary<string, float>();

        public static void Eaten(Player.Food food)
        {
            if (food?.m_item != null)
                Durations[food.m_item.m_shared.m_name] = food.m_time;
        }

        public static float Of(ItemDrop.ItemData item)
        {
            return Durations.TryGetValue(item.m_shared.m_name, out var duration) ? duration : item.m_shared.m_foodBurnTime;
        }

        public static float Of(Player.Food food)
        {
            var duration = Of(food.m_item);
            if (food.m_time > duration)
                Durations[food.m_item.m_shared.m_name] = duration = food.m_time;
            return Mathf.Max(duration, 1f);
        }
    }
}
