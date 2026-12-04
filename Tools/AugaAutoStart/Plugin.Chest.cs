using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ValheimAutoTest;

namespace AugaAutoStart
{
    // AUGA_TEST_CHEST: a chest opened with Equipment and Quick Slots and Quick Stack Store loaded (each optional, passed
    // with -Plugin), the mix one player's report was about.
    public partial class Plugin
    {
        private const string EaqsGuid = "randyknapp.mods.equipmentandquickslots";
        private const string QssGuid = "goldenrevolver.quick_stack_store";

        private static IEnumerator Chest()
        {
            var setting = Environment.GetEnvironmentVariable("AUGA_TEST_CHEST");
            if (setting != "1" && setting != "only") yield break;
            var gui = InventoryGui.instance;
            var player = Player.m_localPlayer;

            // Equipment and Quick Slots' extra rows change while the inventory is closed, so the player panel still
            // has its old height when the chest opens and the mod resizes it on the first frame, while the open
            // animation plays, as on the first chest after every spawn
            var extraRows = EaqsExtraRows();
            var oldExtraRows = extraRows?.BoxedValue;
            if (extraRows != null)
                Try(() => extraRows.BoxedValue = 2);
            Debug.Log("[AugaAutoStart] chest: " + (extraRows != null ? $"Equipment and Quick Slots extra rows {oldExtraRows} -> {extraRows.BoxedValue}, its Auga API sees Auga: {EaqsSeesAuga()}" : "Equipment and Quick Slots is not loaded"));

            GameObject chest = null;
            Try(() => chest = UnityEngine.Object.Instantiate(ZNetScene.instance.GetPrefab("piece_chest_wood"), player.transform.position + player.transform.forward * 2.5f, Quaternion.LookRotation(-player.transform.forward)));
            yield return new WaitForSecondsRealtime(1f);
            var container = chest != null ? chest.GetComponent<Container>() : null;
            if (container == null)
            {
                AutoTest.Fail("AUGA_TEST_CHEST: no chest was spawned");
                yield break;
            }
            Try(() =>
            {
                container.GetInventory().AddItem(ZNetScene.instance.GetPrefab("Wood"), 20);
                container.GetInventory().AddItem(ZNetScene.instance.GetPrefab("Stone"), 10);
            });

            Debug.Log("[AugaAutoStart] chest: open");
            Try(() => gui.Show(container));
            for (var frame = 1; frame <= 3; frame++)
            {
                yield return null;
                Try(() => Debug.Log($"[AugaAutoStart] chest frame {frame}: player panel y={gui.m_player.anchoredPosition.y:0.#} height={gui.m_player.sizeDelta.y:0.#}, container y={gui.m_container.anchoredPosition.y:0.#}"));
            }
            yield return new WaitForSecondsRealtime(2f);
            Shot("19_chest");
            Try(() => CheckContainerBelowPlayer(gui, "chest opened"));
            Try(() => CheckPlayerPanelRows(gui, "chest opened"));
            Try(() => LogQssButtons(gui));
            Try(() => CheckQssBars(gui, true, "chest opened"));
            // a screenshot is taken at the end of the frame, so nothing changes before the next one
            yield return null;

            if (extraRows != null)
            {
                Debug.Log("[AugaAutoStart] chest: extra rows 3 while open");
                Try(() => extraRows.BoxedValue = 3);
                yield return new WaitForSecondsRealtime(1.5f);
                Shot("19a_chest_extrarows");
                Try(() => CheckContainerBelowPlayer(gui, "extra rows changed while open"));
                Try(() => CheckPlayerPanelRows(gui, "extra rows changed while open"));
                yield return null;

                // the reporting player's character: six rows bought from the trader and the five extra rows at most
                Debug.Log("[AugaAutoStart] chest: six vanilla rows and five extra rows while open");
                Try(() => player.SetInventorySize(6));
                Try(() => extraRows.BoxedValue = 5);
                yield return new WaitForSecondsRealtime(1.5f);
                Shot("19b_chest_11rows");
                Try(() => CheckContainerBelowPlayer(gui, "eleven rows"));
                Try(() => CheckPlayerPanelRows(gui, "eleven rows"));
                yield return null;

                // the most rows there can be: no room for the container below the player panel
                Debug.Log("[AugaAutoStart] chest: nine vanilla rows and five extra rows while open");
                Try(() => player.SetInventorySize(9));
                yield return new WaitForSecondsRealtime(1.5f);
                Shot("19b_chest_14rows");
                Try(() => CheckContainerBelowPlayer(gui, "fourteen rows"));
                Try(() => CheckPlayerPanelRows(gui, "fourteen rows"));
                yield return null;

                // with a large GUI scale there is no room below the player panel: the container has to stay on screen
                var guiScale = PlatformPrefs.GetFloat("GuiScale", GuiScaler.PlatformDefaultScaling);
                Debug.Log($"[AugaAutoStart] chest: GUI scale {guiScale} -> 1.5, chest opened again");
                Try(() => GuiScaler.SetScale(1.5f));
                yield return null;
                Try(() => gui.Show(container));
                yield return new WaitForSecondsRealtime(1.5f);
                Shot("19b_chest_14rows_largegui");
                Try(() => CheckContainerBelowPlayer(gui, "fourteen rows, large GUI"));
                yield return null;
                Try(() => GuiScaler.SetScale(guiScale));
                Try(() => player.SetInventorySize(4));
                yield return new WaitForSecondsRealtime(0.5f);
            }

            yield return QssFavoriting(gui);

            Try(() => gui.Hide());
            yield return new WaitForSecondsRealtime(1f);
            Try(() => ZNetScene.instance.Destroy(chest));
            yield return QssInventoryButtons(gui);
            if (extraRows != null)
                Try(() => extraRows.BoxedValue = oldExtraRows);
            yield return new WaitForSecondsRealtime(1f);
        }

