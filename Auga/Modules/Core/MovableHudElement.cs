using BepInEx.Configuration;
using UnityEngine;

namespace Auga
{
    public class MovableHudElement : MonoBehaviour
    {
        public ConfigEntry<TextAnchor> Anchor;
        public ConfigEntry<Vector2> Position;
        public ConfigEntry<float> Scale;
        // a setting shared by a group of elements, such as the stat bars and food icons: it scales each of them and
        // its distance from the anchor, so the group keeps its layout
        public ConfigEntry<float> GroupScale;

        public void Init(TextAnchor defaultAnchor, float defaultPositionX, float defaultPositionY)
        {
            Init(gameObject.name, defaultAnchor, defaultPositionX, defaultPositionY);
        }

        public void Init(string nameOverride, TextAnchor defaultAnchor, float defaultPositionX, float defaultPositionY)
        {
            // The section is named after the element: renaming one resets players' saved layout for it.
            Anchor = ValConfig.BindLate(nameOverride, $"{nameOverride}Anchor", defaultAnchor, $"Anchor for {nameOverride}");
            Position = ValConfig.BindLate(nameOverride, $"{nameOverride}Position", new Vector2(defaultPositionX, defaultPositionY), $"Position for {nameOverride}");
            Scale = ValConfig.BindLate(nameOverride, $"{nameOverride}Scale", 1.0f, $"Uniform scale for {nameOverride}");
        }

        public void Update()
        {
            if (Anchor == null || Position == null || Scale == null)
                return;

            var rectTransform = (RectTransform)transform;
            switch (Anchor.Value)
            {
                case TextAnchor.UpperLeft:
                    rectTransform.pivot = rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0, 1);
                    break;
                case TextAnchor.UpperCenter:
                    rectTransform.pivot = rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0.5f, 1);
                    break;
                case TextAnchor.UpperRight:
                    rectTransform.pivot = rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(1, 1);
                    break;
                case TextAnchor.MiddleLeft:
                    rectTransform.pivot = rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0, 0.5f);
                    break;
                case TextAnchor.MiddleCenter:
                    rectTransform.pivot = rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    break;
                case TextAnchor.MiddleRight:
                    rectTransform.pivot = rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(1, 0.5f);
                    break;
                case TextAnchor.LowerLeft:
                    rectTransform.pivot = rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0, 0);
                    break;
                case TextAnchor.LowerCenter:
                    rectTransform.pivot = rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0.5f, 0);
                    break;
                case TextAnchor.LowerRight:
                    rectTransform.pivot = rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(1, 0);
                    break;
            }

            var groupScale = GroupScale != null ? GroupScale.Value : 1f;
            rectTransform.anchoredPosition = Position.Value * groupScale;
            rectTransform.localScale = new Vector3(Scale.Value * groupScale, Scale.Value * groupScale);
        }
    }
}
