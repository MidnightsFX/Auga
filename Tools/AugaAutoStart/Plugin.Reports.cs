using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using ValheimAutoTest;

namespace AugaAutoStart
{
    // AUGA_TEST_REPORTS: the checks behind the December 2026 player reports. Equipment and Quick Slots is optional (pass
    // it with -Plugin); without it the quick slot bar check is skipped.
    public partial class Plugin
    {
        private const string AugaGuid = "randyknapp.mods.auga";

        private static IEnumerator Reports()
        {
            var setting = Environment.GetEnvironmentVariable("AUGA_TEST_REPORTS");
            if (setting != "1" && setting != "only") yield break;
            var player = Player.m_localPlayer;
            if (player == null || player.IsDead())
            {
                AutoTest.Fail("AUGA_TEST_REPORTS: the character is dead, so the report checks could not run");
                yield break;
            }
            // the chat step leaves the chat open; it is closed as Escape closes it
            Try(() => { EventSystem.current.SetSelectedGameObject(null); if (Chat.instance != null) Chat.instance.m_input.gameObject.SetActive(false); });
            // a creature that kills the character would empty its inventory and hotbars under the checks
            var godMode = player.InGodMode();
            player.SetGodMode(true);
            yield return QuickSlotBar();
            yield return LongerFood();
            yield return BuildMenuReopen();
            yield return StatBarSize();
            yield return CarryWeight();
            yield return TooltipRemoval();
            yield return FoodTimers();
            yield return RepairButton();
            if (player != null)
                player.SetGodMode(godMode);
        }

        private static ConfigEntryBase AugaSetting(string section, string key)
        {
            if (!Chainloader.PluginInfos.TryGetValue(AugaGuid, out var info) || info.Instance == null)
                return null;
            return info.Instance.Config.Keys.Where(k => k.Section == section && k.Key == key).Select(k => info.Instance.Config[k]).FirstOrDefault();
        }

        private static Rect ScreenRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        // A player could use the quick slots by their keys but never saw the bar. Three items go into the quick slots and
        // a food with eitr brings up the eitr bar; every slot of the bar has to be on screen and drawn above any stat bar
        // it overlaps.
        private static IEnumerator QuickSlotBar()
        {
            var slotsType = AccessTools.TypeByName("EquipmentAndQuickSlots.Slots");
            if (!Chainloader.PluginInfos.ContainsKey(EaqsGuid) || slotsType == null)
            {
                Debug.Log("[AugaAutoStart] reports: Equipment and Quick Slots is not loaded, no quick slot bar check");
                yield break;
            }
            Debug.Log("[AugaAutoStart] reports: quick slot bar");
            var player = Player.m_localPlayer;
            var inventory = player.GetInventory();
            var added = new List<ItemDrop.ItemData>();
            Try(() =>
            {
                var quickSlots = (Array)AccessTools.Method(slotsType, "GetQuickSlots").Invoke(null, null);
                var names = new[] { "Raspberry", "Blueberries", "MushroomYellow" };
                for (var i = 0; i < quickSlots.Length && i < names.Length; i++)
                {
                    var pos = Traverse.Create(quickSlots.GetValue(i)).Property("GridPosition").GetValue<Vector2i>();
                    var item = inventory.AddItem(names[i], 5, 1, 0, 0L, "", pos, false);
                    Debug.Log($"[AugaAutoStart] quick slot {i} at {pos}: {(item != null ? item.m_shared.m_name + " at " + item.m_gridPos : "not added")}");
                    if (item != null) added.Add(item);
                }
                var magecap = ObjectDB.instance.GetItemPrefab("MushroomMagecap");
                var food = magecap.GetComponent<ItemDrop>().m_itemData.Clone();
                food.m_dropPrefab = magecap;
                player.EatFood(food);
            });
            yield return new WaitForSecondsRealtime(1.5f);

            var bar = Hud.instance.m_rootObject.transform.Find("QuickSlotsHotkeyBar") as RectTransform;
            if (bar == null)
            {
                AutoTest.Fail("AUGA_TEST_REPORTS: Equipment and Quick Slots made no QuickSlotsHotkeyBar");
                yield break;
            }
            Try(() =>
            {
                LogRect(bar, 0);
                LogRect((RectTransform)Hud.instance.m_rootObject.transform.Find("HotKeyBar"), 0);
                LogRect((RectTransform)Hud.instance.m_rootObject.transform.Find("EitrBar"), 0);
                Debug.Log($"[AugaAutoStart] quick slot bar sibling {bar.GetSiblingIndex()}, components: {string.Join(", ", bar.GetComponents<Component>().Select(c => c != null ? c.GetType().Name : "null"))}");
                var hotkeyBar = bar.GetComponent<HotkeyBar>();
                if (hotkeyBar.m_elements.Count == 0)
                    AutoTest.Fail("AUGA_TEST_REPORTS: the quick slot bar shows no slots with three items in the quick slots");
                var screen = new Rect(0f, 0f, Screen.width, Screen.height);
                var hudroot = Hud.instance.m_rootObject.transform;
                foreach (var element in hotkeyBar.m_elements)
                {
                    var rect = ScreenRect((RectTransform)element.m_go.transform);
                    Debug.Log($"[AugaAutoStart] quick slot element {element.m_go.name} screen rect {rect}");
                    if (!screen.Overlaps(rect) || !element.m_go.activeInHierarchy)
                        AutoTest.Fail($"AUGA_TEST_REPORTS: quick slot element at {rect} is not on screen");
                    foreach (var name in new[] { "HealthBar", "StaminaBar", "EitrBar", "FoodPanel0", "FoodPanel1", "FoodPanel2" })
                    {
                        var other = hudroot.Find(name) as RectTransform;
                        if (other == null || !other.gameObject.activeInHierarchy || other.GetSiblingIndex() < bar.GetSiblingIndex())
                            continue;
                        var otherRect = ScreenRect(other);
                        if (otherRect.Overlaps(rect))
                            AutoTest.Fail($"AUGA_TEST_REPORTS: quick slot element at {rect} lies under {name} at {otherRect}");
                    }
                }
            });
            Shot("30_quickslots");
            yield return null;
            Try(() => { foreach (var item in added) inventory.RemoveItem(item); player.ClearFood(); });
            yield return new WaitForSecondsRealtime(0.5f);
        }

