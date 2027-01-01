using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AugaUnity;
using GUIFramework;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ItemType = ItemDrop.ItemData.ItemType;
using Object = UnityEngine.Object;
using SharedData = ItemDrop.ItemData.SharedData;

namespace Auga
{
    /// <summary>
    /// The row with the search field and the filter buttons above the recipes, on the Craft and Upgrade tabs. A search matches
    /// the item's name, its ingredients and its kind; items matched by name come first. The buttons narrow the list
    /// to what the player has the materials for, or to one kind of item; only the kinds in the list get a button.
    /// </summary>
    /// <remarks>
    /// Vanilla builds the whole list and the entries that do not match are then taken out of it, after other mods'
    /// postfixes: some add their own recipes there. Tabs other mods add fill the list themselves, so the search is
    /// hidden on them.
    /// </remarks>
    public class CraftingFilter : MonoBehaviour
    {
        private class Category
        {
            public string Name;
            public Func<SharedData, bool> Matches;
            /// <summary>The file in Assets\FilterIcons.</summary>
            public string Icon;
            /// <summary>The colour of vanilla's mark on such food.</summary>
            public Func<InventoryGrid, Color> FoodColor;
            public FilterButton Button;
        }

        private class FilterButton
        {
            public GameObject Root;
            public Image Background;
            public Image Icon;
            public Color IconColor;

            public void SetSelected(bool selected)
            {
                Background.color = selected ? AugaPanelRestyler.SelectionBlue : AugaPanelRestyler.Brown7;
                Icon.color = AugaPanelRestyler.WithAlpha(IconColor, selected ? 1f : 0.65f);
            }
        }

        // The row runs over both columns of the panel, in the band between the tabs and the line above the ingredients.
        // The recipe list starts level with that line while the row shows.
        private const float ListDrop = 35f;
        private const float LabelTop = -20f;
        private const float LabelWidth = 190f;
        private const float LabelHeight = 20f;
        private const float RowTop = -44f;
        private const float RowHeight = 30f;
        private const float FiltersLeft = 204f;
        private const float RightMargin = 16f;
        private const float ButtonGap = 4f;
        private const float LabelFontSize = 15f;
        private const float FieldTextInset = 20f;
        private const float FieldFontSize = 15f;
        private const float ClearButtonWidth = 18f;
        private const float SearchDelay = 0.15f;
        private const KeyCode FocusKey = KeyCode.F;   // the key vanilla's build menu has for its search field

        private static readonly Regex RichText = new Regex("<[^<>]+>");
        private static readonly Dictionary<string, Sprite> Icons = new Dictionary<string, Sprite>();
        private static CraftingFilter _instance;

        private readonly List<Category> _categories = new List<Category>
        {
            new Category { Name = "$crafting_filter_weapons", Icon = "weapons", Matches = IsWeapon },
            new Category { Name = "$crafting_filter_shields", Icon = "shields", Matches = s => s.m_itemType == ItemType.Shield },
            new Category { Name = "$item_armor", Icon = "armor", Matches = s => s.m_itemType is ItemType.Helmet or ItemType.Chest or ItemType.Legs or ItemType.Hands or ItemType.Shoulder },
            new Category { Name = "$crafting_filter_accessories", Icon = "accessories", Matches = s => s.m_itemType is ItemType.Utility or ItemType.Trinket },
            new Category { Name = "$itemtype_ammo", Icon = "ammo", Matches = s => s.m_itemType is ItemType.Ammo or ItemType.AmmoNonEquipable },
            new Category { Name = "$crafting_filter_tools", Icon = "tools", Matches = IsTool },
            new Category { Name = "$item_food_health", Icon = "food_health", FoodColor = g => g.m_foodHealthColor, Matches = s => IsFood(s) && !IsEitrFood(s) && s.m_food >= s.m_foodStamina / 2f },
            new Category { Name = "$item_food_stamina", Icon = "food_stamina", FoodColor = g => g.m_foodStaminaColor, Matches = s => IsFood(s) && !IsEitrFood(s) && s.m_foodStamina >= s.m_food / 2f },
            new Category { Name = "$item_food_eitr", Icon = "food_eitr", FoodColor = g => g.m_foodEitrColor, Matches = IsEitrFood },
            new Category { Name = "$radial_consumables", Icon = "consumables", Matches = s => s.m_itemType == ItemType.Consumable && !IsFood(s) },
        };

