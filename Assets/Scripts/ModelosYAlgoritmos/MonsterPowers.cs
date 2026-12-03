using UnityEngine;

namespace GladiusAI
{
    public enum MonsterPower
    {
        Ninguno,
        Petrificar,   // gorgona oscura: lo ralentiza y lo pone de piedra desde los pies a la cabeza
        Envenenar,    // gorgona venenosa: lo tiñe de verde y le saca vida por unos segundos
    }

    // Poder especial de un monstruo. Lo pone CombatStarter al crear al rival y se lanza cuando uno de sus golpes
    // le entra al gladiador, con una recarga entre uno y otro. El efecto se ve con el shader "Sprite Estado".
    public class MonsterPowers : MonoBehaviour
    {
        private const string MaterialPath = "Effects/SpriteEstadoMat";
        private static readonly int PetrifyId = Shader.PropertyToID("_Petrify");
        private static readonly int TintAmountId = Shader.PropertyToID("_TintAmount");
        private static readonly int FlipXId = Shader.PropertyToID("_FlipX");

        [Header("Petrificar")]
        [Tooltip("Segundos que tarda la piedra en subir de los pies a la cabeza.")]
        [SerializeField] private float petrifySeconds = 12f;
        [Tooltip("Veces que hay que tocar \"Defiendete\" para romper la piedra una vez petrificado del todo.")]
        [SerializeField] private int defendsToBreak = 2;
        [Tooltip("Segundos que tarda en volver a la normalidad despues de romper la piedra.")]
        [SerializeField] private float petrifyRecoverSeconds = 1.5f;
        [Tooltip("Velocidad que le queda justo antes de quedar de piedra (0.3 = 30%).")]
        [SerializeField] private float petrifiedSpeed = 0.3f;
        [Tooltip("Altura de la cabeza dentro del cuadro de animacion (0-1).")]
        [SerializeField] private float headHeight = 0.62f;

        [Header("Envenenar")]
        [SerializeField] private float poisonSeconds = 5f;
        [SerializeField] private float poisonDamagePerSecond = 1f;
        [SerializeField] private float poisonTint = 0.75f;

        private GladiatorNPC self;
        private GladiatorNPC victim;
        private MonsterPower power;
        private float interval;
        private float cooldown;

        private Material victimMaterial;
        private Material originalMaterial;

        // Efecto en curso (0 = nada).
        private float effectTime;
        private bool effectRunning;
        private int poisonTicksDone;

        // Petrificacion: fase de piedra completa y fase de soltarse.
        private bool stoneLocked;
        private int defendsDone;
        private float recoverTime = -1f;
        private PlayerIntentController listenedIntents;

        // Lo agrega o lo apaga en el rival. Con Ninguno el componente queda quieto.
        public static void Attach(GladiatorNPC monster, GladiatorNPC target, MonsterPower power, float interval)
        {
            if (monster == null) return;
            var powers = monster.GetComponent<MonsterPowers>();
            if (powers == null)
            {
                if (power == MonsterPower.Ninguno) return;
                powers = monster.gameObject.AddComponent<MonsterPowers>();
            }
            powers.Setup(monster, target, power, interval);
        }

        private void Setup(GladiatorNPC monster, GladiatorNPC target, MonsterPower newPower, float newInterval)
        {
            EndEffect();
            self = monster;
            victim = target;
            power = newPower;
            interval = newInterval > 0f ? newInterval : 13f;
            cooldown = 0f;   // el primer golpe que entre ya lo lanza
            enabled = power != MonsterPower.Ninguno;
        }

        private void Update()
        {
            if (self == null || victim == null) return;

            // Si alguno cae, el efecto se corta y el gladiador vuelve a la normalidad.
            if (self.IsDead || victim.IsDead || victim.HasSurrendered)
            {
                EndEffect();
                return;
            }

            if (effectRunning)
            {
                // El shader de estados no recibe el flipX del SpriteRenderer: se lo pasamos para que siga mirando al rival.
                if (victimMaterial != null && victim.CharacterSprite != null)
                    victimMaterial.SetFloat(FlipXId, victim.CharacterSprite.flipX ? -1f : 1f);

                effectTime += Time.deltaTime;
                if (power == MonsterPower.Petrificar) TickPetrify();
                else TickPoison();
            }

            // La recarga corre solo con el combate en marcha (no durante la cuenta regresiva ni la pausa).
            if (self.CombatEnabled && cooldown > 0f)
                cooldown -= Time.deltaTime;
        }

        private void OnEnable() => EventManager.Subscribe<GladiatorHitEvent>(OnHit);

        // El poder sale cuando el golpe del monstruo le entra al gladiador (si lo bloquea con el escudo, no).
        // Despues tiene que pasar "interval" segundos para que el proximo golpe lo vuelva a lanzar.
        private void OnHit(GladiatorHitEvent e)
        {
            if (power == MonsterPower.Ninguno || e.attacker != self || e.victim != victim || e.killingBlow) return;
            if (effectRunning || cooldown > 0f) return;

            cooldown = interval;
            StartEffect();
        }

        private void StartEffect()
        {
            if (!PrepareVictimMaterial()) return;

            effectRunning = true;
            effectTime = 0f;
            poisonTicksDone = 0;
            stoneLocked = false;
            defendsDone = 0;
            recoverTime = -1f;
            bool petrify = power == MonsterPower.Petrificar;
            FloatingText.Spawn(victim.transform.position + Vector3.up * 2.2f,
                petrify ? "¡Petrificándose!" : "¡Envenenado!",
                petrify ? new Color(0.78f, 0.78f, 0.8f) : new Color(0.45f, 1f, 0.35f));
        }