        private static bool _longerFood;

        // as FoodDurationMultiplier does: the food eaten is given longer than the item's burn time
        public static void LongerFoodPostfix(Player __instance, ItemDrop.ItemData item, bool __result)
        {
            if (!_longerFood || !__result) return;
            foreach (var food in __instance.m_foods)
            {
                if (food.m_item.m_shared.m_name == item.m_shared.m_name)
                    food.m_time = item.m_shared.m_foodBurnTime * 1.5f;
            }
        }

        // Every food readout must show a full duration no shorter than the time left, and the time left as a share of it.
        private static IEnumerator LongerFood()
        {
            Debug.Log("[AugaAutoStart] reports: food lasting longer than its burn time");
            var harmony = new Harmony("augatest.longerfood");
            Try(() => harmony.Patch(AccessTools.Method(typeof(Player), nameof(Player.EatFood)), postfix: new HarmonyMethod(typeof(Plugin), nameof(LongerFoodPostfix)) { priority = Priority.Last }));
            _longerFood = true;
            var player = Player.m_localPlayer;
            Try(() =>
            {
                player.ClearFood();
                foreach (var food in new[] { "CookedMeat", "NeckTailGrilled", "Raspberry" })
                {
                    var prefab = ObjectDB.instance.GetItemPrefab(food);
                    var item = prefab.GetComponent<ItemDrop>().m_itemData.Clone();
                    item.m_dropPrefab = prefab;
                    player.EatFood(item);
                }
            });
            _longerFood = false;
            Try(() => harmony.UnpatchSelf());
            Try(() => InventoryGui.instance.Show(null));
            yield return new WaitForSecondsRealtime(2f);
            Try(() =>
            {
                var controllers = Hud.instance.GetComponentsInChildren<MonoBehaviour>(true).Concat(InventoryGui.instance.GetComponentsInChildren<MonoBehaviour>(true))
                    .Where(c => c != null && c.GetType().Name == "PlayerPanelFoodController").ToList();
                var checkedTexts = 0;
                foreach (var controller in controllers)
                {
                    var t = Traverse.Create(controller);
                    var index = t.Field("Index").GetValue<int>();
                    if (index >= player.m_foods.Count) continue;
                    var food = player.m_foods[index];
                    var fill = t.Field("CountdownImage").GetValue<Image>()?.fillAmount ?? -1f;
                    var text = t.Field("TimeRemainingText").GetValue<TMP_Text>();
                    Debug.Log($"[AugaAutoStart] food {index} {food.m_item.m_shared.m_name}: time {food.m_time:0} burn {food.m_item.m_shared.m_foodBurnTime:0}, readout '{(text != null ? text.text : "-")}' fill {fill:0.00} ({PathOf(controller.transform)})");
                    if (fill > 1.001f)
                        AutoTest.Fail($"AUGA_TEST_REPORTS: food countdown of {food.m_item.m_shared.m_name} filled past full ({fill:0.00})");
                    if (text == null) continue;
                    checkedTexts++;
                    var parts = System.Text.RegularExpressions.Regex.Replace(text.text, "<.*?>", "").Split('/');
                    if (parts.Length == 2 && TimeSpan.TryParseExact(parts[0].Trim(), @"m\:ss", null, out var left) && TimeSpan.TryParseExact(parts[1].Trim(), @"m\:ss", null, out var full))
                    {
                        if (full < left)
                            AutoTest.Fail($"AUGA_TEST_REPORTS: food readout '{parts[0].Trim()} / {parts[1].Trim()}' shows more time left than the full duration");
                    }
                    else
                        AutoTest.Fail($"AUGA_TEST_REPORTS: food readout '{text.text}' could not be read");
                }
                if (checkedTexts == 0)
                    AutoTest.Fail("AUGA_TEST_REPORTS: no food readout with a time was found");
            });
            Shot("31_food_longer");
            yield return null;
            Try(() => InventoryGui.instance.Hide());
            Try(() => player.ClearFood());
            yield return new WaitForSecondsRealtime(1f);
        }