        private InventoryGui _gui;
        private AugaCraftingPanel _panel;
        private RectTransform _header;
        private GridLayoutGroup _buttonGrid;
        private GuiInputField _field;
        private TMP_Text _searchLabel;
        private GameObject _clearButton;
        private GameObject _noMatches;
        private FilterButton _haveMaterialsButton;

        private RectTransform _list;
        /// <summary>The list, its scrollbar and the line beside it, with the placement the prefab gives them.</summary>
        private readonly List<(RectTransform Rect, Vector2 Position, Vector2 Size)> _column = new List<(RectTransform, Vector2, Vector2)>();

        private Category _category;
        private bool _haveMaterials;
        private bool _filterChanged;
        private float _searchAt = -1f;
        private int _lastTypingFrame = -10;

        private static bool IsTool(SharedData s) => s.m_itemType is ItemType.Tool or ItemType.Torch || s.m_skillType == Skills.SkillType.Pickaxes;
        private static bool IsWeapon(SharedData s) => !IsTool(s) && s.m_itemType is ItemType.OneHandedWeapon or ItemType.TwoHandedWeapon or ItemType.TwoHandedWeaponLeft or ItemType.Bow or ItemType.Attach_Atgeir;
        private static bool IsFood(SharedData s) => s.m_itemType == ItemType.Consumable && (s.m_food > 0f || s.m_foodStamina > 0f || s.m_foodEitr > 0f);
        // the rule behind the colour of vanilla's food mark (InventoryGrid.UpdateGui); food it draws white, with as much
        // health as stamina, is in both of those categories
        private static bool IsEitrFood(SharedData s) => IsFood(s) && s.m_foodEitr / 2f > s.m_food && s.m_foodEitr / 2f > s.m_foodStamina;

        // ------------------------------------------------------------------ building

        /// <summary>Adds the search to a new inventory screen, once its crafting panel is wired up.</summary>
        public static void Setup(InventoryGui gui, AugaCraftingPanel panel)
        {
            var list = panel.RecipeList != null ? panel.RecipeList.parent as RectTransform : null;
            var fieldTemplate = Auga.Assets.TextInput != null ? Auga.Assets.TextInput.transform.Find("panel/TextField") : null;
            if (list == null || fieldTemplate == null || panel.RecipeListScrollbar == null)
            {
                Debug.LogWarning("[Auga] The crafting search was not added: the recipe list or the text field prefab is missing.");
                return;
            }
            _instance = panel.gameObject.AddComponent<CraftingFilter>();
            _instance.Build(gui, panel, list, fieldTemplate.gameObject);
        }

        private void Build(InventoryGui gui, AugaCraftingPanel panel, RectTransform list, GameObject fieldTemplate)
        {
            _gui = gui;
            _panel = panel;
            _list = list;
            foreach (var rect in new[] { list, panel.RecipeListScrollbar.transform as RectTransform, list.parent.Find("VerticalDivider") as RectTransform })
            {
                if (rect != null)
                    _column.Add((rect, rect.anchoredPosition, rect.sizeDelta));
            }

            // inactive while it is built: the input field makes its caret next to its text when it is enabled
            _header = NewRect("AugaCraftingFilter", list.parent);
            _header.gameObject.SetActive(false);
            _header.SetSiblingIndex(list.GetSiblingIndex() + 1);
            AugaPanelRestyler.Stretch(_header);

            var left = list.anchoredPosition.x;
            // OnEnable writes it; Localization would put a token back without the key
            _searchLabel = NewLabel("SearchLabel", "", left);
            BuildField(fieldTemplate, left, list.sizeDelta.x);
            NewLabel("FilterLabel", "$crafting_filter", FiltersLeft);
            BuildButtons();

            _noMatches = CopyRecipeText("NoMatches", list, "$crafting_nomatches").gameObject;
            var noMatches = (RectTransform)_noMatches.transform;
            noMatches.anchorMin = new Vector2(0f, 1f);
            noMatches.anchorMax = Vector2.one;
            noMatches.pivot = new Vector2(0.5f, 1f);
            noMatches.anchoredPosition = Vector2.zero;
            noMatches.sizeDelta = new Vector2(0f, 32f);
            _noMatches.SetActive(false);

            Layout();
        }

