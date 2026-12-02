using UnityEngine;

namespace GladiusAI
{
    // Numeros del juego que se editan desde el Inspector (Assets/Resources/EconomyConfig).
    [CreateAssetMenu(fileName = "EconomyConfig", menuName = "Insanus Pugnat/Economy Config")]
    public class EconomyConfig : ScriptableObject
    {
        private const string ResourcePath = "EconomyConfig";

        [System.Serializable]
        public struct Zone
        {
            public string scene;
            public string displayName;
        }

        [System.Serializable]
        public struct TrainingTier
        {
            public int minutes;
            public float bonusHP;
            public float bonusDamage;
            [Tooltip("Probabilidad (0 a 1) de que la mejora salga doble.")]
            public float doubleChance;
            [Tooltip("Probabilidad (0 a 1) de mejorar la guardia (el bloqueo dura mas).")]
            public float guardChance;
        }

        [Header("Energia")]
        public int maxEnergy = 5;
        [Tooltip("Minutos que tarda en volver 1 punto.")]
        public float minutesPerEnergy = 15f;
        public int energyPerCombat = 1;

        [Header("Combates")]
        public DifficultyStrategy[] difficulties = new DifficultyStrategy[0];
        public EnemyArchetype[] archetypes = new EnemyArchetype[0];
        public Zone[] zones =
        {
            new Zone { scene = "ArenaDeCombate2", displayName = "Coliseo" },
            new Zone { scene = "ArenaZona_Catacumbas", displayName = "Catacumbas" },
            new Zone { scene = "ArenaZona_Patio", displayName = "Patio" },
        };

        // Una pelea contra un jefe: su fila en el panel de Combates, la escena y lo que pide para entrar.
        [System.Serializable]
        public struct BossFight
        {
            [Tooltip("Lo que dice la fila en el panel de Combates.")]
            public string title;
            [Tooltip("Escena de la pelea (un monstruo al azar de su grupo, 1 vs 1).")]
            public Zone zone;
            [Tooltip("Denarios que paga ganarle al jefe.")]
            public int reward;
            [Tooltip("Requisito: contratos dificiles ganados en la partida.")]
            public int hardContractsRequired;
            [Tooltip("Requisito: vida maxima del gladiador elegido.")]
            public float minHP;
        }

        [Header("Jefes Finales (filas al final del panel de Combates)")]
        public BossFight[] bosses =
        {
            new BossFight
            {
                title = "Jefe Final: Minotauro",
                zone = new Zone { scene = "Arena_JefeFinal", displayName = "Arena del Jefe" },
                reward = 250, hardContractsRequired = 10, minHP = 300f,
            },
            new BossFight
            {
                title = "Jefe Final: Gorgona",
                zone = new Zone { scene = "Arena_Gorgona", displayName = "Arena de la Gorgona" },
                reward = 320, hardContractsRequired = 12, minHP = 350f,
            },
        };

        [Header("Entrenamiento")]
        public TrainingTier[] trainingTiers =
        {
            new TrainingTier { minutes = 5, bonusHP = 5f, bonusDamage = 2f, doubleChance = 0.05f, guardChance = 0.05f },
            new TrainingTier { minutes = 15, bonusHP = 5f, bonusDamage = 2f, doubleChance = 0.10f, guardChance = 0.10f },
            new TrainingTier { minutes = 30, bonusHP = 5f, bonusDamage = 2f, doubleChance = 0.15f, guardChance = 0.15f },
        };
        [Tooltip("Denarios por cada minuto que falta para terminar al instante.")]
        public int rushCostPerMinute = 4;

        [Header("Curva por nivel de gladiador (nivel 0 a 20)")]
        [Tooltip("Multiplica la fuerza de los rivales.")]
        public AnimationCurve enemyScaleByLevel = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(20f, 2f));

        private static EconomyConfig instance;

        // Si falta el asset se usan estos valores por defecto.
        public static EconomyConfig Instance
        {
            get
            {
                if (instance == null)
                    instance = Resources.Load<EconomyConfig>(ResourcePath) ?? CreateInstance<EconomyConfig>();
                return instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;
    }
}