        private static string StateOf(Selectable selectable)
        {
            return Traverse.Create(selectable).Property("currentSelectionState").GetValue()?.ToString() ?? "-";
        }

        // A player found the piece picked last not selected when the build menu opened again. A piece far down the
        // list is scrolled to and clicked, once under Show All and once under a category; when the right button opens
        // the menu again the category has to be the same, and the piece's button the selected one, showing it, in
        // view. BuildUi hands its buttons out again on every opening, so the button is looked up by piece.
        private static IEnumerator BuildMenuReopen()
        {
            yield return BuildMenuReopen(false, "32_buildmenu_reopened");
            yield return BuildMenuReopen(true, "32b_buildmenu_reopened_category");
        }

        private static IEnumerator BuildMenuReopen(bool category, string shot)
        {
            Debug.Log($"[AugaAutoStart] reports: build menu reopened{(category ? " in a category" : "")}");
            var player = Player.m_localPlayer;
            var noCost = player.m_noPlacementCost;
            ItemDrop.ItemData hammer = null;
            Try(() =>
            {
                // with no placement cost every piece is offered, so the menu has pieces whatever the character knows
                player.m_noPlacementCost = true;
                hammer = player.GetInventory().AddItem("Hammer", 1, 1, 0, 0L, "", false);
                player.EquipItem(hammer);
                player.UpdateAvailablePiecesList();
            });
            if (hammer == null)
            {
                AutoTest.Fail("AUGA_TEST_REPORTS: no hammer for the build menu check");
                player.m_noPlacementCost = noCost;
                yield break;
            }
            yield return new WaitForSecondsRealtime(1f);
            var buildUi = Hud.instance.m_buildUi;
            Try(() => Hud.instance.TogglePieceSelection());
            yield return new WaitForSecondsRealtime(1f);
            var tagId = -1;
            if (category)
            {
                Try(() =>
                {
                    var tags = buildUi.m_tagButtons.Where(t => t.m_tagId >= 0).ToList();
                    var tag = tags.Count > 0 ? tags[tags.Count / 2] : null;
                    if (tag == null) return;
                    tagId = tag.m_tagId;
                    buildUi.OnSelectTag(tagId);
                    Debug.Log($"[AugaAutoStart] build menu: category {tag.m_displayName} ({tagId})");
                });
                yield return new WaitForSecondsRealtime(0.5f);
            }
            BuildUiPieceButton picked = null;
            Try(() =>
            {
                var buttons = buildUi.m_pieceButtons.Where(b => b.gameObject.activeInHierarchy && !b.Piece.m_repairPiece && !b.Piece.m_removePiece).ToList();
                picked = buttons.Count > 0 ? buttons[buttons.Count * 2 / 3] : null;
                if (picked != null)
                    BuildUi.FocusScrollingAt((RectTransform)picked.transform, buildUi.m_pieceScrollRect, true);
                Debug.Log($"[AugaAutoStart] build menu: {buttons.Count} piece buttons, picking {(picked != null ? picked.name + " " + picked.Piece.name : "none")}");
            });
            if (picked == null)
            {
                AutoTest.Fail("AUGA_TEST_REPORTS: the build menu has no piece buttons");
                Try(() => Hud.HidePieceSelection());
                Try(() => { player.UnequipItem(hammer); player.GetInventory().RemoveItem(hammer); });
                player.m_noPlacementCost = noCost;
                yield break;
            }
            yield return null;
            var pickedName = picked.Piece.name;
            // a click as the mouse makes it: the press selects the button, the release picks the piece and closes the menu
            Try(() =>
            {
                var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = ScreenRect((RectTransform)picked.transform).center };
                ExecuteEvents.Execute(picked.gameObject, data, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(picked.gameObject, data, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(picked.gameObject, data, ExecuteEvents.pointerClickHandler);
            });
            yield return new WaitForSecondsRealtime(1f);
            Try(() => Debug.Log($"[AugaAutoStart] build menu after the click: visible={Hud.IsPieceSelectionVisible()} selected piece {(player.GetSelectedPiece() != null ? player.GetSelectedPiece().name : "none")} (picked {pickedName})"));
            Try(() => { if (Hud.IsPieceSelectionVisible()) Hud.HidePieceSelection(); });
            // the pointer goes to the corner, away from every piece
            Try(() => { if (Mouse.current != null) Mouse.current.WarpCursorPosition(new Vector2(5f, 5f)); });
            yield return new WaitForSecondsRealtime(1f);

            yield return HoldRightMouse(6);
            if (!Hud.IsPieceSelectionVisible())
            {
                AutoTest.Fail("AUGA_TEST_REPORTS: a right-click did not open the build menu again");
                Try(() => Hud.instance.TogglePieceSelection());
            }
            yield return new WaitForSecondsRealtime(1f);
            Try(() =>
            {
                var selected = EventSystem.current.currentSelectedGameObject;
                var button = buildUi.m_pieceButtons.FirstOrDefault(b => b.gameObject.activeInHierarchy && b.Piece.name == pickedName);
                if (button == null)
                {
                    AutoTest.Fail($"AUGA_TEST_REPORTS: the build menu reopened without a button for {pickedName}");
                    return;
                }
                var state = StateOf(button.GetComponent<Selectable>());
                var rect = ScreenRect((RectTransform)button.transform);
                var view = ScreenRect(buildUi.m_pieceScrollRect.viewport);
                Debug.Log($"[AugaAutoStart] build menu reopened: category {buildUi.m_currentTagId}, selected object {(selected != null ? PathOf(selected.transform) : "none")}; {pickedName} on {button.name}, state {state}, at {rect} in view {view}");
                if (buildUi.m_currentTagId != tagId)
                    AutoTest.Fail($"AUGA_TEST_REPORTS: the build menu reopened in category {buildUi.m_currentTagId}, not {tagId} where {pickedName} was picked");
                if (selected != button.gameObject)
                    AutoTest.Fail($"AUGA_TEST_REPORTS: the build menu reopened with {(selected != null ? selected.name : "nothing")} selected instead of {pickedName}");
                else if (state != "Selected")
                    AutoTest.Fail($"AUGA_TEST_REPORTS: {pickedName} is selected but its button looks {state}");
                if (!view.Contains(rect.center))
                    AutoTest.Fail($"AUGA_TEST_REPORTS: the build menu reopened with {pickedName} out of view ({rect} outside {view})");
            });
            Shot(shot);
            yield return null;
            Try(() => Hud.HidePieceSelection());
            Try(() => player.UnequipItem(hammer));
            Try(() => player.GetInventory().RemoveItem(hammer));
            player.m_noPlacementCost = noCost;
            yield return new WaitForSecondsRealtime(1f);
        }

        // the right button pressed and held for a few frames, as a player opens the build menu. The press is queued on
        // the Input System's mouse, which the game reads, so the real pointer is left alone.
        private static IEnumerator HoldRightMouse(int frames)
        {
            var mouse = Mouse.current;
            if (mouse == null)
                yield break;
            var corner = new Vector2(5f, 5f);
            for (var i = 0; i < frames; i++)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = corner }.WithButton(MouseButton.Right));
                yield return null;
            }
            InputSystem.QueueStateEvent(mouse, new MouseState { position = corner });
            yield return null;
        }

        // A player with a lot of health found the bars far too long. With six hundred health the health bar may reach
        // half the screen height at most, and [StatBars] Scale makes the bars and their places smaller together.
        private static IEnumerator StatBarSize()
        {
            Debug.Log("[AugaAutoStart] reports: stat bar size");
            var scale = AugaSetting("StatBars", "Scale");
            var maxLength = AugaSetting("StatBars", "MaxLength");
            var hudroot = Hud.instance.m_rootObject.transform;
            var health = hudroot.Find("HealthBar") as RectTransform;
            if (scale == null || maxLength == null || health == null)
            {
                AutoTest.Fail($"AUGA_TEST_REPORTS: {(health == null ? "no hudroot/HealthBar" : "no [StatBars] Scale or MaxLength setting")}");
                yield break;
            }
            var player = Player.m_localPlayer;
            var baseHp = player.m_baseHP;
            Try(() => { player.m_baseHP = 600f; player.UpdateFood(0f, true); player.SetHealth(player.GetMaxHealth()); });
            yield return new WaitForSecondsRealtime(1f);
            Try(() => CheckBarLength(health, (float)maxLength.BoxedValue, "600 health"));
            Shot("33_statbars_long");
            yield return null;

            var oldScale = scale.BoxedValue;
            var before = health.anchoredPosition;
            Try(() => scale.BoxedValue = 0.6f);
            yield return new WaitForSecondsRealtime(1f);
            Try(() =>
            {
                foreach (var name in new[] { "HealthBar", "StaminaBar", "EitrBar", "FoodPanel0" })
                {
                    var rect = hudroot.Find(name) as RectTransform;
                    if (rect == null) continue;
                    LogRect(rect, 0);
                    if (Mathf.Abs(rect.localScale.x - 0.6f) > 0.01f)
                        AutoTest.Fail($"AUGA_TEST_REPORTS: {name} has scale {rect.localScale.x:0.##} with [StatBars] Scale 0.6");
                }
                if ((health.anchoredPosition - before * 0.6f).magnitude > 0.5f)
                    AutoTest.Fail($"AUGA_TEST_REPORTS: the health bar is at {health.anchoredPosition} with [StatBars] Scale 0.6, not {before * 0.6f}");
                CheckBarLength(health, (float)maxLength.BoxedValue, "600 health at scale 0.6");
            });
            Shot("33b_statbars_scaled");
            yield return null;
            Try(() => scale.BoxedValue = oldScale);
            Try(() => { player.m_baseHP = baseHp; player.UpdateFood(0f, true); });
            yield return new WaitForSecondsRealtime(1f);
        }

        private static void CheckBarLength(RectTransform panel, float share, string when)
        {
            var background = panel.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == "BackgroundPotential" || r.name == "Background");
            var bar = panel.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "AugaHealthBar");
            var potential = bar != null ? Traverse.Create(bar).Field("BackgroundPotential").GetValue<RectTransform>() : background;
            var length = ScreenRect(potential).width;
            Debug.Log($"[AugaAutoStart] health bar {when}: {length:0} px long on a {Screen.width}x{Screen.height} screen (at most {share:0.##} of the height)");
            if (share > 0f && length > Screen.height * share + 2f)
                AutoTest.Fail($"AUGA_TEST_REPORTS: the health bar is {length:0} px long with {when}, more than {share:0.##} of the screen height {Screen.height}");
        }

        // The readout shows when the weight changes, fades after its delay, and stays while the load is near the limit.
        private static IEnumerator CarryWeight()
        {
            Debug.Log("[AugaAutoStart] reports: carry weight");
            var readout = Hud.instance.m_rootObject.transform.Find("CarryWeight");
            var group = readout != null ? readout.GetComponent<CanvasGroup>() : null;
            var delaySetting = AugaSetting("CarryWeight", "FadeDelay");
            if (group == null || delaySetting == null)
            {
                AutoTest.Fail($"AUGA_TEST_REPORTS: {(group == null ? "no hudroot/CarryWeight with a CanvasGroup" : "no [CarryWeight] FadeDelay setting")}");
                yield break;
            }
            var player = Player.m_localPlayer;
            var inventory = player.GetInventory();
            var oldDelay = delaySetting.BoxedValue;
            Try(() => delaySetting.BoxedValue = 2f);
            yield return new WaitForSecondsRealtime(3.5f);
            Try(() => Debug.Log($"[AugaAutoStart] carry weight at rest: alpha {group.alpha:0.00}, text '{readout.GetComponentInChildren<TMP_Text>()?.text}'"));
            if (group.alpha > 0.01f)
                AutoTest.Fail($"AUGA_TEST_REPORTS: the carry weight readout shows (alpha {group.alpha:0.00}) though the weight has not changed");

            Try(() => inventory.AddItem(ZNetScene.instance.GetPrefab("Wood"), 30));
            yield return new WaitForSecondsRealtime(0.6f);
            Try(() => Debug.Log($"[AugaAutoStart] carry weight after picking up wood: alpha {group.alpha:0.00}, text '{readout.GetComponentInChildren<TMP_Text>()?.text}'"));
            if (group.alpha < 0.99f)
                AutoTest.Fail($"AUGA_TEST_REPORTS: the carry weight readout did not show when the weight changed (alpha {group.alpha:0.00})");
            Try(() => LogRect((RectTransform)readout, 0));
            Shot("34_carryweight");
            yield return new WaitForSecondsRealtime(3.5f);
            if (group.alpha > 0.01f)
                AutoTest.Fail($"AUGA_TEST_REPORTS: the carry weight readout did not fade (alpha {group.alpha:0.00})");

            var added = new List<ItemDrop.ItemData>();
            Try(() =>
            {
                var target = player.GetMaxCarryWeight() * 0.95f;
                var iron = ZNetScene.instance.GetPrefab("Iron").GetComponent<ItemDrop>().m_itemData;
                while (inventory.GetTotalWeight() + iron.m_shared.m_weight <= target && inventory.HaveEmptySlot())
                {
                    var item = inventory.AddItem("Iron", 1, 1, 0, 0L, "", false);
                    if (item == null) break;
                    added.Add(item);
                }
                Debug.Log($"[AugaAutoStart] carry weight {inventory.GetTotalWeight():0} of {player.GetMaxCarryWeight():0}");
            });
            yield return new WaitForSecondsRealtime(4f);
            Try(() => Debug.Log($"[AugaAutoStart] carry weight near the limit: alpha {group.alpha:0.00}, text '{readout.GetComponentInChildren<TMP_Text>()?.text}'"));
            if (group.alpha < 0.99f)
                AutoTest.Fail($"AUGA_TEST_REPORTS: the carry weight readout faded at {inventory.GetTotalWeight():0} of {player.GetMaxCarryWeight():0}");
            Shot("34b_carryweight_nearlyfull");
            yield return null;
            Try(() =>
            {
                foreach (var item in added) inventory.RemoveItem(item);
                inventory.RemoveItem("$item_wood", 30);
                delaySetting.BoxedValue = oldDelay;
            });
            yield return new WaitForSecondsRealtime(1f);
        }

        // A player's log had Unity refusing to remove ItemTooltip from a slot because Auga's slot indicators required it.
        // A copy of the hotbar slot loses its ItemTooltip: no refusal may be logged, nothing may throw afterwards.
        private static IEnumerator TooltipRemoval()
        {
            Debug.Log("[AugaAutoStart] reports: ItemTooltip removed from a slot");
            var refused = new List<string>();
            Application.LogCallback watch = (message, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception)
                    refused.Add(message);
            };
            var prefab = Hud.instance.m_rootObject.transform.Find("HotKeyBar")?.GetComponent<HotkeyBar>()?.m_elementPrefab;
            if (prefab == null)
            {
                AutoTest.Fail("AUGA_TEST_REPORTS: no hotbar slot prefab");
                yield break;
            }
            GameObject copy = null;
            Application.logMessageReceived += watch;
            Try(() =>
            {
                copy = UnityEngine.Object.Instantiate(prefab, Hud.instance.m_rootObject.transform, false);
                copy.name = "AugaTestSlotCopy";
                var tooltip = copy.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "ItemTooltip");
                Debug.Log($"[AugaAutoStart] slot copy components: {string.Join(", ", copy.GetComponents<Component>().Select(c => c.GetType().Name))}");
                if (tooltip != null) UnityEngine.Object.Destroy(tooltip);
            });
            for (var i = 0; i < 10; i++) yield return null;
            Application.logMessageReceived -= watch;
            Try(() =>
            {
                var left = copy != null && copy.GetComponents<Component>().Any(c => c != null && c.GetType().Name == "ItemTooltip");
                Debug.Log($"[AugaAutoStart] slot copy after removing ItemTooltip: still there {left}, errors {refused.Count}");
                if (left)
                    AutoTest.Fail("AUGA_TEST_REPORTS: Unity refused to remove ItemTooltip from a slot");
                foreach (var message in refused)
                    AutoTest.Fail("AUGA_TEST_REPORTS: after removing ItemTooltip from a slot: " + message);
            });
            Try(() => UnityEngine.Object.Destroy(copy));
            yield return null;
        }

        // [Food] ShowTimeOnHud: each eaten food's icon on the HUD shows its time left as vanilla writes it, minutes and
        // then seconds in the last minute, and nothing shows with the setting off.
        private static IEnumerator FoodTimers()
        {
            Debug.Log("[AugaAutoStart] reports: food timers on the HUD");
            var setting = AugaSetting("Food", "ShowTimeOnHud");
            var hudroot = Hud.instance.m_rootObject.transform;
            if (setting == null)
            {
                AutoTest.Fail("AUGA_TEST_REPORTS: no [Food] ShowTimeOnHud setting");
                yield break;
            }
            var player = Player.m_localPlayer;
            var old = setting.BoxedValue;
            Func<int, TMP_Text> timer = i => hudroot.Find($"FoodPanel{i}/TimeText")?.GetComponent<TMP_Text>();
            Try(() =>
            {
                player.ClearFood();
                foreach (var food in new[] { "CookedMeat", "NeckTailGrilled", "Raspberry" })
                {
                    var prefab = ObjectDB.instance.GetItemPrefab(food);
                    var item = prefab.GetComponent<ItemDrop>().m_itemData.Clone();
                    item.m_dropPrefab = prefab;
                    player.EatFood(item);
                }
            });
            yield return new WaitForSecondsRealtime(1f);
            Try(() =>
            {
                for (var i = 0; i < 3; i++)
                    if (timer(i) != null && timer(i).enabled)
                        AutoTest.Fail($"AUGA_TEST_REPORTS: FoodPanel{i} shows a time '{timer(i).text}' with [Food] ShowTimeOnHud off");
            });
            Shot("35_foodtimers_off");
            yield return null;

            Try(() => setting.BoxedValue = true);
            Try(() => player.m_foods[2].m_time = 30f);
            yield return new WaitForSecondsRealtime(1f);
            Try(() =>
            {
                for (var i = 0; i < 3; i++)
                {
                    var text = timer(i);
                    var food = i < player.m_foods.Count ? player.m_foods[i] : null;
                    Debug.Log($"[AugaAutoStart] food timer {i}: '{(text != null ? text.text : "none")}' shown={(text != null && text.enabled)} for {(food != null ? food.m_item.m_shared.m_name + " " + food.m_time.ToString("0") + " s" : "no food")}");
                    if (text == null || food == null || !text.enabled)
                    {
                        AutoTest.Fail($"AUGA_TEST_REPORTS: FoodPanel{i} shows no time with [Food] ShowTimeOnHud on");
                        continue;
                    }
                    LogRect((RectTransform)text.transform, 0);
                    var seconds = food.m_time / Game.m_foodRate;
                    var expected = seconds < 60f ? Mathf.FloorToInt(seconds) + "s" : Mathf.CeilToInt(seconds / 60f) + "m";
                    if (text.text != expected)
                        AutoTest.Fail($"AUGA_TEST_REPORTS: FoodPanel{i} shows '{text.text}' for {seconds:0} s, not '{expected}'");
                }
            });
            Shot("35b_foodtimers_on");
            yield return null;
            Try(() => setting.BoxedValue = old);
            Try(() => player.ClearFood());
            yield return new WaitForSecondsRealtime(0.5f);
        }

        // A player found the repair button at a crafting station not flashing while something needs repairing. A forge is
        // put down, a worn bronze sword (a forge repairs it) goes into the inventory, and the station's screen opens.
        private static IEnumerator RepairButton()
        {
            Debug.Log("[AugaAutoStart] reports: repair button");
            var player = Player.m_localPlayer;
            var inventory = player.GetInventory();
            CraftingStation station = null;
            ItemDrop.ItemData sword = null;
            Try(() =>
            {
                // the test world's creatures would smash the forge and close its screen
                foreach (var creature in Character.GetAllCharacters().Where(c => !c.IsPlayer() && Vector3.Distance(c.transform.position, player.transform.position) < 60f).ToList())
                    ZNetScene.instance.Destroy(creature.gameObject);
                var forge = UnityEngine.Object.Instantiate(ZNetScene.instance.GetPrefab("forge"), player.transform.position + player.transform.forward * 3f, Quaternion.LookRotation(-player.transform.forward));
                station = forge.GetComponent<CraftingStation>();
                station.m_useDistance = 10f;
                // in the open, unbuilt: a station needs a roof to repair, and a piece with no support breaks
                station.m_craftRequireRoof = false;
                station.m_craftRequireFire = false;
                var wear = forge.GetComponent<WearNTear>();
                if (wear != null) wear.m_noSupportWear = false;
                sword = inventory.AddItem("SwordBronze", 1, 1, 0, 0L, "", false);
                sword.m_durability = sword.GetMaxDurability() * 0.4f;
            });
            if (station == null || sword == null)
            {
                AutoTest.Fail("AUGA_TEST_REPORTS: no forge or bronze sword for the repair button check");
                yield break;
            }
            yield return new WaitForSecondsRealtime(1f);
            Try(() => { player.SetCraftingStation(station); InventoryGui.instance.Show(null, 3); });
            yield return new WaitForSecondsRealtime(2f);

            var gui = InventoryGui.instance;
            var button = gui.m_repairButton;
            var glow = gui.m_repairButtonGlow;
            if (player.GetCurrentCraftingStation() != station)
                AutoTest.Fail($"AUGA_TEST_REPORTS: the forge's screen closed (forge {(station != null ? Vector3.Distance(station.transform.position, player.transform.position).ToString("0.0") + " m away" : "gone")})");
            Try(() =>
            {
                Debug.Log($"[AugaAutoStart] repair button {PathOf(button.transform)} shown={button.gameObject.activeInHierarchy} interactable={button.interactable}; glow shown={glow.gameObject.activeInHierarchy} sprite={(glow.sprite != null ? glow.sprite.name : "none")} color={glow.color}");
                LogRect((RectTransform)button.transform, 0);
                LogRect(glow.rectTransform, 1);
            });
            // vanilla fades the glow in and out while something can be repaired; it has to go through dim and bright
            var alphas = new List<float>();
            for (var i = 0; i < 50; i++)
            {
                Try(() => alphas.Add(glow.gameObject.activeInHierarchy && glow.enabled ? glow.color.a * glow.canvasRenderer.GetInheritedAlpha() : 0f));
                yield return new WaitForSecondsRealtime(0.03f);
            }
            Debug.Log($"[AugaAutoStart] repair glow alpha over 1.5 s: {string.Join(" ", alphas.Select(a => a.ToString("0.00")))}");
            if (alphas.Count == 0 || alphas.Max() < 0.8f || alphas.Min() > 0.2f)
                AutoTest.Fail($"AUGA_TEST_REPORTS: the repair glow does not flash with a worn sword at the forge (alpha {(alphas.Count > 0 ? alphas.Min().ToString("0.00") + " to " + alphas.Max().ToString("0.00") : "unread")})");
            if (glow.sprite == null || glow.sprite.name != "AugaRepairHalo")
                AutoTest.Fail($"AUGA_TEST_REPORTS: the repair glow shows {(glow.sprite != null ? glow.sprite.name : "no sprite")}, not Auga's halo");
            for (var i = 0; i < 60 && glow.color.a < 0.95f; i++)
                yield return null;
            Shot("36_repair");
            yield return null;
            Try(() => gui.m_repairButton.onClick.Invoke());
            yield return new WaitForSecondsRealtime(1f);
            Try(() => Debug.Log($"[AugaAutoStart] after repairing: sword {sword.m_durability:0}/{sword.GetMaxDurability():0}, button interactable={button.interactable}, glow shown={glow.gameObject.activeInHierarchy}"));
            if (glow.gameObject.activeInHierarchy)
                AutoTest.Fail("AUGA_TEST_REPORTS: the repair glow still shows with nothing left to repair");
            Shot("36b_repaired");
            yield return null;

            Try(() => gui.Hide());
            Try(() => player.SetCraftingStation(null));
            Try(() => inventory.RemoveItem(sword));
            Try(() => { if (station != null) ZNetScene.instance.Destroy(station.gameObject); });
            yield return new WaitForSecondsRealtime(1f);
        }
    }
}
