using UnityEngine;

namespace GladiusAI
{
    public enum PlayerIntent { None, Attack, Defend, Surrender }

    // Traduce los botones de la UI en una consigna que el árbol del gladiador puede seguir.
    // No es control directo: es una sugerencia.
    public class PlayerIntentController : MonoBehaviour
    {
        [Range(0f, 1f)]
        [SerializeField] private float intentWeight = 0.75f; // 75% de probabilidad

        public PlayerIntent CurrentIntent { get; private set; } = PlayerIntent.None;

        private GladiatorNPC owner;

        // El gladiador que recibe estas consignas (lo asigna GladiatorNPC.SetIntentController).
        public void SetOwner(GladiatorNPC gladiator) => owner = gladiator;

        // Espera restante (0..1) antes de poder dar otra orden de Atacar/Defender.
        public float OrderCooldownRatio => owner != null ? owner.OrderCooldownRatio : 0f;

        // Avisa cada vez que se toca un boton de orden (lo usa la petrificacion para contar los "Defiendete").
        public event System.Action<PlayerIntent> IntentRequested;

        public void RequestAttack() => Request(PlayerIntent.Attack);
        public void RequestDefend() => Request(PlayerIntent.Defend);
        public void RequestSurrender() => Request(PlayerIntent.Surrender);

        private void Request(PlayerIntent intent)
        {
            CurrentIntent = intent;
            IntentRequested?.Invoke(intent);
        }

        // Tira el dado según el peso configurado.
        public bool RollFor(PlayerIntent intent)
            => CurrentIntent == intent && Random.value <= intentWeight;

        public void ClearIntent() => CurrentIntent = PlayerIntent.None;
    }
}