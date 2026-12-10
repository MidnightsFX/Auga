using System.Linq;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine;

namespace Auga
{
    // Equipment and Quick Slots clones the hotbar into hudroot/QuickSlotsHotkeyBar right after it in the sibling
    // order, under the stat bars and food icons Auga draws in the same corner, and places it with its own
    // ConfigPositionedElement at a spot fitted to Auga's stat bars as they were. Auga takes the placing over, as
    // BetterUI does: the bar becomes a movable HUD element that starts where Equipment and Quick Slots had it, follows
    // [StatBars] Scale with the bars, and is drawn above them.
    [HarmonyPatch(typeof(Hud), nameof(Hud.Awake))]
    public static class QuickSlotsBar_Patch
    {
        private static readonly string[] DrawnAbove = { "FoodPanel0", "FoodPanel1", "FoodPanel2", "HealthBar", "StaminaBar", "EitrBar", "CarryWeight" };

        [UsedImplicitly]
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(Hud __instance)
        {
            var hudroot = __instance.m_rootObject != null ? __instance.m_rootObject.transform : null;
            var bar = hudroot != null ? hudroot.Find("QuickSlotsHotkeyBar") : null;
            if (bar == null)
                return;

            var anchor = TextAnchor.LowerLeft;
            var position = new Vector2(216, 74);
            var eaqsPlacer = bar.GetComponents<MonoBehaviour>().FirstOrDefault(c => c != null && c.GetType().Name == "ConfigPositionedElement");
            if (eaqsPlacer != null)
            {
                var placer = Traverse.Create(eaqsPlacer);
                if (placer.Field("AnchorConfig").Property("Value").GetValue() is TextAnchor eaqsAnchor)
                    anchor = eaqsAnchor;
                if (placer.Field("PositionConfig").Property("Value").GetValue() is Vector2 eaqsPosition)
                    position = eaqsPosition;
                Object.Destroy(eaqsPlacer);
            }

            // the clone already carries a copy of the hotbar's MovableHudElement, without its settings
            var movable = bar.GetComponent<MovableHudElement>();
            if (movable == null)
                movable = bar.gameObject.AddComponent<MovableHudElement>();
            movable.Init("QuickSlotsHotkeyBar", anchor, position.x, position.y);
            movable.GroupScale = ValConfig.StatBarScale;

            var last = -1;
            foreach (var name in DrawnAbove)
            {
                var other = hudroot.Find(name);
                if (other != null)
                    last = Mathf.Max(last, other.GetSiblingIndex());
            }
            if (last > bar.GetSiblingIndex())
                bar.SetSiblingIndex(last);
        }
    }
}