        private static ConfigEntryBase EaqsExtraRows()
        {
            if (!Chainloader.PluginInfos.TryGetValue(EaqsGuid, out var info) || info.Instance == null)
                return null;
            return info.Instance.Config.Keys.Where(k => k.Section == "Inventory" && k.Key == "Extra Inventory Rows").Select(k => info.Instance.Config[k]).FirstOrDefault();
        }

        private static string EaqsSeesAuga()
        {
            var api = Chainloader.PluginInfos[EaqsGuid].Instance.GetType().Assembly.GetType("Auga.API");
            var isLoaded = api?.GetMethod("IsLoaded", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            return isLoaded != null ? isLoaded.Invoke(null, null).ToString() : "no API";
        }

        private static void WorldEdges(RectTransform rect, out float top, out float bottom)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            bottom = corners[0].y;
            top = corners[1].y;
        }

        // The container panel's top must be below the player panel's bottom, unless there is no room for it there.
        private static void CheckContainerBelowPlayer(InventoryGui gui, string when)
        {
            WorldEdges(gui.m_player, out var playerTop, out var playerBottom);
            WorldEdges(gui.m_container, out var containerTop, out var containerBottom);
            LogRect(gui.m_player, 0);
            LogRect(gui.m_container, 0);
            var scale = gui.m_container.lossyScale.y;
            var overlap = (containerTop - playerBottom) / scale;
            Debug.Log($"[AugaAutoStart] chest ({when}): player panel {playerTop:0}..{playerBottom:0}, container {containerTop:0}..{containerBottom:0} on a {Screen.height} px screen; container top {overlap:0.#} units above the player panel's bottom");
            if (playerBottom < 0f)
                Debug.LogWarning($"[AugaAutoStart] chest ({when}): the player panel runs off the bottom of the screen");
            if (containerBottom < 0f)
                AutoTest.Fail($"AUGA_TEST_CHEST ({when}): the container panel runs {-containerBottom:0} px off the bottom of the screen");
            if (overlap <= 1f)
                return;
            if (containerBottom / scale > 30f)
                AutoTest.Fail($"AUGA_TEST_CHEST ({when}): the container panel covers {overlap:0} units of the player panel although there is room below it");
            else
                Debug.Log($"[AugaAutoStart] chest ({when}): no room below the player panel, the container stays on screen over its last rows");
        }

