using System.Collections.Generic;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Auga.Compat;

// Quick Stack Store lays its buttons out for vanilla's panels: under Auga its container buttons hung off the container
// panel's right edge and its small inventory buttons sat on the player grid. Here each set goes into its panel's
// bottom bar, in a row after Take All or after the armor value, and the bar's divider starts after the row. Quick
// Stack Store moves its buttons whenever the inventory opens, again a frame later the first time, and rebuilds them
// when one of its settings changes; Simple Recycling's button comes and goes with the container. So the rows are laid
// out in LateUpdate, after all of that, and find the buttons by the names Quick Stack Store gives them.
public static class QuickStackStore
{
    private const float Spacing = 4f;
    private const float MinDividerWidth = 24f;
    private const float SquareLabelInset = 4f;

    private static readonly string[] ContainerButtons =
        { "TakeAll", "quickStackToContainerButton", "storeAllButton", "restockFromContainerButton", "sortContainerButton", "RecycleAll" };
    private static readonly string[] PlayerButtons =
        { "sortInventoryButton", "restockAreaButton", "quickStackAreaButton", "favoritingTogglingButton" };

    internal static void Apply(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(InventoryGui), "Awake"), postfix: new HarmonyMethod(typeof(QuickStackStore), nameof(InventoryGui_Awake_Postfix)));
    }

    private static void InventoryGui_Awake_Postfix(InventoryGui __instance)
    {
        if (!Chainloader.PluginInfos.ContainsKey("goldenrevolver.quick_stack_store"))
            return;
        var container = __instance.m_container;
        var player = __instance.m_player;
        var takeAll = container != null ? container.Find("TakeAll") as RectTransform : null;
        var armor = player != null ? player.Find("Armor") as RectTransform : null;
        if (takeAll == null || armor == null)
            return;

        var bars = __instance.gameObject.AddComponent<ButtonBars>();
        var height = takeAll.sizeDelta.y;
        bars.Container = new Bar(container, ContainerButtons, LeftEdge(takeAll, container) - Spacing, takeAll.anchoredPosition.y,
            takeAll.sizeDelta.x, height, container.Find("Divider Bottom"));
        bars.Player = new Bar(player, PlayerButtons, RightEdge(armor, player), armor.anchoredPosition.y, height, height,
            player.Find("StandardDivider"), player.Find("TrashDivider/DividerLeft"))
        {
            // The button's label keeps clear of its pointed ends, which leaves no room on a square button for the one
            // letter or star these show.
            LabelWidth = height - 2 * SquareLabelInset
        };
    }

    // x of a rect's edges in the panel's space, measured from the panel's left edge like the buttons' anchored positions
    private static float LeftEdge(RectTransform rect, RectTransform panel) => Edge(rect, panel, 0);
    private static float RightEdge(RectTransform rect, RectTransform panel) => Edge(rect, panel, 2);

    private static float Edge(RectTransform rect, RectTransform panel, int corner)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        return panel.InverseTransformPoint(corners[corner]).x - panel.rect.xMin;
    }

    private class ButtonBars : MonoBehaviour
    {
        public Bar Container;
        public Bar Player;

        private void LateUpdate()
        {
            Container?.Arrange();
            Player?.Arrange();
        }
    }

    private class Bar
    {
        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        private static readonly List<RectTransform> Shown = new List<RectTransform>();

        private readonly RectTransform _panel;
        private readonly string[] _names;
        private readonly float _start;
        private readonly float _y;
        private readonly float _width;
        private readonly float _height;
        private readonly float _end;
        private readonly Divider[] _dividers;
        public float? LabelWidth;

        // From start, each shown button takes a gap and then up to width, narrower when they would leave less than
        // a short piece of the first divider.
        public Bar(RectTransform panel, string[] names, float start, float y, float width, float height, params Transform[] dividers)
        {
            _panel = panel;
            _names = names;
            _start = start;
            _y = y;
            _width = width;
            _height = height;
            _dividers = System.Array.ConvertAll(dividers, d => d is RectTransform rect ? new Divider(rect, panel) : null);
            _end = (_dividers.Length > 0 && _dividers[0] != null ? _dividers[0].Right : panel.rect.width) - MinDividerWidth;
        }

        public void Arrange()
        {
            Shown.Clear();
            foreach (var name in _names)
            {
                if (_panel.Find(name) is RectTransform button && button.gameObject.activeSelf)
                    Shown.Add(button);
            }

            var width = Shown.Count > 0 ? Mathf.Min(_width, (_end - _start) / Shown.Count - Spacing) : _width;
            var x = _start;
            foreach (var button in Shown)
            {
                x += Spacing;
                Place(button, new Vector2(x + width / 2f, _y), new Vector2(width, _height));
                x += width;
                if (LabelWidth.HasValue && button.Find("Text") is RectTransform label && label.sizeDelta.x != LabelWidth.Value - width)
                    label.sizeDelta = new Vector2(LabelWidth.Value - width, label.sizeDelta.y);
            }

            foreach (var divider in _dividers)
                divider?.StartAfter(x);
        }

        private static void Place(RectTransform button, Vector2 position, Vector2 size)
        {
            if (button.anchorMin != Vector2.zero || button.anchorMax != Vector2.zero)
                button.anchorMin = button.anchorMax = Vector2.zero;
            if (button.pivot != Center)
                button.pivot = Center;
            if (button.sizeDelta != size)
                button.sizeDelta = size;
            if (button.anchoredPosition != position)
                button.anchoredPosition = position;
        }
    }

    // A bar's divider line, whose left end moves right past the buttons. Auga shows and hides the player bar's two
    // dividers for its trash setting, so their active state is left alone.
    private class Divider
    {
        private readonly RectTransform _rect;
        private readonly float _left;
        private readonly float _offsetMin;
        public readonly float Right;

        public Divider(RectTransform rect, RectTransform panel)
        {
            _rect = rect;
            _left = LeftEdge(rect, panel);
            Right = RightEdge(rect, panel);
            _offsetMin = rect.offsetMin.x;
        }

        public void StartAfter(float x)
        {
            if (_rect == null)
                return;
            var left = Mathf.Clamp(x, _left, Mathf.Max(_left, Right - MinDividerWidth));
            var offsetMin = new Vector2(_offsetMin + left - _left, _rect.offsetMin.y);
            if (_rect.offsetMin != offsetMin)
                _rect.offsetMin = offsetMin;
        }
    }
}
