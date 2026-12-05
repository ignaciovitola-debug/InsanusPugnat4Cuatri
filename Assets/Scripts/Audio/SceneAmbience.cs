using UnityEngine;

namespace GladiusAI
{
    // Define el fondo sonoro de la escena: al cargarla le pide al SoundManager esas capas en loop.
    // Si el fondo ya está sonando (Menu a Ludus), no se corta.
    public class SceneAmbience : MonoBehaviour
    {
        [Tooltip("Capas que suenan juntas en loop. Vacío = silencio.")]
        [SerializeField] private SoundId[] layers = new SoundId[0];
        [Tooltip("Opcional, uno por capa y en el mismo orden: volumen de cada capa solo en esta escena " +
                 "(1 = el de la SoundLibrary, 0.3 = bastante mas bajo). Vacío = todas en 1.")]
        [SerializeField] private float[] volumes = new float[0];
        [SerializeField] private float fadeSeconds = 1.5f;

        private void Start() => SoundManager.PlayAmbience(fadeSeconds, layers, volumes);
    }
}
