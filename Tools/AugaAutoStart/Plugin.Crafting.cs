using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using GUIFramework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using ValheimAutoTest;
using Debug = UnityEngine.Debug;

namespace AugaAutoStart
{
    // AUGA_TEST_CRAFTING: the search field and filter buttons above the recipes, at a workbench and a cauldron, with
    // the keyboard and a gamepad.
    public partial class Plugin
    {
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        private static void Check(bool ok, string what)
        {
            Debug.Log($"[AugaAutoStart] crafting: {(ok ? "ok" : "FAILED")}: {what}");
            if (!ok)
                AutoTest.Fail("AUGA_TEST_CRAFTING: " + what);
        }

        private static Transform CraftingHeader() => InventoryGui.instance.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "AugaCraftingFilter");
        private static List<string> RecipeNames() => InventoryGui.instance.m_availableRecipes.Select(r => r.InterfaceElement.transform.Find("name").GetComponent<TMP_Text>().text).ToList();
        private static List<string> FilterButtons() => CraftingHeader().Find("Filters").Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => t.name).ToList();

        private static void ClickFilter(string name) => CraftingHeader().Find("Filters/" + name).GetComponent<Button>().onClick.Invoke();

        private static IEnumerator Search(string text)
        {
            CraftingHeader().GetComponentInChildren<GuiInputField>(true).text = text;
            yield return new WaitForSecondsRealtime(0.5f);
            Debug.Log($"[AugaAutoStart] crafting: search '{text}' lists {RecipeNames().Count}: {string.Join(", ", RecipeNames().Take(40))}");
        }

        // the game reads the Input System's keyboard; the text field reads the window's messages
        private static IEnumerator PressKey(Key key, char character)
        {
            var window = Process.GetCurrentProcess().MainWindowHandle;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(key));
            if (character != '\0')
                PostMessage(window, 0x100, (IntPtr)char.ToUpperInvariant(character), (IntPtr)1);
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            if (character != '\0')
                PostMessage(window, 0x101, (IntPtr)char.ToUpperInvariant(character), (IntPtr)unchecked((int)0xC0000001));
            yield return new WaitForSecondsRealtime(0.3f);
        }

        private static IEnumerator PressPad(Gamepad pad, GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return new WaitForSecondsRealtime(0.3f);
        }

        private static void CheckFilterRow(RectTransform filters)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(filters);
            var row = ScreenRect(filters);
            Check(filters.Cast<Transform>().All(b => b.Find("Icon").GetComponent<Image>().sprite?.name.StartsWith("filter_") == true), "every filter has its glyph");
            var buttons = filters.Cast<RectTransform>().Where(b => b.gameObject.activeSelf).Select(ScreenRect).ToList();
            Check(buttons.All(b => b.xMin >= row.xMin - 0.5f && b.xMax <= row.xMax + 0.5f && Mathf.Abs(b.center.y - row.center.y) < 1f), $"{buttons.Count} filters of {buttons[0].width:F1} px fit in one row");
        }

        private static CraftingStation PlaceStation(string prefab)
        {
            var player = Player.m_localPlayer;
            var piece = UnityEngine.Object.Instantiate(ZNetScene.instance.GetPrefab(prefab), player.transform.position + player.transform.forward * 3f, Quaternion.identity);
            var station = piece.GetComponent<CraftingStation>();
            station.m_useDistance = 10f;
            station.m_craftRequireRoof = false;
            station.m_craftRequireFire = false;
            var wear = piece.GetComponent<WearNTear>();
            if (wear != null) wear.m_noSupportWear = false;
            return station;
        }

        private static IEnumerator Crafting()
        {
            var setting = Environment.GetEnvironmentVariable("AUGA_TEST_CRAFTING");
            if (setting != "1" && setting != "only") yield break;
            var player = Player.m_localPlayer;
            var gui = InventoryGui.instance;
            var inventory = player.GetInventory();
            var known = new HashSet<string>(player.m_knownRecipes);
            var bench = PlaceStation("piece_workbench");
            CraftingStation cauldron = null;
            var given = new List<ItemDrop.ItemData>();
            player.SetGodMode(true);
            foreach (var recipe in ObjectDB.instance.m_recipes.Where(r => r.m_item != null))
                player.m_knownRecipes.Add(recipe.m_item.m_itemData.m_shared.m_name);
            inventory.RemoveItem("$item_wood", inventory.CountItems("$item_wood"));
            foreach (var (item, amount) in new[] { ("Wood", 11), ("Flint", 10), ("KnifeFlint", 1), ("ShieldWood", 1), ("ArmorLeatherChest", 1) })
                given.Add(inventory.AddItem(item, amount, 1, 0, 0L, "", false));
            yield return new WaitForSecondsRealtime(1f);

            player.SetCraftingStation(bench);
            gui.Show(null, 3);
            yield return new WaitForSecondsRealtime(2f);
            var header = CraftingHeader();
            if (header == null)
            {
                Check(false, "there is no AugaCraftingFilter in the inventory screen");
                yield break;
            }
            var field = header.GetComponentInChildren<GuiInputField>(true);
            var list = (RectTransform)gui.m_recipeListRoot.parent;
            var filters = (RectTransform)header.Find("Filters");
            foreach (var part in new[] { "SearchLabel", "FilterLabel", "SearchField", "Filters" })
                LogRect((RectTransform)header.Find(part), 0);
            LogRect(list, 0);
            var all = RecipeNames();
            Debug.Log($"[AugaAutoStart] crafting: {all.Count} recipes at the workbench, buttons: {string.Join(", ", FilterButtons())}");
            Check(header.gameObject.activeInHierarchy && all.Count > 20, $"the search shows above {all.Count} recipes");
            Check(ScreenRect(filters).yMin >= ScreenRect(list).yMax && ScreenRect((RectTransform)field.transform).yMin >= ScreenRect(list).yMax, "the search and the filters are above the list");
            Check(ScreenRect(filters).xMin > ScreenRect((RectTransform)field.transform).xMax, "the filters are to the right of the search");
            Check(header.Find("SearchLabel").GetComponent<TMP_Text>().text == "Search [F]" && header.Find("FilterLabel").GetComponent<TMP_Text>().text == "Filter" && ((TMP_Text)field.placeholder).text == "Item or material", $"both sections are labelled ('{header.Find("SearchLabel").GetComponent<TMP_Text>().text}', '{header.Find("FilterLabel").GetComponent<TMP_Text>().text}', '{((TMP_Text)field.placeholder).text}')");
            CheckFilterRow(filters);
            yield return Search("arrow");
            var names = RecipeNames();
            Check(names.Count > 0 && names.Count < all.Count, $"'arrow' leaves {names.Count} of {all.Count}");
            Check(names.Count > 0 && names[0].ToLower().Contains("arrow"), "an item with the word in its name comes first");
            Check(gui.m_availableRecipes.Select((r, i) => Mathf.Approximately(((RectTransform)r.InterfaceElement.transform).anchoredPosition.y, -i * gui.m_recipeListSpace)).All(x => x), "the entries are packed together");
            Check(gui.m_recipeListRoot.childCount == names.Count, $"{gui.m_recipeListRoot.childCount} entries are drawn for {names.Count} recipes");
            Check(names.Count > 0 && gui.m_selectedRecipe.Recipe == gui.m_availableRecipes[0].Recipe, "the first match is selected");
            Shot("40b_search_arrow");
            yield return null;

            yield return Search("LÉATHER");
            names = RecipeNames();
            var lastNamed = names.FindLastIndex(n => n.ToLower().Contains("leather"));
            Check(lastNamed >= 0 && lastNamed < names.Count - 1 && names.Take(lastNamed + 1).All(n => n.ToLower().Contains("leather")), "'LÉATHER' lists items named leather, then items made of it");
            Shot("40c_search_ingredient");
            yield return null;

            yield return Search("qqzz");
            Check(gui.m_availableRecipes.Count == 0 && gui.m_selectedRecipe.Recipe == null && list.Find("NoMatches").gameObject.activeInHierarchy, "a search without matches says so");
            Shot("40d_search_none");
            yield return null;
            field.transform.Find("Clear").GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.5f);
            Check(RecipeNames().SequenceEqual(all), "clearing the search brings back vanilla's list in its order");
            Shot("40_crafting");
            yield return null;

            foreach (var button in FilterButtons().Where(b => b != "crafting_filter_havematerials"))
            {
                ClickFilter(button);
                yield return null;
                yield return null;
                Debug.Log($"[AugaAutoStart] crafting: {button} lists {RecipeNames().Count}: {string.Join(", ", RecipeNames().Take(40))}");
                Check(RecipeNames().Count > 0 && RecipeNames().Count < all.Count, $"{button} narrows the list to {RecipeNames().Count}");
                if (button == "crafting_filter_weapons")
                {
                    Shot("40e_filter_weapons");
                    yield return null;
                }
                ClickFilter(button);
                yield return null;
            }
            Check(RecipeNames().SequenceEqual(all), "a second click on a filter turns it off");

            // eleven wood and one wooden arrow craft (8 wood): the materials are gone, and the arrows stay selected
            ClickFilter("crafting_filter_havematerials");
            yield return null;
            yield return null;
            Check(gui.m_availableRecipes.Count > 0 && gui.m_availableRecipes.All(r => r.CanCraft), $"'have the materials' leaves {gui.m_availableRecipes.Count} recipes, all craftable");
            var arrows = gui.m_availableRecipes.FindIndex(r => r.Recipe.m_item.name == "ArrowWood");
            Check(arrows >= 0, "wooden arrows can be crafted");
            if (arrows >= 0)
            {
                gui.SetRecipe(arrows, true);
                yield return null;
                Shot("40f_filter_havematerials");
                yield return null;
                gui.OnCraftPressed();
                yield return new WaitForSecondsRealtime(gui.m_craftDuration + 1f);
                Check(inventory.CountItems("$item_arrow_wood") > 0, "the arrows were crafted");
                Check(gui.m_selectedRecipe.Recipe != null && gui.m_selectedRecipe.Recipe.m_item.name == "ArrowWood" && !gui.m_craftButton.interactable, $"the arrows stay selected with the wood used up (selected {gui.m_selectedRecipe.Recipe?.m_item.name}, {inventory.CountItems("$item_wood")} wood left, craft button on={gui.m_craftButton.interactable})");
            }
            ClickFilter("crafting_filter_havematerials");
            yield return null;

            var armor = header.Find("Filters/item_armor");
            yield return HoverSlot(armor, "the armour filter");
            Shot("40g_tooltip");
            yield return null;

            Debug.Log("[AugaAutoStart] crafting: keyboard");
            yield return PressKey(Key.F, 'f');
            Check(field.isFocused && field.text == "", $"F enters the search field without typing into it (focused={field.isFocused}, text='{field.text}')");
            yield return PressKey(Key.E, 'e');
            Check(InventoryGui.IsVisible() && field.isFocused, "E does not close the inventory while typing");
            Debug.Log($"[AugaAutoStart] crafting: text after E: '{field.text}'");
            Check(Chat.instance.HasFocus() && !player.GetComponent<PlayerController>().TakeInput(), "the character does not take keys while typing");
            yield return PressKey(Key.Escape, '\0');
            Check(InventoryGui.IsVisible() && !field.isFocused, $"Escape leaves the field and not the inventory (visible={InventoryGui.IsVisible()}, focused={field.isFocused})");
            Check(!Chat.instance.HasFocus(), "the keys are free again");
            Shot("40g_left_field");
            yield return null;

            yield return Search("bow");
            yield return PressKey(Key.Escape, '\0');
            yield return new WaitForSecondsRealtime(1f);
            Check(!InventoryGui.IsVisible(), "a second Escape closes the inventory");
            player.SetCraftingStation(bench);
            gui.Show(null, 3);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(field.text == "" && RecipeNames().Count == all.Count, $"the search is empty when the inventory opens again ('{field.text}', {RecipeNames().Count} recipes)");

            field.ActivateInputField();
            yield return new WaitForSecondsRealtime(0.3f);
            Check(field.isFocused, "the field has the keyboard again");
            gui.Hide();
            yield return new WaitForSecondsRealtime(1f);
            Check(!Chat.instance.HasFocus() && player.GetComponent<PlayerController>().TakeInput(), "closing the inventory while typing gives the keys back");
            player.SetCraftingStation(bench);
            gui.Show(null, 3);
            yield return new WaitForSecondsRealtime(1.5f);

            Debug.Log("[AugaAutoStart] crafting: gamepad");
            var pad = InputSystem.AddDevice<Gamepad>();
            yield return PressPad(pad, GamepadButton.DpadDown);
            yield return new WaitForSecondsRealtime(0.5f);
            Debug.Log($"[AugaAutoStart] crafting: gamepad active={ZInput.IsGamepadActive()} group={gui.m_activeGroup}");
            yield return PressPad(pad, GamepadButton.DpadRight);
            Check(RecipeNames().Count > 0 && RecipeNames().Count < all.Count, $"the pad's right picks the first filter ({RecipeNames().Count} recipes)");
            yield return PressPad(pad, GamepadButton.DpadLeft);
            Check(RecipeNames().Count == all.Count, "the pad's left goes back to the whole list");
            yield return PressPad(pad, GamepadButton.RightStick);
            Check(field.isFocused, "the right stick enters the search field");
            yield return PressPad(pad, GamepadButton.East);
            Check(InventoryGui.IsVisible() && !field.isFocused, "B leaves the field and not the inventory");
            InputSystem.RemoveDevice(pad);
            yield return PressKey(Key.LeftShift, '\0');

            Debug.Log("[AugaAutoStart] crafting: upgrade tab");
            ClickFilter("itemtype_ammo");
            var controller = gui.GetComponentsInChildren<MonoBehaviour>(true).First(c => c.GetType().Name == "AugaCraftingPanel");
            var tabs = (Component)controller.GetType().GetField("TabController").GetValue(controller);
            tabs.GetType().GetMethod("SelectTab").Invoke(tabs, new object[] { 1 });
            yield return new WaitForSecondsRealtime(0.5f);
            Debug.Log($"[AugaAutoStart] crafting: upgrades: {string.Join(", ", RecipeNames())}; buttons: {string.Join(", ", FilterButtons())}");
            Check(RecipeNames().Count >= 3, $"a kind the upgrade tab does not have is dropped ({RecipeNames().Count} upgrades)");
            Shot("40h_upgrade");
            yield return null;
            tabs.GetType().GetMethod("SelectTab").Invoke(tabs, new object[] { 0 });
            gui.Hide();
            yield return new WaitForSecondsRealtime(1f);

            ZNetScene.instance.Destroy(bench.gameObject);
            cauldron = PlaceStation("piece_cauldron");
            yield return new WaitForSecondsRealtime(0.5f);
            player.SetCraftingStation(cauldron);
            gui.Show(null, 3);
            yield return new WaitForSecondsRealtime(1.5f);
            Debug.Log($"[AugaAutoStart] crafting: cauldron: {RecipeNames().Count} recipes; buttons: {string.Join(", ", FilterButtons())}");
            foreach (var food in new[] { "item_food_health", "item_food_stamina", "item_food_eitr" })
            {
                if (!FilterButtons().Contains(food)) continue;
                ClickFilter(food);
                yield return null;
                Debug.Log($"[AugaAutoStart] crafting: {food}: {string.Join(", ", RecipeNames())}");
            }
            Shot("40i_cauldron");
            yield return null;

            var show = AugaSetting("Crafting", "ShowSearch");
            show.BoxedValue = false;
            yield return new WaitForSecondsRealtime(0.5f);
            Check(!header.gameObject.activeInHierarchy && Mathf.Approximately(list.rect.height, 687f), $"turned off, the list has the whole column ({list.rect.height})");
            Shot("40j_off");
            yield return null;
            show.BoxedValue = true;
            yield return null;
            gui.Hide();

            player.SetCraftingStation(null);
            yield return new WaitForSecondsRealtime(1f);
            gui.Show(null, 3);
            yield return new WaitForSecondsRealtime(1f);
            foreach (var tab in gui.GetComponentsInChildren<Button>(true).Where(b => b.name.StartsWith("TabButton_Crafting")))
                tab.onClick.Invoke();
            yield return new WaitForSecondsRealtime(1f);
            Debug.Log($"[AugaAutoStart] crafting: by hand: {string.Join(", ", RecipeNames())}; search shown={header.gameObject.activeInHierarchy}");
            Shot("40k_byhand");
            yield return null;

            // the whole recipe book, as with no-cost building: what a search adds to vanilla's rebuild of the list
            var noCost = player.m_noPlacementCost;
            player.m_noPlacementCost = true;
            foreach (var text in new[] { "", "iron" })
            {
                field.SetTextWithoutNotify(text);
                var watch = Stopwatch.StartNew();
                for (var i = 0; i < 5; i++)
                    gui.UpdateCraftingPanel();
                Debug.Log($"[AugaAutoStart] crafting: rebuilding the list of every recipe with search '{text}' takes {watch.Elapsed.TotalMilliseconds / 5:F1} ms and lists {gui.m_availableRecipes.Count}");
                yield return null;
            }
            field.text = "";
            yield return new WaitForSecondsRealtime(0.5f);
            // no vanilla recipe makes a consumable that is not food
            Check(FilterButtons().Count >= filters.childCount - 1, $"every filter shows with the whole recipe book ({FilterButtons().Count})");
            CheckFilterRow(filters);
            Shot("40l_every_filter");
            yield return null;
            player.m_noPlacementCost = noCost;
            gui.Hide();
            foreach (var item in given.Where(i => i != null && inventory.ContainsItem(i)))
                inventory.RemoveItem(item);
            player.m_knownRecipes.IntersectWith(known);
            ZNetScene.instance.Destroy(cauldron.gameObject);
            yield return new WaitForSecondsRealtime(1f);
        }
    }
}