        private static void PlaceTopLeft(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private TMP_Text NewLabel(string objectName, string content, float left)
        {
            var label = CopyRecipeText(objectName, _header, content);
            label.fontSize = LabelFontSize;
            label.fontStyle = FontStyles.UpperCase;
            label.color = AugaPanelRestyler.Brown1;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            PlaceTopLeft(label.rectTransform, left, LabelTop, LabelWidth, LabelHeight);
            return label;
        }

        private void BuildField(GameObject template, float left, float width)
        {
            var go = Object.Instantiate(template, _header, false);
            go.name = "SearchField";
            PlaceTopLeft((RectTransform)go.transform, left, RowTop, width, RowHeight);

            // the frame's pointed ends are drawn in proportion to the height, which is less than the prefab's
            var frame = go.GetComponent<Image>();
            if (frame != null && frame.sprite != null)
                frame.pixelsPerUnitMultiplier = frame.sprite.rect.height * 100f / (RowHeight * frame.sprite.pixelsPerUnit);

            _field = go.GetComponent<GuiInputField>();
            // re-focuses its field every frame
            var submit = go.GetComponent<GuiInputFieldSubmit>();
            if (submit != null)
                Object.DestroyImmediate(submit);

            // the prefab's text runs over the frame's ends when it is longer than the field
            var viewport = NewRect("Viewport", go.transform);
            viewport.gameObject.AddComponent<RectMask2D>();
            AugaPanelRestyler.Stretch(viewport);
            viewport.offsetMin = new Vector2(FieldTextInset, 0f);
            viewport.offsetMax = new Vector2(-FieldTextInset - ClearButtonWidth, 0f);
            foreach (var text in new[] { _field.placeholder as TMP_Text, _field.textComponent })
            {
                if (text == null)
                    continue;
                text.rectTransform.SetParent(viewport, false);
                AugaPanelRestyler.Stretch(text.rectTransform);
                text.fontSize = FieldFontSize;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.alignment = TextAlignmentOptions.MidlineLeft;
            }
            if (_field.placeholder is TMP_Text placeholder)
                placeholder.text = "$crafting_search_hint";
            _field.textViewport = viewport;
            _field.lineType = TMP_InputField.LineType.SingleLine;
            _field.restoreOriginalTextOnEscape = false;
            _field.resetOnDeActivation = true;   // otherwise the caret stays after the field lets go of the keyboard
            _field.onFocusSelectAll = true;
            _field.navigation = new Navigation { mode = Navigation.Mode.None };
            _field.VirtualKeyboardTitle = "$crafting_search";
            _field.VirtualKeyboardOnActivate = true;
            _field.onValueChanged = new TMP_InputField.OnChangeEvent();
            _field.onValueChanged.AddListener(text =>
            {
                _clearButton.SetActive(text.Length > 0);
                _searchAt = Time.unscaledTime + SearchDelay;
            });

            var clear = CopyRecipeText("Clear", go.transform, "\u00d7");
            clear.fontSize = 20f;
            clear.raycastTarget = true;
            var clearRect = clear.rectTransform;
            clearRect.anchorMin = new Vector2(1f, 0f);
            clearRect.anchorMax = Vector2.one;
            clearRect.pivot = new Vector2(1f, 0.5f);
            clearRect.anchoredPosition = new Vector2(-FieldTextInset, 0f);
            clearRect.sizeDelta = new Vector2(ClearButtonWidth, 0f);
            var button = AddButton(clear.gameObject, clear, () => _field.text = "");
            button.transition = Selectable.Transition.None;
            _clearButton = clear.gameObject;
            _clearButton.SetActive(false);
        }

        private void BuildButtons()
        {
            var grid = NewRect("Filters", _header);
            grid.anchorMin = new Vector2(0f, 1f);
            grid.anchorMax = Vector2.one;
            grid.offsetMin = new Vector2(FiltersLeft, RowTop - RowHeight);
            grid.offsetMax = new Vector2(-RightMargin, RowTop);
            _buttonGrid = grid.gameObject.AddComponent<GridLayoutGroup>();
            _buttonGrid.spacing = new Vector2(ButtonGap, ButtonGap);
            _buttonGrid.childAlignment = TextAnchor.MiddleLeft;
            _buttonGrid.constraint = GridLayoutGroup.Constraint.FixedRowCount;
            _buttonGrid.constraintCount = 1;

            _haveMaterialsButton = NewFilterButton("$crafting_filter_havematerials", "havematerials", AugaPanelRestyler.Brown1, () => SetFilter(_category, !_haveMaterials));

            // everything the others leave out: materials, moulds, mead bases, trophies
            _categories.Add(new Category { Name = "$hud_misc", Icon = "misc", Matches = s => !_categories.Any(c => c.Name != "$hud_misc" && c.Matches(s)) });
            foreach (var category in _categories)
                category.Button = NewFilterButton(category.Name, category.Icon, category.FoodColor?.Invoke(_gui.m_playerGrid) ?? AugaPanelRestyler.Brown1, () => SetFilter(_category == category ? null : category, _haveMaterials));
        }

        private FilterButton NewFilterButton(string tooltip, string iconName, Color iconColor, Action onClick)
        {
            var root = NewRect(tooltip.TrimStart('$'), _buttonGrid.transform).gameObject;
            var background = root.AddComponent<Image>();
            background.sprite = Auga.Assets.ItemBackgroundSprite;
            background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = 5f;   // its corners were drawn for the 64 px inventory slots
            var icon = NewRect("Icon", root.transform).gameObject.AddComponent<Image>();
            AugaPanelRestyler.Stretch(icon.rectTransform);
            icon.rectTransform.offsetMin = new Vector2(4f, 4f);
            icon.rectTransform.offsetMax = new Vector2(-4f, -4f);
            if (!Icons.TryGetValue(iconName, out var sprite))
                Icons[iconName] = sprite = Auga.LoadSprite($"filter_{iconName}.png");
            icon.sprite = sprite;
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            AddButton(root, background, onClick);
            var hover = root.AddComponent<UITooltip>();
            hover.m_tooltipPrefab = Auga.Assets.SimpleTooltip;
            hover.m_text = tooltip;
            return new FilterButton { Root = root, Background = background, Icon = icon, IconColor = iconColor };
        }

        // No navigation: a gamepad's stick and pad move through the recipe list, not between these.
        private Button AddButton(GameObject go, Graphic graphic, Action onClick)
        {
            var button = go.AddComponent<Button>();
            button.targetGraphic = graphic;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => onClick());
            SetupHelper.CopyButtonSfx(_panel.TabController.TabButtons.FirstOrDefault(), button);
            return button;
        }