        private static void CheckPlayerPanelRows(InventoryGui gui, string when)
        {
            var rows = Player.m_localPlayer.GetInventory().GetHeight();
            var expected = gui.m_playerHeight + (gui.m_playerGrid.m_height - 4) * gui.m_invGridHeight;
            Debug.Log($"[AugaAutoStart] chest ({when}): inventory {rows} rows, grid {gui.m_playerGrid.m_height} rows ({gui.m_playerGrid.m_elements.Count} slots), player panel height {gui.m_player.sizeDelta.y:0.#} (grid rows give {expected:0.#})");
            var extraRows = EaqsExtraRows();
            if (extraRows == null)
                return;
            var visibleRows = (int)Chainloader.PluginInfos[EaqsGuid].Instance.GetType().Assembly.GetType("EquipmentAndQuickSlots.Slots").GetProperty("VisibleRows").GetValue(null);
            var forVisible = gui.m_playerHeight + (visibleRows - 4) * gui.m_invGridHeight;
            if (Mathf.Abs(gui.m_player.sizeDelta.y - forVisible) > 1f)
                AutoTest.Fail($"AUGA_TEST_CHEST ({when}): Equipment and Quick Slots shows {visibleRows} rows (extra rows {extraRows.BoxedValue}) but the player panel is {gui.m_player.sizeDelta.y:0.#} high, not {forVisible:0.#}");
        }

        // Quick Stack Store clones the container's take-all button for its own buttons
        private static void LogQssButtons(InventoryGui gui)
        {
            if (!Chainloader.PluginInfos.ContainsKey(QssGuid))
                return;
            foreach (var button in gui.GetComponentsInChildren<Button>(true).Where(b => b.transform.parent == gui.m_player || b.transform.parent == gui.m_container))
            {
                var label = button.GetComponentInChildren<TMP_Text>(true);
                Debug.Log($"[AugaAutoStart] chest button {PathOf(button.transform)} active={button.gameObject.activeInHierarchy} label='{(label != null ? label.text : "-")}' listeners={button.onClick.GetPersistentEventCount()}+runtime");
                LogRect((RectTransform)button.transform, 1);
            }
        }

        private static readonly string[] QssContainerBar = { "TakeAll", "quickStackToContainerButton", "storeAllButton", "restockFromContainerButton", "sortContainerButton", "RecycleAll", "Weight" };
        private static readonly string[] QssPlayerBar = { "Armor", "sortInventoryButton", "restockAreaButton", "quickStackAreaButton", "favoritingTogglingButton", "Weight" };

        // The inventory without a container, where Quick Stack Store shows its favoriting button, and again with
        // Auga's trash button in the player panel's bar.
        private static IEnumerator QssInventoryButtons(InventoryGui gui)
        {
            if (!Chainloader.PluginInfos.ContainsKey(QssGuid))
                yield break;
            Debug.Log("[AugaAutoStart] chest: inventory without a container");
            Try(() => gui.Show(null));
            yield return new WaitForSecondsRealtime(1.5f);
            Shot("19e_inventory_qss_buttons");
            Try(() => LogQssButtons(gui));
            Try(() => CheckQssBars(gui, false, "no container"));
            yield return null;

            var auga = Chainloader.PluginInfos["randyknapp.mods.auga"].Instance.Config;
            var trash = auga.Keys.Where(k => k.Section == "Options" && k.Key == "UseAugaTrash").Select(k => auga[k]).FirstOrDefault();
            if (trash != null)
            {
                var oldTrash = trash.BoxedValue;
                Debug.Log("[AugaAutoStart] chest: Auga's trash button on");
                Try(() => trash.BoxedValue = true);
                yield return new WaitForSecondsRealtime(0.5f);
                Shot("19f_inventory_qss_trash");
                Try(() => CheckQssBars(gui, false, "trash button on"));
                yield return null;
                Try(() => trash.BoxedValue = oldTrash);
            }
            Try(() => gui.Hide());
            yield return new WaitForSecondsRealtime(1f);
        }

