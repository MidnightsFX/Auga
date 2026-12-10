using TMPro;
using UnityEngine;

namespace Auga
{
    // The carry weight on the HUD, built from the inventory's weight readout. It shows when the weight changes, fades
    // after [CarryWeight] FadeDelay, and stays while the load is near the limit or over it.
    public class CarryWeightReadout : MonoBehaviour
    {
        private const float FadeInSeconds = 0.2f;
        private const float FadeOutSeconds = 0.5f;

        private CanvasGroup _group;
        private TMP_Text _text;
        private int _weight = -1;
        private int _max = -1;
        private bool _red;
        private float _changedAt = float.NegativeInfinity;

        public static void Create(Transform hudroot)
        {
            var template = Auga.Assets.InventoryScreen.transform.Find("root/Player/Weight");
            if (template == null || template.Find("Text")?.GetComponent<TMP_Text>() == null)
            {
                Debug.LogWarning("[Auga] The inventory screen has no Weight/Text, so the HUD shows no carry weight");
                return;
            }

            var readout = Instantiate(template.gameObject, hudroot, false);
            readout.name = "CarryWeight";
            var eitrBar = hudroot.Find("EitrBar");
            if (eitrBar != null)
                readout.transform.SetSiblingIndex(eitrBar.GetSiblingIndex() + 1);
            readout.AddComponent<CarryWeightReadout>();
            var movable = readout.AddComponent<MovableHudElement>();
            movable.Init("CarryWeight", TextAnchor.LowerLeft, 140, 180);
            movable.GroupScale = ValConfig.StatBarScale;
        }

        private void Awake()
        {
            _group = gameObject.GetComponent<CanvasGroup>();
            if (_group == null)
                _group = gameObject.AddComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.interactable = false;
            _group.blocksRaycasts = false;
            _text = transform.Find("Text").GetComponent<TMP_Text>();
        }

        private void Update()
        {
            var player = Player.m_localPlayer;
            if (player == null || !ValConfig.CarryWeightShow.Value)
            {
                _group.alpha = 0f;
                return;
            }

            var weight = Mathf.CeilToInt(player.GetInventory().GetTotalWeight());
            var max = Mathf.CeilToInt(player.GetMaxCarryWeight());
            var changed = weight != _weight || max != _max;
            if (changed)
            {
                // the first reading is the load the character spawned with, not a change
                if (_weight >= 0)
                    _changedAt = Time.unscaledTime;
                _weight = weight;
                _max = max;
            }

            // as the inventory shows it: flashing red while over the limit
            var red = weight > max && Mathf.Sin(Time.unscaledTime * 10f) > 0f;
            if (changed || red != _red)
            {
                _red = red;
                _text.text = red ? $"<color=red>{weight}</color>/{max}" : $"{weight}/{max}";
            }

            var delay = ValConfig.CarryWeightFadeDelay.Value;
            var nearLimit = weight >= max * (1f - ValConfig.CarryWeightKeepShownWithin.Value / 100f);
            var shown = delay <= 0f || nearLimit || Time.unscaledTime - _changedAt < delay;
            _group.alpha = Mathf.MoveTowards(_group.alpha, shown ? 1f : 0f, Time.unscaledDeltaTime / (shown ? FadeInSeconds : FadeOutSeconds));
        }
    }
}
