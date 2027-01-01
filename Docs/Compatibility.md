# Mod compatibility

Where the 1.x port stands against other mods, what still has to be done for EpicLoot, Equipment and Quick Slots
and the rest, and which mods Auga should refuse to load next to. Keep this file current: when a compatibility
patch lands or a mod is tested in game, change its row here in the same commit.

The facts below come from the sources next to this repo (`../Randy_Vapok_ValheimMods` for EpicLoot and EAQS,
`../OtherModders` for third-party mods, decompiled where closed) and from the current Thunderstore packages
(GUIDs read from the plugin DLLs on 2026-10-27). The GitHub issue numbers are on RandyKnapp/Auga.

## How Auga meets other mods

**Load order.** Auga requires Jotunn (a hard `BepInDependency`, for the server config sync) and declares a soft
one on BetterTrader, MultiCraft, Chatter, Sears Catalog, SimpleRecycling and Jewelcrafting, so they load first and `Chainloader.PluginInfos` already lists them in
`Auga.Awake`. Mods that use the Auga API declare a soft dependency on `randyknapp.mods.auga`, which makes them
load after Auga. Since 1.4.1 that dependency also makes them a *dependent*, whose UI Auga restyles at runtime unless
it opts out (below). Auga no longer rewrites other mods while they load: APIManager, which did, is gone, and the API
stub (API 2.0) finds Auga by itself. Stubs from before 2.0 (EpicLoot's, Equipment and Quick Slots', Clans' and
AesirLineage's mirrors up to their current releases) relied on that rewrite and now stay on their stub answers until
those mods copy the 2.0 stub. The old reflection shim (`API.External.cs`) finds Auga on its own; its expensive
`IsLoaded` (issue #155, `AppDomain.GetAssemblies` on every call) survives in Recycle N Reclaim and Better Archery
1.9.8x.

**How other mods detect Auga.** Three ways, and each needs something different from us:

| Detection | Mods | What they need |
| --- | --- | --- |
| `Auga.API.IsLoaded()` through an API stub | EpicLoot, Equipment and Quick Slots, Clans, AesirLineage (stubs from before 2.0, see above); Recycle N Reclaim and Better Archery 1.9.8x (the reflection shim) | public signatures never change, since both the 2.0 stub and the shim match by name and parameter types |
| `Chainloader.PluginInfos.ContainsKey("randyknapp.mods.auga")` | Quick Stack Store, Better Archery, Valheim Admin Tool, Path of Valheiman, Carturs UI HUD, AAA Crafting, TradersExtended | the objects they then `Find` by vanilla name exist under the Auga hierarchy |
| `[BepInIncompatibility("randyknapp.mods.auga")]` | AzuExtendedPlayerInventory, ExtraSlots, MyLittleUI, Almanac | nothing: BepInEx skips *them* when Auga is installed |

Valheim Admin Tool reaches `Auga.AugaPanelRestyler` and `Auga.RestyleOptions` by reflection, not through the
API. Those two names stay public and stable; `API.Panel_Restyle` is the supported entry for new code. It looks up
`API.Panel_Create` and `API.SmallButton_Create` by name alone, so neither may ever get an overload.

**Who Auga changes, and how.** (1.4.1)

- **Dependents**, mods that declare a `BepInDependency` on Auga, get Auga's look automatically
  (`Auga/Modules/Core/AutoRestyle/`): the UI prefabs in the asset bundles they load, the widgets they build with
  Jotunn's GUIManager, and what they add to the inventory, HUD and pause menu. The restyling only changes fonts,
  sprites and colours on their own objects (`AugaPanelRestyler.RestyleInPlace`). A dependent that styles itself
  calls `API.AutoRestyle_Exclude` first in `Awake`. Valheim Admin Tool is excluded by Auga itself, since it styles
  itself by reflection. Players can turn it all off with `[Compatibility] AutoRestyleDependents`.
- **The named exceptions** in `Auga/Compat/` (Chatter, MultiCraft, SimpleRecycling, Jewelcrafting, Sears Catalog,
  Quick Stack Store, WorldHalla) do not depend on Auga. Auga depends on all but the last two instead and patches their
  UI by hand, as before; Quick Stack Store's buttons it only moves into its panels' bars (1.4.3), and WorldHalla's New
  World window it only recolours in place (1.4.5). No other mod that does not depend on Auga gets compat code of this
  kind.
- **Every other mod** is left alone, apart from what the rest of this section lists (vanilla names kept, objects
  adopted onto replacements, other mods' objects already inside a vanilla screen when Auga restyles it). To get
  Auga's look, it calls the API.

**What Auga does to keep other mods' patches working** (most of it from commit `686ad3a`):

- `UiAwakeGuards`: Harmony finalizers on `InventoryGui.Awake`, `Hud.Awake`, `KeyHints.Start`,
  `Minimap.Awake/Start`, `TextsDialog.Awake`, `StoreGui.Awake`, `Menu.Start` and `EnemyHud.Awake` log an exception
  thrown by another mod's patch (always, whatever Auga's logging settings) and swallow it, so Unity does not disable
  the screen. An exception from a postfix on the vanilla `EnemyHud` that Auga's prefix already destroyed is swallowed
  without a log line.
- Auga's `Awake` postfixes run at `Priority.First`, so every other mod's postfix sees the Auga hierarchy.
- Replaced vanilla objects keep vanilla's child names: the status effect template (`Icon`, `Name`, `TimeText`,
  `Cooldown`, `TimeBar`), every compendium `TextsDialog` (`Texts_frame`, `TextArea`, `Closebutton`), the key hint
  entries (vanilla children stay, hidden; a watcher rebuilds the Auga row when another mod writes into them), the
  inventory panels' `weight_icon`, the label `Text` of the container's take-all and place-stacks buttons (Quick Stack
  Store clones take-all for its own buttons, Jewelcrafting for its seal button), the crafting progress label `CraftProgress/Text`, the enemy HUD's stars (the lit
  star is `star (1)` inside a `star` that carries a disabled `Image`) and the mount HUD's `Stamina/stamina_fast`,
  `Stamina/StaminaText` and `Health/HealthText`.