        // Quick Stack Store's buttons sit in a row in their panel's bottom bar: inside the panel, on the bar, clear of
        // each other, of the armor and weight values and of the bar's divider.
        private static void CheckQssBars(InventoryGui gui, bool withContainer, string when)
        {
            if (!Chainloader.PluginInfos.ContainsKey(QssGuid))
                return;
            if (withContainer)
                CheckBar(gui.m_container, QssContainerBar, new[] { "Divider Bottom" }, $"container bar ({when})");
            CheckBar(gui.m_player, QssPlayerBar, new[] { "StandardDivider", "TrashDivider/DividerLeft" }, $"player bar ({when})");
        }

        private static void CheckBar(RectTransform panel, string[] names, string[] dividers, string bar)
        {
            var shown = names.Select(n => panel.Find(n) as RectTransform).Where(r => r != null && r.gameObject.activeInHierarchy)
                .Select(r => (name: r.name, rect: PanelRect(r, panel))).OrderBy(b => b.rect.xMin).ToList();
            Debug.Log($"[AugaAutoStart] {bar}: " + string.Join(", ", shown.Select(b => $"{b.name} x {b.rect.xMin:0.#}..{b.rect.xMax:0.#} y {b.rect.center.y:0.#}")));
            var width = panel.rect.width;
            foreach (var (name, rect) in shown)
            {
                if (rect.xMin < -5f || rect.xMax > width + 1f || rect.center.y < -2f || rect.center.y > 25f)
                    AutoTest.Fail($"AUGA_TEST_CHEST: {name} is not in the {bar}: x {rect.xMin:0.#}..{rect.xMax:0.#}, y {rect.center.y:0.#} in a panel {width:0} wide");
                var label = panel.Find(name + "/Text") as RectTransform;
                if (label != null && label.rect.width < 8f)
                    AutoTest.Fail($"AUGA_TEST_CHEST: {name}'s label is {label.rect.width:0.#} wide in the {bar}, too narrow to show '{label.GetComponent<TMP_Text>()?.text}'");
            }
            for (var i = 1; i < shown.Count; i++)
            {
                if (shown[i].rect.xMin < shown[i - 1].rect.xMax - 0.5f)
                    AutoTest.Fail($"AUGA_TEST_CHEST: {shown[i].name} overlaps {shown[i - 1].name} in the {bar}");
            }
            var buttonsEnd = shown.Where(b => b.name != "Weight").Select(b => b.rect.xMax).DefaultIfEmpty(0f).Max();
            foreach (var path in dividers)
            {
                var divider = panel.Find(path) as RectTransform;
                if (divider == null || !divider.gameObject.activeInHierarchy)
                    continue;
                var rect = PanelRect(divider, panel);
                Debug.Log($"[AugaAutoStart] {bar}: divider {path} x {rect.xMin:0.#}..{rect.xMax:0.#}");
                if (rect.xMin < buttonsEnd - 0.5f)
                    AutoTest.Fail($"AUGA_TEST_CHEST: the {bar}'s divider {path} starts at {rect.xMin:0.#}, under the buttons that end at {buttonsEnd:0.#}");
            }
        }