        /// <summary>A copy of a recipe entry's name, for its font and material.</summary>
        private TMP_Text CopyRecipeText(string objectName, Transform parent, string content)
        {
            var text = Object.Instantiate(_panel.RecipeItemPrefab.transform.Find("name").GetComponent<TMP_Text>(), parent, false);
            text.name = objectName;
            text.text = content;
            text.color = AugaPanelRestyler.Brown3;
            text.alignment = TextAlignmentOptions.Center;
            return text;
        }

        private static RectTransform NewRect(string objectName, Transform parent)
        {
            var rect = (RectTransform)new GameObject(objectName, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            return rect;
        }

        // ------------------------------------------------------------------ filtering

        /// <summary>Shows or hides the search when its setting changes.</summary>
        public static void ApplySetting()
        {
            if (_instance == null)
                return;
            _instance.Clear();
            _instance.Refresh();
        }

        private bool Available => ValConfig.CraftingSearchShow.Value && _panel.TabController.SelectedIndex <= 1;

        private void SetFilter(Category category, bool haveMaterials)
        {
            _category = category;
            _haveMaterials = haveMaterials;
            Refresh();
        }

        private void Clear()
        {
            _category = null;
            _haveMaterials = false;
            _searchAt = -1f;
            _field.SetTextWithoutNotify("");
            _clearButton.SetActive(false);
        }

        private void Refresh()
        {
            _searchAt = -1f;
            if (Player.m_localPlayer == null || !InventoryGui.IsVisible())
                return;
            _filterChanged = true;
            _gui.UpdateCraftingPanel(focusView: true);
            _filterChanged = false;
        }

        private void FilterList()
        {
            var recipes = _gui.m_availableRecipes;
            var present = _categories.Where(c => recipes.Any(r => c.Matches(r.Recipe.m_item.m_itemData.m_shared))).ToList();
            // the Upgrade tab or another station may have none of the chosen kind, and then no button to turn it off
            if (!present.Contains(_category))
                _category = null;
            foreach (var category in _categories)
            {
                category.Button.Root.SetActive(present.Count > 1 && present.Contains(category));
                category.Button.SetSelected(category == _category);
            }
            _haveMaterialsButton.SetSelected(_haveMaterials);
            Layout();

            _noMatches.SetActive(false);
            if (!Available)
                return;

            var words = Fold(_field.text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var byName = new List<InventoryGui.RecipeDataPair>();
            var byDetails = new List<InventoryGui.RecipeDataPair>();
            foreach (var recipe in recipes)
            {
                var name = words.Length > 0 ? Fold(recipe.InterfaceElement.transform.Find("name").GetComponent<TMP_Text>().text) : "";
                if (!PassesButtons(recipe))
                    Object.Destroy(recipe.InterfaceElement);
                else if (words.All(name.Contains))
                    byName.Add(recipe);
                else if (words.All((name + "\n" + Details(recipe.Recipe)).Contains))
                    byDetails.Add(recipe);
                else
                    Object.Destroy(recipe.InterfaceElement);
            }
            recipes.Clear();
            recipes.AddRange(byName);
            recipes.AddRange(byDetails);

            for (var i = 0; i < recipes.Count; i++)
                ((RectTransform)recipes[i].InterfaceElement.transform).anchoredPosition = new Vector2(0f, -i * _gui.m_recipeListSpace);
            _gui.m_recipeListRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(_gui.m_recipeListBaseSize, recipes.Count * _gui.m_recipeListSpace));
            _noMatches.SetActive(recipes.Count == 0 && (_category != null || _haveMaterials || _field.text.Length > 0));
        }

        private bool PassesButtons(InventoryGui.RecipeDataPair recipe)
        {
            if (_category != null && !_category.Matches(recipe.Recipe.m_item.m_itemData.m_shared))
                return false;
            // When a craft uses up the materials the selected recipe stays in the list. Without it the next recipe would
            // be selected, and a second click on Craft would make something else.
            return !_haveMaterials || recipe.CanCraft || !_filterChanged && recipe.Recipe == _gui.m_selectedRecipe.Recipe;
        }

        /// <summary>What a search finds an item by besides its name: its kinds and its ingredients.</summary>
        private string Details(Recipe recipe)
        {
            var shared = recipe.m_item.m_itemData.m_shared;
            var tokens = _categories.Where(c => c.Matches(shared)).Select(c => c.Name)
                .Concat(recipe.m_resources.Where(r => r.m_resItem != null).Select(r => r.m_resItem.m_itemData.m_shared.m_name));
            return Fold(string.Join("\n", tokens.Select(Localization.instance.Localize)));
        }

        /// <summary>Lower case without accents or rich text tags, so "jotun" finds "Jötunn".</summary>
        private static string Fold(string text)
        {
            var folded = new StringBuilder(text.Length);
            foreach (var c in RichText.Replace(text, "").Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    folded.Append(char.ToLowerInvariant(c));
            }
            return folded.ToString();
        }

        /// <summary>Makes room for the row, and shrinks the buttons when a station has more kinds than fit at full size.</summary>
        private void Layout()
        {
            _header.gameObject.SetActive(Available);
            var buttons = _buttonGrid.transform.Cast<Transform>().Count(t => t.gameObject.activeSelf);
            var width = ((RectTransform)_buttonGrid.transform).rect.width;
            var size = Mathf.Min(RowHeight, (width + ButtonGap) / Mathf.Max(1, buttons) - ButtonGap);
            _buttonGrid.cellSize = new Vector2(size, size);

            var drop = Available ? ListDrop : 0f;
            foreach (var (rect, position, sizeDelta) in _column)
            {
                rect.anchoredPosition = position + new Vector2(0f, -drop * rect.pivot.y);
                rect.sizeDelta = sizeDelta + new Vector2(0f, -drop);
            }
            _gui.m_recipeListBaseSize = _list.rect.height;
        }

        // ------------------------------------------------------------------ input

        /// <summary>
        /// True while the search field has the keyboard, and for a frame after: the key that leaves the field must not
        /// close the inventory as well, and the field may have let go of it before the inventory looks.
        /// </summary>
        private static bool IsTyping => _instance != null && InventoryGui.IsVisible() && (_instance._field.isFocused || Time.frameCount - _instance._lastTypingFrame <= 1);

        private void OnEnable()
        {
            if (_searchLabel != null)
                _searchLabel.text = Localization.instance.Localize("$crafting_search") + (ZInput.IsGamepadActive() ? "" : $" [{FocusKey}]");
        }

        private void Update()
        {
            if (_field.isFocused)
            {
                _lastTypingFrame = Time.frameCount;
                if (ZInput.GetKeyDown(KeyCode.Escape) || ZInput.GetKeyDown(KeyCode.Return) || ZInput.GetKeyDown(KeyCode.KeypadEnter) || ZInput.GetKeyDown(KeyCode.Tab) || ZInput.GetButtonDown("JoyButtonB"))
                    LeaveField();
            }
            else if (Available && KeysAreFree())
            {
                // 3 is the crafting panel, where vanilla moves through the recipes with the pad's up and down
                var gamepad = _gui.m_activeGroup == 3;
                if (ZInput.GetKeyDown(FocusKey) || gamepad && ZInput.GetButtonDown("JoyRStick"))
                    _field.ActivateInputField();
                else if (gamepad && ZInput.GetButtonDown("JoyDPadLeft"))
                    StepCategory(-1);
                else if (gamepad && ZInput.GetButtonDown("JoyDPadRight"))
                    StepCategory(1);
            }

            if (_searchAt >= 0f && Time.unscaledTime >= _searchAt)
                Refresh();
        }

        private bool KeysAreFree()
        {
            if (Console.IsVisible() || Menu.IsVisible() || TextInput.IsVisible() || UnifiedPopup.IsVisible() || _gui.m_splitDialog.IsActive || _gui.m_variantDialog.gameObject.activeInHierarchy || Chat.instance != null && Chat.instance.HasFocus())
                return false;
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            var field = selected != null ? selected.GetComponent<TMP_InputField>() : null;
            return field == null || !field.isFocused;
        }

        /// <summary>Moves through no category and the ones that have a button.</summary>
        private void StepCategory(int step)
        {
            var choices = new List<Category> { null };
            choices.AddRange(_categories.Where(c => c.Button.Root.activeSelf));
            var index = choices.IndexOf(_category) + step;
            SetFilter(choices[(index + choices.Count) % choices.Count], _haveMaterials);
        }

        private void LeaveField()
        {
            _field.DeactivateInputField();
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == _field.gameObject)
                EventSystem.current.SetSelectedGameObject(null);
        }

        // ------------------------------------------------------------------ patches

        [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.UpdateRecipeList))]
        public static class InventoryGui_UpdateRecipeList_Patch
        {
            [HarmonyPriority(Priority.Last)]
            public static void Postfix()
            {
                if (_instance != null)
                    _instance.FilterList();
            }
        }

        [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Show))]
        public static class InventoryGui_Show_Patch
        {
            public static void Prefix()
            {
                if (_instance != null)
                    _instance.Clear();
            }
        }

        [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Hide))]
        public static class InventoryGui_Hide_Patch
        {
            public static void Postfix()
            {
                if (_instance != null && _instance._field.isFocused)
                    _instance.LeaveField();
            }
        }

        // What vanilla and other mods ask before they act on a key: with it, typing "e" does not close the inventory
        // and the letters do not walk the character about.
        [HarmonyPatch(typeof(Chat), nameof(Chat.HasFocus))]
        public static class Chat_HasFocus_Patch
        {
            public static void Postfix(ref bool __result) => __result = __result || IsTyping;
        }
    }
}
