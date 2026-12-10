using AugaUnity;
using TMPro;
using UnityEngine;

namespace Auga
{
    // The time a food has left, under its icon on the HUD, written as vanilla's HUD writes it: whole minutes, then
    // seconds that flash in the last minute. Food time runs down at the world's food rate, which m_time leaves out.
    public class HudFoodTimer : MonoBehaviour
    {
        private PlayerPanelFoodController _panel;
        private TMP_Text _text;
        private Color _color;
        private int _shown = -1;

        public static void Create(Transform foodPanel, TMP_Text template)
        {
            var panel = foodPanel.GetComponent<PlayerPanelFoodController>();
            if (panel == null || template == null)
                return;

            var copy = Instantiate(template.gameObject, foodPanel, false);
            copy.name = "TimeText";
            var rect = (RectTransform)copy.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, 3f);
            rect.sizeDelta = new Vector2(60f, 20f);
            var timer = copy.AddComponent<HudFoodTimer>();
            timer._panel = panel;
            timer._text = copy.GetComponent<TMP_Text>();
            timer._text.raycastTarget = false;
            timer._color = timer._text.color;
            timer._text.enabled = false;
        }

        private void Update()
        {
            var player = Player.m_localPlayer;
            var foods = player != null ? player.GetFoods() : null;
            var show = ValConfig.FoodTimeOnHud.Value && foods != null && _panel.Index < foods.Count;
            if (_text.enabled != show)
                _text.enabled = show;
            if (!show)
                return;

            var seconds = foods[_panel.Index].m_time / Mathf.Max(Game.m_foodRate, 0.01f);
            var lastMinute = seconds < 60f;
            // minutes are kept negative so that 1m and 1s never look alike to the cache
            var value = lastMinute ? Mathf.FloorToInt(seconds) : -Mathf.CeilToInt(seconds / 60f);
            if (value != _shown)
            {
                _shown = value;
                _text.text = lastMinute ? value + "s" : -value + "m";
            }
            var color = _color;
            if (lastMinute)
                color.a = 0.4f + Mathf.Sin(Time.time * 10f) * 0.6f;
            _text.color = color;
        }
    }
}