        // 1) La piedra sube de a poco desde los pies y lo va frenando.
        // 2) Cuando le llega a la cabeza queda hecho piedra: no se mueve ni ataca hasta que se toque
        //    "Defiendete" las veces que pide defendsToBreak.
        // 3) Rota la piedra, se le va el gris de a poco y vuelve a la normalidad.
        private void TickPetrify()
        {
            float level;
            if (recoverTime >= 0f)
            {
                recoverTime += Time.deltaTime;
                level = 1f - recoverTime / petrifyRecoverSeconds;
                if (level <= 0f)
                {
                    EndEffect();
                    return;
                }
                victim.SlowMultiplier = Mathf.Lerp(1f, petrifiedSpeed, level);
            }
            else if (stoneLocked)
            {
                level = 1f;
            }
            else
            {
                level = Mathf.Clamp01(effectTime / petrifySeconds);
                victim.SlowMultiplier = Mathf.Lerp(1f, petrifiedSpeed, level);
                if (level >= 1f)
                    LockInStone();
            }

            victimMaterial.SetFloat(PetrifyId, level * headHeight + (level > 0.99f ? 0.4f : 0f));
        }

        private void LockInStone()
        {
            stoneLocked = true;
            defendsDone = 0;
            victim.Frozen = true;
            victim.SlowMultiplier = 0f;   // la animacion queda congelada en la pose
            FloatingText.Spawn(victim.transform.position + Vector3.up * 2.2f,
                $"¡De piedra! Tocá Defiéndete x{defendsToBreak}", new Color(0.78f, 0.78f, 0.8f));

            listenedIntents = victim.IntentController;
            if (listenedIntents != null)
                listenedIntents.IntentRequested += OnIntentRequested;
            else
                BreakStone();   // sin botones (no deberia pasar con el jugador): que no quede trabado
        }

        // Cada "Defiendete" agrieta la piedra; al llegar a defendsToBreak se rompe.
        private void OnIntentRequested(PlayerIntent intent)
        {
            if (!stoneLocked || intent != PlayerIntent.Defend) return;

            defendsDone++;
            bool broken = defendsDone >= defendsToBreak;
            FloatingText.Spawn(victim.transform.position + Vector3.up * 2.2f,
                broken ? "¡Rompió la piedra!" : $"¡Crack! {defendsDone}/{defendsToBreak}",
                new Color(0.9f, 0.9f, 0.92f));
            if (broken)
                BreakStone();
        }

        private void BreakStone()
        {
            stoneLocked = false;
            StopListeningIntents();
            victim.Frozen = false;
            // El "Defiendete" que lo libero no queda pendiente como orden.
            victim.IntentController?.ClearIntent();
            recoverTime = 0f;
        }

        private void StopListeningIntents()
        {
            if (listenedIntents != null)
                listenedIntents.IntentRequested -= OnIntentRequested;
            listenedIntents = null;
        }

        // Verde enseguida y un golpe de veneno por segundo; al final se le va el color.
        private void TickPoison()
        {
            float fadeIn = Mathf.Clamp01(effectTime / 0.4f);
            float fadeOut = Mathf.Clamp01((poisonSeconds + 0.5f - effectTime) / 0.5f);
            victimMaterial.SetFloat(TintAmountId, poisonTint * Mathf.Min(fadeIn, fadeOut));

            int ticksDue = Mathf.Min(Mathf.FloorToInt(effectTime), Mathf.RoundToInt(poisonSeconds));
            while (poisonTicksDone < ticksDue)
            {
                poisonTicksDone++;
                victim.TakePoisonDamage(poisonDamagePerSecond);
            }

            if (effectTime >= poisonSeconds + 0.5f)
                EndEffect();
        }

        // El gladiador pasa a dibujarse con el shader de estados (una copia del material, solo para el).
        private bool PrepareVictimMaterial()
        {
            var sprite = victim.CharacterSprite;
            if (sprite == null) return false;
            if (victimMaterial != null && sprite.sharedMaterial == victimMaterial) return true;

            var template = Resources.Load<Material>(MaterialPath);
            if (template == null)
            {
                Debug.LogWarning($"[MonsterPowers] Falta el material Resources/{MaterialPath}.");
                return false;
            }

            originalMaterial = sprite.sharedMaterial;
            victimMaterial = new Material(template);
            sprite.sharedMaterial = victimMaterial;
            return true;
        }

        private void EndEffect()
        {
            // La recarga del petrificar cuenta desde que se suelta: si no, el siguiente golpe lo volvia a
            // petrificar enseguida despues de estar mucho rato de piedra.
            if (effectRunning && power == MonsterPower.Petrificar)
                cooldown = interval;

            effectRunning = false;
            stoneLocked = false;
            recoverTime = -1f;
            StopListeningIntents();

            if (victim != null)
            {
                victim.SlowMultiplier = 1f;
                victim.Frozen = false;
                var sprite = victim.CharacterSprite;
                if (sprite != null && victimMaterial != null && sprite.sharedMaterial == victimMaterial)
                    sprite.sharedMaterial = originalMaterial;
            }

            if (victimMaterial != null)
            {
                Destroy(victimMaterial);
                victimMaterial = null;
            }
        }

        private void OnDisable()
        {
            EventManager.Unsubscribe<GladiatorHitEvent>(OnHit);
            EndEffect();
        }
    }
}
