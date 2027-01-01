using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ValheimAutoTest;

namespace AugaAutoStart
{
    // WorldHalla's New World window, part of AUGA_TEST_STARTGAME when WorldHalla is loaded (pass Worldhalla.dll with
    // -Plugin, and Riverheim.dll for a generator with settings and a preview). The player report was a window half off
    // screen that took no input, so every control is clicked where it shows, through the event system.
    public partial class Plugin
    {
        private const string WorldhallaWorld = "WhAutoTest";

        private static IEnumerator WorldhallaWindow(FejdStartup fejd)
        {
            var root = fejd.m_createWorldPanel.transform;
            var panel = root.Find("WorldhallaPanel") as RectTransform;
            if (panel == null)
                yield break;

            var rect = ScreenRect(panel);
            Debug.Log($"[AugaAutoStart] WorldHalla window at {rect}");
            if (!Contains(new Rect(0f, 0f, Screen.width, Screen.height), rect))
                AutoTest.Fail($"WorldHalla: the window at {rect} is not wholly on the {Screen.width}x{Screen.height} screen");

            Click(fejd.m_newWorldName.transform);
            if (EventSystem.current.currentSelectedGameObject != fejd.m_newWorldName.gameObject)
                AutoTest.Fail("WorldHalla: a click does not select the name field");
            var seed = fejd.m_newWorldSeed.text;
            Click(panel.Find("NewSeed"));
            if (fejd.m_newWorldSeed.text == seed)
                AutoTest.Fail("WorldHalla: the new seed button leaves the seed as it was");

            var generators = panel.Find("GeneratorDropdown").GetComponent<TMP_Dropdown>();
            Click(generators.transform);
            yield return new WaitForSecondsRealtime(0.5f);
            Shot("02b2_wh_generators");
            yield return new WaitForSecondsRealtime(0.3f);
            if (generators.options.Count > 1)
            {
                var item = generators.GetComponentsInChildren<Toggle>().LastOrDefault();
                Click(item != null ? item.transform : null);
                yield return new WaitForSecondsRealtime(0.5f);
                if (generators.value == 0)
                    AutoTest.Fail("WorldHalla: a click on a generator does not choose it");
                Shot("02b3_wh_generator");
                yield return new WaitForSecondsRealtime(0.3f);

                Click(panel.Find("generatorSettingsEdit"));
                yield return new WaitForSecondsRealtime(0.5f);
                Shot("02b4_wh_settings");
                yield return new WaitForSecondsRealtime(0.3f);
                Click(root.Find("WorldhallaSettings/Frame/Ok"));
                yield return new WaitForSecondsRealtime(0.3f);
                if (root.Find("WorldhallaSettings").gameObject.activeSelf)
                    AutoTest.Fail("WorldHalla: OK does not close the generator settings");
            }
            else generators.Hide();
            yield return new WaitForSecondsRealtime(0.3f);

            Click(panel.Find("Preview"));
            yield return new WaitForSecondsRealtime(0.5f);
            Click(UnifiedPopup.instance.buttonRight.transform);   // yes, spoil the map
            var details = panel.Find("PreviewDetails").GetComponent<Button>();
            for (var waited = 0f; waited < 40f && !details.interactable; waited += 0.5f)
                yield return new WaitForSecondsRealtime(0.5f);
            Shot("02b5_wh_preview");
            yield return new WaitForSecondsRealtime(0.3f);
            Click(details.transform);
            yield return new WaitForSecondsRealtime(3f);
            Shot("02b6_wh_details");
            yield return new WaitForSecondsRealtime(0.3f);
            Click(root.Find("WorldhallaPreviewDetails/Frame/Close"));
            yield return new WaitForSecondsRealtime(0.3f);

            Click(panel.Find("Cancel"));
            yield return new WaitForSecondsRealtime(0.3f);
            if (root.gameObject.activeInHierarchy)
                AutoTest.Fail("WorldHalla: Cancel does not close the window");

            // a world made with the window; local, because the cloud saves of a test run are the player's own
            var harmony = new Harmony("augatest.worldhalla");
            Try(() => harmony.Patch(AccessTools.Method(typeof(FejdStartup), nameof(FejdStartup.OnNewWorldDone)), new HarmonyMethod(typeof(Plugin), nameof(ForceLocalWorld))));
            Try(() => World.RemoveWorld(WorldhallaWorld, FileHelpers.FileSource.Local));
            Try(() => fejd.OnWorldNew());
            if (generators.options.Count > 1) generators.value = generators.options.Count - 1;
            fejd.m_newWorldName.text = WorldhallaWorld;
            yield return new WaitForSecondsRealtime(0.3f);
            Click(fejd.m_newWorldDone.transform);
            yield return new WaitForSecondsRealtime(1f);
            if (!World.HaveWorld(WorldhallaWorld))
                AutoTest.Fail("WorldHalla: Done creates no world");
            var row = fejd.m_worldListElements.FirstOrDefault(e => e.transform.Find("name").GetComponent<TMP_Text>().text == WorldhallaWorld);
            var column = row != null ? row.transform.Find("worldgen") : null;
            Debug.Log($"[AugaAutoStart] WorldHalla world row: {(row != null ? "shown" : "missing")}, generator '{(column != null ? column.GetComponent<TMP_Text>().text : "no column")}'");
            if (column == null)
                AutoTest.Fail("WorldHalla: the world list row has no generator column");
            Shot("02b7_wh_worldlist");
            yield return new WaitForSecondsRealtime(0.3f);
            Try(() => World.RemoveWorld(WorldhallaWorld, FileHelpers.FileSource.Local));
            Try(() => fejd.UpdateWorldList(true));
            harmony.UnpatchSelf();
        }

        private static void ForceLocalWorld(ref bool forceLocal) => forceLocal = true;

        private static bool Contains(Rect outer, Rect inner) => outer.Contains(inner.min) && outer.Contains(inner.max);

        /// <summary>Clicks what the pointer hits at a control's centre; a failed check when that is not the control, or it takes no input.</summary>
        private static void Click(Transform control)
        {
            if (control == null)
            {
                AutoTest.Fail("a control to click is missing");
                return;
            }
            var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = ScreenRect((RectTransform)control).center };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, hits);
            var hit = hits.Count > 0 ? hits[0].gameObject : null;
            var handler = hit != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit) : null;
            var selectable = control.GetComponent<Selectable>();
            if (handler != control.gameObject)
                AutoTest.Fail($"a click on {control.name} at {data.position} lands on {(hit != null ? hit.name : "nothing")}");
            else if (selectable != null && !selectable.IsInteractable())
                AutoTest.Fail($"{control.name} takes no input");
            if (handler == null)
                return;
            data.pointerCurrentRaycast = data.pointerPressRaycast = hits[0];
            Try(() =>
            {
                ExecuteEvents.ExecuteHierarchy(hit, data, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.ExecuteHierarchy(hit, data, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(handler, data, ExecuteEvents.pointerClickHandler);
            });
        }
    }
}