- `SetupHelper.ForeignChildren` / `AdoptChildren` move objects other mods hung on a vanilla root (TargetPortal's
  favourites on the map) to the Auga replacement. `CopyVanillaButtonBits` gives the craft, cancel and tab buttons
  vanilla's `UIGamePad` and `ButtonSfx` for mods that clone them.
- The inventory grid leaves a slot that another mod parented elsewhere (EAQS's `EaqsSlotRoot`) where it is, and
  moves its own slots once rather than every frame.
- Vanilla's `queued` image covers its slot and Auga's is a mark in the corner, so a copy of it that a mod hangs on it
  (Quick Stack Store's favourite border), or a child that fills it, is stretched over the slot.
- The container panel goes below the player panel's resting place, not where the open animation has it that frame:
  EAQS resizes the player panel on the first frame a chest is open, which used to put the chest over the player's
  rows. With no room below, the container stays on screen over the panel's last rows.
- `ComplexTooltip` puts back the parts a mod moved out of the tooltip on hover (EpicLoot's scroll view takes the
  first Topic and Text) and a stat preprocessor that returns `null` hides the line instead of breaking the next
  mod's preprocessor.
- `ComplexTooltip` builds an item's tooltip again when the item's vanilla tooltip text changes while it is shown,
  and shows the lines mods append to that text (as the extra text at the bottom) for every item type, food and
  meads included; only the status effect text a mead's own box already shows is left out of it.
- The hover tooltip scrolls its body itself once it would be taller than the screen (`TooltipScroll`). Its scroll
  view is named `Scroll View`, the name EpicLoot looks for before building its own scroll view into a tooltip, so
  EpicLoot leaves Auga's tooltip alone and does not size or place it. The scroll view is built once into a copy of
  each Auga tooltip prefab (under the inactive `Auga Tooltip Templates` object), and `UITooltip.OnHoverStart` points
  the `UITooltip`'s `m_tooltipPrefab` at that copy, so a mod that reads `m_tooltipPrefab` from a slot gets the copy.
  Each tooltip is still named after the prefab (`InventoryTooltip(Clone)`).
- A creature above level 3 gets Auga's own star row (`level_4` to `level_6`, then `level_X` with a count) only when
  neither Creature Level Control nor StarLevelSystem is installed (`Auga.HasLevelStarMod`): both draw those stars
  themselves, and Auga's would sit on top of theirs.

**What still breaks other mods, by design:**

- Root swaps in an `Awake` prefix (TextViewer, TextInput, DamageText, EnemyHud, Barber, Chat) destroy the vanilla
  root. A mod that edited that prefab before Auga's prefix, or `Find`s under it afterwards, gets nothing.
- `Hud.UpdateStatusEffects`, `UpdateFood`, `UpdateHealth`, `SetHealthBarSize` and `SetStaminaBarSize` are prefixed
  out; Auga draws those itself (`AugaStatusEffects`, the stat bars). A postfix on them runs against empty vanilla
  state. EpicLoot's health bar cap and critical-health effect already stand down for this reason, and
  MinimalStatusEffects' postfix does nothing under Auga.
- Only TextMeshPro: a mod that adds `UnityEngine.UI.Text` under an Auga panel renders with the default font, and a
  mod that reads an Auga label as `Text` gets `null`. `TooltipTextBox_AddLine(GameObject, Text, ...)` still works
  because it writes into the box's TMP text.
- Vanilla's row of round inventory buttons (`root/Info`: compendium, trophies, skills) is destroyed. Mods that clone
  one of those buttons or place theirs next to them (Clans before 1.1.0, Path of Valheim Night's loot filter,
  TalentForge, Praetoris' server guide) find nothing. `API.PlayerPanel_AddLink` is the supported replacement: the
  mod's button goes in the tab row under the player name.

## Status by mod

Tested means the mod ran next to this port with the smoke test or by hand and the result was looked at. Untested
means the compatibility code exists but nobody has run it on 1.x since the port.

| Mod | GUID | How it meets Auga | 1.x status |
| --- | --- | --- | --- |
| EpicLoot | `randyknapp.mods.epicloot` | API mirror, tooltip listener and stat preprocessor, restyles its own panels | tested 2026-11-04; to-do list below |
| Equipment and Quick Slots | `randyknapp.mods.equipmentandquickslots` | API mirror, `AugaPanel` beside the player panel, Auga places its quick slot bar | tested 2026-12-03 (`AUGA_TEST_CHEST`, 3.2.2): its extra rows grow the player panel, also while the inventory is open, up to the most there can be (nine bought rows and five extra), and a chest opens below the panel; tested 2026-12-07 (`AUGA_TEST_REPORTS`, 3.2.2): the quick slot bar shows above the stat bars, also with the eitr bar up; to-do list below |
| AAA Build Menu | `Azumatt.AAABuildMenu` | patches the build menu Auga restyles in place | tested 2026-10-25 |
| TargetPortal | `org.bepinex.plugins.targetportal` | favourites list on the map, cloned key hints | tested 2026-10-25 (`Minimap_Setup`) |
| PlantEasily | `advize.PlantEasily` | HUD text | tested 2026-10-25 |
| Item Favorite Framework | `MidnightsFX.ItemFavoriteFramework` | an `InventoryGrid.UpdateGui` postfix hangs its frames, trash veil, mark icon and wishlist heart on each `InventoryElement`; postfixes on `ItemData.GetTooltip` add its tooltip lines | tested 2026-10-29 (`AUGA_TEST_FAVORITES`): marks draw on Auga's player and container slots; their tooltip lines needed the two `ComplexTooltip` fixes above; a custom mark's icon covers the hotbar number, as in vanilla |
| Clans | `MidnightsFX.Clans` | API mirror from before 2.0 (`Compat/AugaAPI.cs`), to be replaced by the 2.0 stub with an opt-out: registers its Clan and activity tracker buttons with `PlayerPanel_AddLink`; leaves Auga's PvP toggle in the PvP tab | tested 2026-10-30 (`AUGA_TEST_LINKS=Clans_Button`): the Clan button sits in the tab row, shows its tooltip and opens the Clans window above Auga's panels; the tracker button stays hidden with no activity under way (its menu was not opened) |
| Jewelcrafting | `org.bepinex.plugins.jewelcrafting` | `Auga/Compat/Jewelcrafting.cs` transpiles JC's nested patch types (the seal button, a take-all copy, keeps its own `Text` lookup since 1.4.3 and only gets Auga's position); hotkey bar left to JC | untested; a failed lookup sleeps 15 s at startup |
| Chatter | `redseiko.valheim.chatter` | `Auga/Compat/Chatter.cs` swaps `ToggleCell` for Auga toggles | untested |
| Sears Catalog | `redseiko.valheim.searscatalog` | `Auga/Compat/SearsCatalog.cs` nudges `m_pieceListRoot` 3 px | probably obsolete since the build menu moved to `BuildUIV2` (`2dade4d`) |
| MultiCraft | `maximods.valheim.multicraft` | `Auga/Compat/MultiCraft.cs` patches `MultiCraft_UI` and `MultiCraft_Logic` | untested; issues #141, #220 |
| SimpleRecycling | `com.github.abearcodes.valheim.simplerecycling` | `Auga/Compat/SimpleRecycling.cs`, a vanilla workbench tab | untested; the mod is abandoned, Recycle N Reclaim replaced it |
| BetterTrader | `Menthus.bepinex.plugins.BetterTrader` | branch in `Store_Setup.cs` | untested |
| Recycle N Reclaim | `Azumatt.Recycle_N_Reclaim` | old reflection shim (`AugaAPI.dll` merged in): `API.IsLoaded`, vanilla workbench tab, container button; no dependency on Auga, so not restyled | untested; in most play profiles |
| Quick Stack Store | `goldenrevolver.quick_stack_store` | `PluginInfos`; clones the container's take-all button for its buttons (finding the label as `Text`) and each slot's `queued` image for its favourite borders. `Auga/Compat/QuickStackStore.cs` (no dependency) lays its buttons out by name in `LateUpdate`: the container ones in a row after Take All in the container's bottom bar (Simple Recycling's button joins the row), the small ones as squares after the armor value in the player panel's bar; each bar's divider starts after its row | tested 2026-12-03 (`AUGA_TEST_CHEST`, 1.4.16, with and without EAQS 3.2.2): every button appears and sits in its bar, the favoriting button and the borders work, and the rows stay clear of the weight, the armor value and Auga's trash button |
| WorldHalla | `dev.gurebu.worldhalla` | copies the vanilla New World dialog before Auga runs and builds its window on `m_createWorldPanel`, which has to be vanilla's full-screen root, with no `UIGroupHandler` above the window's (Auga's own dialog has one, which disabled every control); adds a generator column to `m_worldListElement`, which has to be a scene object. With its patches in place Auga leaves the vanilla dialog there and `Auga/Compat/Worldhalla.cs` (no dependency) restyles the finished windows in place | tested 2026-12-30 (`AUGA_TEST_STARTGAME`, 1.0.1 with Riverheim 1.3.1): the window is centred, and every control, the generator settings, the preview, its details and Done and Cancel work by click; the generator shows in the world list; not tried with a gamepad |
| AAA Crafting | `Azumatt.AzuAntiArthriticCrafting` | references Auga's GUID; wants the crafting input field | untested; issue #144, Auga 1.3.12 added `GetCraftingControls` for it |
| Better Archery | `ishid4.mods.betterarchery` | old reflection shim (`API.External.cs` copy) and `PluginInfos` | untested; issue #52 (quiver), EAQS has its own compat |
| Smoothbrain Backpacks | `org.bepinex.plugins.backpacks` | opens a fake container under the inventory | untested; issue #136 NRE in `OpenFakeItemsContainer` |
| Adventure Backpacks | `vapok.mods.adventurebackpacks` | 13 `InventoryGui` patches, `KeyHints`, `Hud`, `GuiBar` | untested; a player saw its backpack open over the inventory next to EAQS, as chests did before 1.4.3 |
| TradersExtended | `shudnal.TradersExtended` | references Auga's GUID | untested; issue #210 (cursor stuck) |
| Path of Valheiman | `treextr.pathofvalheiman` | lists Auga as a UI mod and warns; writes `Player.m_inventory.m_height` itself | untested |
| Valheim Admin Tool | `com.icecub.valheimadmintool` | reflection on `AugaPanelRestyler` and `RestyleOptions`; a dependent that Auga excludes from automatic restyling itself | works while those names stay |
| StarLevelSystem | `MidnightsFX.StarLevelSystem` | clones the enemy HUD's `level_2/star` for its star rows, restacks boss bars, transpiles `EnemyHud.UpdateHuds` | its `EnemyHud.Awake` postfix threw on Auga's star and left no enemy health bars (Player.log, 2026-10-29); vanilla star names fixed the same day, built, not yet run in game. Since the 1.4.0 bar restyle (`EnemyHudBars.cs`) SLS's boss bar sizing (`SetBossBarWidth`: the `bar` sizes, `bkg`/`darken` moved into `Background`) breaks the slanted boss bar; SLS is being changed to leave the enemy HUD to Auga and expose an API, see below |
| MinimalStatusEffects | `randyknapp.mods.minimalstatuseffects` | postfix on `Hud.UpdateStatusEffects`, lays out vanilla's entries | inert under Auga: the prefix skips vanilla, Auga's own list is drawn by `AugaStatusEffects` |
| Cheb's Necromancy / Mercenaries | | clone key hint rows | untested; issue #204, the key hint watcher was built for this |
| Groups / Guilds | `org.bepinex.plugins.groups` | chat | untested; issue #226 (chat error) |
| VNEI | `com.maxsch.valheim.vnei` | panel beside the inventory | untested |
| Valheim Plus | `org.bepinex.plugins.valheim_plus` | HUD and inventory options | untested; issue #159 (main menu) |
| MyLittleUI | `shudnal.MyLittleUI` | declares Auga incompatible on its side (still in 1.2.33) | BepInEx skips it; 1.2.33 read against the port without the tag on 2026-10-29, plan below |
| AzuExtendedPlayerInventory, ExtraSlots, Almanac | `Azumatt.AzuExtendedPlayerInventory`, `shudnal.ExtraSlots` | declare Auga incompatible on their side | BepInEx skips them when Auga is installed (issues #223, #228 are moot) |

## Improvements to make

### EpicLoot

1. **Replace the API mirror with the 2.0 stub.** Without it EpicLoot has no Auga support from Auga 1.4.1 on (see
   "Load order" above). Swap `EpicLoot/src/integrations/AugaAPI.cs` and `AugaAPI.Common.cs` for the current `API.cs`
   and `API.Common.cs`, compiled with `API;AUGA_API_INTERNAL`, and call `Auga.API.AutoRestyle_Exclude` with
   EpicLoot's GUID first in `Awake`. That also brings the methods the 1.6.0 mirror lacks: the font asset getters,
   the `*_Restyle` methods, `GetCraftingControls` and the `PlayerPanel_*Link` methods. `EpicLootAuga.FixFonts` only
   restyles legacy `Text`; the TMP labels on the enchanting table, temper panel and tabs can then use the font asset
   getters or `Text_Restyle`.
2. **Run the new tooltip code under Auga.** EpicLoot's item tooltip was rebuilt on 2026-10-24 (gather, edit,
   draw) and has not been seen with Auga's `ComplexTooltip` since. Check with `AUGA_TEST_MAGIC`: rarity
   background, subtitle, set text, the augment choice dialog and the craft success panel (both are Auga results
   panels), long descriptions (issue #225) and the Ancient rarity colour.
3. **Skills tab bonuses.** `AddSkillLevel` writes into Auga's `SkillsPanelSkillController`, which rewrites its
   level text every second (issue #209). Confirm the bonus shows and stays.
4. **Features that go dark under Auga.** `HealthBarSize_Patch` (the bar's growth cap) and `HealthCriticalHud`
   skip when `HasAuga` because Auga draws its own health bar. Either accept that or give Auga's bar a hook
   EpicLoot can call.
5. **Compendium contract.** EpicLoot adds its pages to every `TextsDialog` except the one whose name contains
   "Lore", at index 0 under Auga. From 0.15.7 a dialog with `TextArea` directly under its root counts as an Auga
   dialog, and EpicLoot ignores the empty, inactive `Texts_frame` (with `Closebutton`) Auga hangs on each one. 0.15.6
   builds its pages into that frame, so they stay blank, and older releases throw without it. Auga must keep
   `TextArea` under the root, those names and the "Lore" suffix on the lore dialog.
6. **Smoke test flag.** `AUGA_TEST_EPICLOOT_HASAUGA` forces `EpicLoot.HasAuga`; its comment says EpicLoot never
   sets the flag, which is no longer true (`EpicLoot.InitializeAuga` sets it from `IsLoaded()`). Keep the flag for
   EpicLoot releases that still carry a stub from before 2.0, and fix the comment.
7. EpicLoot's stat preprocessor never returns `null` because the old Auga threw on it. Since `686ad3a` a `null`
   hides the line, so EpicLoot may use it.

### Equipment and Quick Slots

1. **Replace the API mirror with the 2.0 stub** (`EquipmentAndQuickSlots/src/Auga/AugaAPI*.cs`) and opt out, as
   for EpicLoot.
2. **Panel layout.** `src/AugaPanel.cs` lays the equipment diamond, quick row and API columns out from constants
   (64 px cell, 70 px pitch, 20 px gap to the player panel) written against the Auga player panel. The smoke
   test's inventory step logs where `EAQS`, `EaqsSlotRoot`, `Divider` and `Paperdolls` land; look at that
   screenshot after any change to the player panel prefab or the slot prefab.
3. **Quick slot hotkey bar.** EAQS pins its bar to y = 74 under Auga to clear the eitr bar (issue #179), and draws
   it under Auga's stat bars, so a player whose bars sat there lost it. Auga now places it
   (`Auga/Modules/Hud/QuickSlotsBar_Patch.cs`): it removes EAQS's `ConfigPositionedElement`, makes the bar a
   `MovableHudElement` (`[QuickSlotsHotkeyBar]`) that starts where EAQS had it and follows `[StatBars] Scale`, and
   draws it above the stat bars. EAQS's Quick Slots Anchor and Position then only set where it starts, as under
   BetterUI; EAQS could say so in its log, as it does for BetterUI.
4. **Gamepad.** `GamepadNavigation` walks the Auga diamond; nobody has tried it with a controller.
5. **Panel height.** `AugaPanel.UpdatePanel` calls `InventoryGui.SetInventorySize` whenever the player panel height
   differs from what EAQS wants, and Auga's `SetInventorySize` postfix repositions the container each time. After
   every spawn that first happens while the open animation plays, which is why the container is placed from the
   panel's resting position. Watch for a fight if Auga ever sizes the panel itself.
6. EAQS already refuses to load next to AzuExtendedPlayerInventory, aedenthorn's ExtendedPlayerInventory,
   ExtraSlots and ComfyQuickSlots. Those also fight Auga's inventory layout, but they need no tag here: the first
   three already tag Auga, and the EAQS tag covers the usual pairing.

### MyLittleUI

MyLittleUI has tagged Auga incompatible since its first week (March 2024), and 1.2.33 still does, so BepInEx skips
it and its players lose all of it with one line in the log. Only its author, shudnal, can drop the tag. MyLittleUI
already meets ZenUI and AAA Crafting with `Chainloader.PluginInfos` flags that switch off its overlapping features
(`CraftFilter.cs:31`, `MultiCraft.cs:52`), which is the model to propose for Auga.

1.2.33 was read against this port on 2026-10-29 as if the tag were gone; nothing was run. Most of it would work next
to Auga: the station, plant and creature hover timers, chest names and contents, the clock, ammo and bait icons on
the hotbar, the radial menu hints, hold to repair and hold to fuel, item links in chat, available amounts on
requirements and the "new" recipe mark. The rest:

- **One exception.** The HUD weight and free-slots block clones the `weight_icon` beside `InventoryGui.m_weight`
  (`InventoryPanel.cs:98`). Auga's player panel calls it `Weight/Icon`, so `Instantiate(null)` throws in `Hud.Awake`.
  `UiAwakeGuards` swallows it, but every `Hud.Awake` postfix ordered after it is skipped: MyLittleUI's hover text
  width, Auga's SearsCatalog postfix and any other mod's.
- **Misplaced.** The craft filter field and the sort panels are parented the vanilla way (the recipe scroll's
  grandparent, `m_repairPanel`), which under Auga is the whole right panel and the `DefaultContent` a station hides.
  The queued multicraft clones the craft button into Auga's `BottomBar` layout group, which collapses its +/-
  buttons, and its count looks for a `CraftProgress/Text` that Auga does not have. The weather and wind forecasts
  sit over the bottom of Auga's minimap and lose their background. The armor and weight tooltips anchor to the
  container grid, so they only show while a container is open. Quality stars spill over Auga's quality badge. The
  character-select stats go into `m_csSourceInfo`, whose panel Auga hides when cloud saves are on.
- **Inert, and harmless.** The status effect layout and sailing indicator (Auga prefixes `Hud.UpdateStatusEffects`
  out and places both itself), tooltip reordering (ComplexTooltip builds its own sections) and durability colours
  (BetterDurabilityBar repaints the visible bar every frame).

On Auga's side, each of these also helps other mods. Steps 1 to 3 are done (2026-10-29, built, not yet run in game):

1. **Vanilla names.** Done in `PlayerInventory_Setup`: both inventory panels call their weight icon `weight_icon`,
   and the "Crafting..." label moves out of `CraftProgressButton` to `CraftProgress/Text`, over the same rect and
   letting clicks through to the cancel button. Its `$inventory_craftingprog` text is now set in code, because the
   prefab's override of it points at a component `ButtonFancy` no longer has; until now it probably read "Label".
2. **Log what the guards swallow.** Done: `UiAwakeGuards` writes a `[Auga]` warning with the exception through
   `Debug.LogWarning`, whatever the logging settings, so a mod that fails in `Hud.Awake` is no longer silent.
3. **Character select.** Done: the source info panel shows whenever its text is not empty (checked in
   `AugaCharacterSelect.LateUpdate`), Auga's `FejdStartup.UpdateCharacterList` postfix runs at `Priority.First` and
   writes the save notices even while the panel is hidden, and showing the panel no longer clears that text. A
   legacy save's notice now shows with cloud saves on too, as in vanilla.
4. **Test before asking.** Build MyLittleUI from `../OtherModders/MyLittleUI` (public domain) with the tag removed,
   put it in a test profile next to Auga, and run the smoke test plus the crafting tab and character select by hand.
   Check Player.log for the `Hud.Awake` exception and the screenshots for the top right of the HUD and the crafting
   tab.

On MyLittleUI's side, to propose to shudnal with those results:

5. Replace the tag with an `Auga` flag beside `ZenUI` and `AAA_Crafting` that turns off what Auga draws itself: the
   status effect layout and sailing indicator, tooltip reordering, durability colours and quality symbols.
6. Under Auga, drive Auga's own +/- buttons and amount through `Auga.API.GetCraftingControls()` (API 1.6.0), as
   Auga's compat for maximods MultiCraft does (`Auga/Compat/MultiCraft.cs`), instead of cloning the craft button.
7. Under Auga, leave the craft filter and sort panels off (Auga has its own search and filters since 1.4.5,
   `CraftingFilter`), anchor the stats tooltips to the player grid, place the forecasts below the minimap and null-check the
   `weight_icon` lookup. Item link tooltips can use `Auga.API.Tooltip_MakeItemTooltip` for Auga's item layout.

### Other mods

- **Jewelcrafting:** the compat reflects JC's nested patch types by name and sleeps 15 s on any miss. Replace the
  sleep with a log line, check the lookups against the JC version in the EpicHeim profile, and add a JC step to
  the smoke test. Auga also leaves the hotkey bar to JC when it is present (`Hud_Setup.cs`), which means the
  movable hotkey bar is lost under JC.
- **Run once each:** Chatter, MultiCraft, BetterTrader, Recycle N Reclaim, AAA Crafting,
  Better Archery, Smoothbrain Backpacks, Adventure Backpacks, TradersExtended, VNEI. Record the result in the
  table above and drop the Sears Catalog nudge if the new build menu no longer needs it.
- **Container panel:** Recycle N Reclaim adds a button next to vanilla's "take all". Quick Stack Store's buttons
  now go into a row in the container's bottom bar (`Compat/QuickStackStore.cs`, see its row above); once Recycle N
  Reclaim is run under Auga, its button may need the same row, which only exists while Quick Stack Store is loaded.
- **MinimalStatusEffects:** decide whether Auga's `AugaStatusEffects` should honour its layout settings or whether
  the two should simply not load together (it is our own mod, so a tag is the cheap answer).
- **Valheim Admin Tool:** keep `AugaPanelRestyler` and `RestyleOptions` public; point its author at
  `API.Panel_Restyle`.
- **StarLevelSystem:** under Auga, SLS should leave the enemy HUD's layout alone (no boss bar sizing or stacking,
  no per-frame bar rect edits) and offer an API from which Auga draws its levels, modifier icons and evolve bar
  (started 2026-10-29 in the SLS repository); Auga then reads it from a class in `Auga/Compat/`. Auga's stars sit
  below the bar by default (`[EnemyHud] StarsBelowHealthBar`), and SLS's own star rows should do the same.
- **Star rows above level 3 with SLS:** Auga leaves those stars to SLS and Creature Level Control. Once the SLS API
  exists, decide whether Auga draws SLS's levels in its own rows instead.
- **README:** the Thunderstore page's compatibility list predates the port and names none of the mods that refuse to
  load next to Auga (MyLittleUI, ExtraSlots, AzuExtendedPlayerInventory, Almanac, and the ones Auga tags). Add them,
  and the tested rows as they are confirmed on 1.x.

## Incompatibility tags

`[BepInIncompatibility("<guid>")]` on the plugin class makes BepInEx skip **Auga** when that mod is installed,
with a warning in the log, instead of loading two mods that both redraw the same screens. The attributes belong
next to the `BepInDependency` lines on `Auga` in `Auga/Auga.cs`. BepInEx sorts incompatibilities like
dependencies, so one side declaring it is enough; do not mirror a tag a mod already carries against Auga, since a
mutual tag risks a cycle in that sort.

**Tagged** (on the `Auga` class since 2026-10-27). Full UI replacements that cannot share a screen with Auga:

| Mod | GUID | Why |
| --- | --- | --- |
| SeneaL UI | `seneaL.valheim.ui` | redraws HUD, inventory, crafting, map, menus and chat with its own prefabs; patches `Minimap.Start`, `UITooltip`, `InventoryGui`, `Hud`, `Chat`, `FejdStartup`; its page says other UI mods should be disabled |
| BetterUI Reforged | `MK_BetterUI` | HUD, skills dialog, inventory and tooltip patches on vanilla objects Auga destroys; issue #193; the Nexus page already lists it as incompatible; deprecated on Thunderstore but still installed |
| BetterUI (Zenox) | `zenox.betterui` | the 1.0 rewrite: movable HUD bars, enemy HUD, combined tooltips, party panel, all on the vanilla HUD |
| Minimal UI | `Azumatt.MinimalUI` | hides and repositions the vanilla panels by path; deprecated, but widely installed |
| AugaLite | `ZenDragon.AugaLite` | a trimmed copy of Auga 1.3.11 with the same stat bars, loading screens and fonts; two copies of the same replacement |

**Check before tagging.** UI mods whose scope is unclear or that know about Auga; run each once with the smoke
test and tag the ones that break the HUD or inventory:

| Mod | GUID | Note |
| --- | --- | --- |
| ZenUI | `ZenDragon.ZenUI` | crafting panel, inventory, food and skills panels, status effects, ship HUD, chat, tooltips, each a config section; knows AugaLite, not Auga |
| Carturs UI HUD | `com.jekkle.valheim.carturuihud` | references both Auga and AugaLite GUIDs, so it may already stand down |
| GenesisUI | `Genesis.GenesisUI` | scope unknown |
| ValHUD | `DarthVladi.ValHUD` | builds its own stat bars and can hide the vanilla HUD |
| Wire's Smooth UI | `wire.valheim.smoothui` | knows ExtraSlots and MyLittleUI; scope unknown |
| HUD Update | `crevitka.hudupdate` | replaces the lower-left HUD block |
| HUD Revizualized | `com.shadow.hudrevizualized` | replaces the hotbar |
| SeneaL API | `seneaL.valheim.api` | patches `UnifiedPopup`, `MessageHud` and `TextInput`, all of which Auga replaces; harmless alone, but mods built on it expect SeneaL UI |

**Do not tag.** MyLittleUI, ExtraSlots, AzuExtendedPlayerInventory and Almanac tag Auga themselves. Valheim Plus
and GUI Scale Unlocked change scale and options, not the screens. MinimalStatusEffects is our own mod: fix or tag
from its side. Mods that only conflict with EAQS are EAQS's problem.