        // A rect in its panel's space, measured from the panel's bottom-left corner
        private static Rect PanelRect(RectTransform rect, RectTransform panel)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var min = (Vector2)panel.InverseTransformPoint(corners[0]) - panel.rect.min;
            var max = (Vector2)panel.InverseTransformPoint(corners[2]) - panel.rect.min;
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        // Quick Stack Store's favoriting button turns favoriting mode on and off; its favourite slots get a border
        // that has to cover the slot.
        private static IEnumerator QssFavoriting(InventoryGui gui)
        {
            if (!Chainloader.PluginInfos.TryGetValue(QssGuid, out var info))
                yield break;
            var assembly = info.Instance.GetType().Assembly;
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

            var mode = assembly.GetType("QuickStackStore.FavoritingMode");
            var modeProperty = mode?.GetProperty("HasCurrentlyToggledFavoriting", flags);
            var modeField = mode?.GetField("HasCurrentlyToggledFavoriting", flags);
            Func<bool> favoriting = () => (bool)(modeProperty != null ? modeProperty.GetValue(null) : modeField.GetValue(null));
            var button = gui.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "favoritingTogglingButton");
            if (button == null || (modeProperty == null && modeField == null))
            {
                AutoTest.Fail($"AUGA_TEST_CHEST: Quick Stack Store's favoriting button {(button == null ? "was not found" : "found, but not its mode")}");
            }
            else
            {
                var before = favoriting();
                Try(() => button.onClick.Invoke());
                yield return null;
                var after = favoriting();
                var label = button.GetComponentInChildren<TMP_Text>(true);
                Debug.Log($"[AugaAutoStart] chest: favoriting button clicked, mode {before} -> {after}, label '{(label != null ? label.text : "-")}'");
                Shot("19c_chest_favoriting_mode");
                yield return null;
                if (after == before)
                    AutoTest.Fail("AUGA_TEST_CHEST: Quick Stack Store's favoriting button does nothing");
                else
                    Try(() => button.onClick.Invoke());
                yield return null;
            }

            var userConfig = assembly.GetType("QuickStackStore.UserConfig");
            var config = userConfig?.GetMethod("GetPlayerConfig", flags)?.Invoke(null, new object[] { Player.m_localPlayer.GetPlayerID() });
            var toggle = userConfig?.GetMethod("ToggleSlotFavoriting", flags);
            var isFavorited = userConfig?.GetMethod("IsSlotFavorited", flags);
            if (config == null || toggle == null || isFavorited == null)
            {
                AutoTest.Fail("AUGA_TEST_CHEST: Quick Stack Store's slot favoriting was not found");
                yield break;
            }
            var slots = new[] { new Vector2i(1, 1), new Vector2i(3, 2) };
            var toggled = slots.Where(s => !(bool)isFavorited.Invoke(config, new object[] { s })).ToList();
            foreach (var slot in toggled)
                Try(() => toggle.Invoke(config, new object[] { slot }));
            yield return new WaitForSecondsRealtime(0.5f);
            Shot("19d_chest_favorite_slots");
            Try(() =>
            {
                var grid = gui.m_playerGrid;
                foreach (var slot in slots)
                {
                    var element = grid.GetElement(slot.x, slot.y, grid.m_inventory.GetWidth());
                    var border = element.m_queued.transform.Find("QuickStackStoreBorderImage") as RectTransform;
                    if (border == null)
                    {
                        AutoTest.Fail($"AUGA_TEST_CHEST: favourite slot {slot} has no Quick Stack Store border");
                        continue;
                    }
                    var slotRect = (RectTransform)element.transform;
                    var borderCenter = slotRect.InverseTransformPoint(border.TransformPoint(border.rect.center));
                    var offset = (Vector2)borderCenter - slotRect.rect.center;
                    var image = border.GetComponent<Image>();
                    Debug.Log($"[AugaAutoStart] chest: favourite slot {slot} border {border.rect.size} (slot {slotRect.rect.size}), {offset.magnitude:0.#} off the slot's centre, shown={image != null && image.enabled && border.gameObject.activeInHierarchy}");
                    if (Vector2.Distance(border.rect.size, slotRect.rect.size) > 2f || offset.magnitude > 2f)
                        AutoTest.Fail($"AUGA_TEST_CHEST: Quick Stack Store's border on favourite slot {slot} is {border.rect.size} at {offset} from the centre of a {slotRect.rect.size} slot");
                }
            });
            yield return null;
            foreach (var slot in toggled)
                Try(() => toggle.Invoke(config, new object[] { slot }));
        }
    }
}
