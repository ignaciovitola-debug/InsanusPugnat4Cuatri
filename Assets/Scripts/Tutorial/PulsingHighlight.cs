using UnityEngine;
using UnityEngine.UI;

namespace GladiusAI
{
    // Resalta un botón redondo (o el joystick) con un aro dorado que late alrededor.
    // Uso: PulsingHighlight.Add(boton, color) para prender y Remove(boton) para apagar.
    // Late solo el aro, no el botón: así el joystick no se agranda y achica mientras lo arrastran.
    [DisallowMultipleComponent]
    public class PulsingHighlight : MonoBehaviour
    {
        private const string RingResourcePath = "UI/Resaltado_Aro";
        private const float RingSizeFactor = 1.3f; // el aro es un 30% más grande que el botón
        private const float PulseAmount = 0.08f;   // crece y achica un 8%
        private const float PulseSpeed = 6f;       // velocidad del latido (radianes por segundo)

        private static Sprite ringSprite;

        private RectTransform ring;
        private Image ringImage;
        private Color baseColor;

        public static void Add(RectTransform target, Color color)
        {
            var highlight = target.GetComponent<PulsingHighlight>();
            if (highlight == null)
                highlight = target.gameObject.AddComponent<PulsingHighlight>();

            if (highlight.ring == null)
                highlight.CreateRing(target);
            highlight.baseColor = color;
            highlight.ringImage.color = color;
        }

        public static void Remove(RectTransform target)
        {
            var highlight = target.GetComponent<PulsingHighlight>();
            if (highlight == null) return;

            // DestroyImmediate porque Destroy borra recién al final del frame.
            // Si no, Add reutilizaría este componente y el resaltado desaparecería.
            if (highlight.ring != null)
                DestroyImmediate(highlight.ring.gameObject);
            DestroyImmediate(highlight);
        }

        // El aro es un hijo del botón, centrado y sin recibir toques (el botón se sigue pudiendo tocar).
        private void CreateRing(RectTransform target)
        {
            if (ringSprite == null)
                ringSprite = Resources.Load<Sprite>(RingResourcePath);

            var go = new GameObject("Resaltado", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            ring = (RectTransform)go.transform;
            ring.SetParent(target, false);
            ring.anchorMin = ring.anchorMax = new Vector2(0.5f, 0.5f);
            ring.pivot = new Vector2(0.5f, 0.5f);
            ring.anchoredPosition = Vector2.zero;
            float size = Mathf.Max(target.rect.width, target.rect.height) * RingSizeFactor;
            ring.sizeDelta = new Vector2(size, size);

            ringImage = go.GetComponent<Image>();
            ringImage.sprite = ringSprite;
            ringImage.raycastTarget = false;
        }

        private void Update()
        {
            if (ring == null) return;

            // Time.unscaledTime: late aunque el juego esté en pausa (por ejemplo, con el diálogo abierto).
            float wave = Mathf.Sin(Time.unscaledTime * PulseSpeed);
            float scale = 1f + PulseAmount * wave;
            ring.localScale = new Vector3(scale, scale, 1f);

            var color = baseColor;
            color.a = baseColor.a * (0.75f + 0.25f * wave);
            ringImage.color = color;
        }
    }
}
