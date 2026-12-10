using UnityEngine;
using UnityEngine.UI;

namespace Auga
{
    // The bundle's repair glow is a ring at a fifth of full opacity that fits inside the button's frame, so vanilla's
    // pulse, which only fades the glow in and out, barely shows. The glow becomes a gold halo just outside the
    // button's diamond; vanilla still turns it on while something can be repaired and fades it in and out.
    public static class RepairButtonGlow
    {
        private const float Spread = 0.35f;
        private const int TextureSize = 128;

        private static Sprite _halo;

        public static void Apply(Image glow)
        {
            if (glow == null)
                return;
            var rect = glow.rectTransform;
            rect.anchorMin = new Vector2(-Spread, -Spread);
            rect.anchorMax = new Vector2(1f + Spread, 1f + Spread);
            rect.sizeDelta = Vector2.zero;
            rect.anchoredPosition = Vector2.zero;
            rect.localScale = Vector3.one;
            glow.sprite = Halo();
            glow.type = Image.Type.Simple;
            glow.color = AugaPanelRestyler.Hex(Auga.Colors.BrightestGold);
            glow.raycastTarget = false;
        }

        // Distances are |x| + |y| in the button's own size, so the diamond's edge, corner to corner, is at 0.5. The
        // halo is clear inside the diamond, brightest just outside its edge, and gone at the image's edge.
        private static Sprite Halo()
        {
            if (_halo != null)
                return _halo;
            const float inner = 0.47f;
            const float peak = 0.53f;
            const float outer = 0.5f + Spread;
            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
            {
                name = "AugaRepairHalo",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[TextureSize * TextureSize];
            for (var y = 0; y < TextureSize; y++)
            {
                for (var x = 0; x < TextureSize; x++)
                {
                    var u = ((x + 0.5f) / TextureSize - 0.5f) * (1f + 2f * Spread);
                    var v = ((y + 0.5f) / TextureSize - 0.5f) * (1f + 2f * Spread);
                    var d = Mathf.Abs(u) + Mathf.Abs(v);
                    var alpha = d < peak ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(inner, peak, d)) : Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(peak, outer, d));
                    pixels[y * TextureSize + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            _halo = Sprite.Create(texture, new Rect(0f, 0f, TextureSize, TextureSize), new Vector2(0.5f, 0.5f));
            _halo.name = "AugaRepairHalo";
            return _halo;
        }
    }
}
