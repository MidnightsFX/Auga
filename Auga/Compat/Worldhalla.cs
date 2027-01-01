using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Auga.Compat;

// WorldHalla builds its own New World window out of copies of the vanilla dialog, taken in a first-priority prefix of
// FejdStartup.Awake, and hangs it on m_createWorldPanel in a postfix. It expects vanilla's root there: full screen, so
// that its window lands in the middle. Auga's dialog is a small box at the left edge with a UIGroupHandler of its own,
// above the window's, which left the window partly off screen with every control disabled.
// So the vanilla dialog stays, and WorldHalla's finished windows get Auga's look in place.
public static class Worldhalla
{
    private const string Guid = "dev.gurebu.worldhalla";
    private static readonly string[] TextBoxes = { "GeneratorDescription", "WorldSettingsSummary", "GeneratorSettingsSummary" };

    // Asked by patch rather than by plugin: WorldHalla stays loaded but takes its patches back next to an old Riverheim.
    internal static bool BuildsNewWorldDialog =>
        Harmony.GetPatchInfo(AccessTools.Method(typeof(FejdStartup), nameof(FejdStartup.Awake)))?.Owners.Contains(Guid) == true;

    [HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.Awake))]
    private static class FejdStartup_Awake_Patch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(FejdStartup __instance)
        {
            if (!BuildsNewWorldDialog || __instance.m_createWorldPanel == null)
                return;
            var root = __instance.m_createWorldPanel.transform;
            // the window itself, and the map and generator settings overlays, whose dimming layer keeps its own colour
            foreach (Transform child in root)
                AugaPanelRestyler.RestyleInPlace(child.Find("Frame") ?? child);
            // read-only boxes made from input fields, which no longer show as fields
            foreach (var box in TextBoxes)
                AugaPanelRestyler.FieldLookInPlace(root.Find("WorldhallaPanel/" + box)?.GetComponent<Image>());
        }
    }
}
