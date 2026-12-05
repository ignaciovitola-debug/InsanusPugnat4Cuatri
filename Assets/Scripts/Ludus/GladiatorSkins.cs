using UnityEngine;

namespace GladiusAI
{
    // Los distintos "aspectos" de gladiador (Gladiator 1-3, Amazon 1-3): cada uno es un controlador de animacion
    // con sus propios sprites. Se edita desde el Inspector en Assets/Resources/GladiatorSkins.
    [CreateAssetMenu(fileName = "GladiatorSkins", menuName = "Insanus Pugnat/Gladiator Skins")]
    public class GladiatorSkins : ScriptableObject
    {
        private const string ResourcePath = "GladiatorSkins";

        [System.Serializable]
        public struct Monster
        {
            public string name;
            [Tooltip("Familia del monstruo (ej. \"Minotauro\"). Cada arena elige de que grupo salen sus rivales.")]
            public string group;
            public RuntimeAnimatorController controller;

            [Header("Stats base (se multiplican por el nivel del jugador, x1 a x2)")]
            public float maxHP;
            public float minDamage;
            public float maxDamage;
            [Tooltip("Segundos entre ataques (menos = mas rapido).")]
            public float attackCooldown;

            [Header("Poder especial")]
            public MonsterPower power;
            [Tooltip("Sale al pegarle al gladiador; despues espera estos segundos para poder volver a salir (0 = 13).")]
            public float powerInterval;
        }

        [SerializeField] private RuntimeAnimatorController[] controllers = new RuntimeAnimatorController[0];

        [Tooltip("Rivales que no son gladiadores (minotauros, gorgona). Solo salen en las arenas que los piden; " +
                 "su indice va despues de los aspectos de gladiador.")]
        [SerializeField] private Monster[] monsters = new Monster[0];

        private static GladiatorSkins instance;

        private static GladiatorSkins Instance
        {
            get
            {
                if (instance == null)
                    instance = Resources.Load<GladiatorSkins>(ResourcePath);
                return instance;
            }
        }

        public static int Count => Instance != null ? Instance.controllers.Length : 0;

        public static int MonsterCount => Instance != null ? Instance.monsters.Length : 0;

        public static RuntimeAnimatorController Get(int index)
        {
            if (Instance == null || index < 0) return null;
            if (index < Count) return Instance.controllers[index];
            int monster = index - Count;
            return monster < MonsterCount ? Instance.monsters[monster].controller : null;
        }

        // Un monstruo al azar de ese grupo (indice listo para ApplySkin). -1 si no hay ninguno.
        public static int RandomMonsterIndex(string group)
        {
            if (Instance == null) return -1;

            var matches = new System.Collections.Generic.List<int>();
            for (int i = 0; i < MonsterCount; i++)
                if (string.Equals(Instance.monsters[i].group, group, System.StringComparison.OrdinalIgnoreCase))
                    matches.Add(Count + i);
            return matches.Count > 0 ? matches[Random.Range(0, matches.Count)] : -1;
        }

        // Vida y dano base del monstruo de ese indice (false si el indice es de un gladiador).
        public static bool TryGetMonsterStats(int index, out CombatStats stats)
        {
            int monster = index - Count;
            if (Instance == null || monster < 0 || monster >= MonsterCount)
            {
                stats = default;
                return false;
            }

            var m = Instance.monsters[monster];
            stats = new CombatStats(m.maxHP, m.minDamage, m.maxDamage, m.attackCooldown);
            return true;
        }

        // Poder especial del monstruo de ese indice (Ninguno si es un gladiador).
        public static MonsterPower GetMonsterPower(int index, out float interval)
        {
            int monster = index - Count;
            if (Instance == null || monster < 0 || monster >= MonsterCount)
            {
                interval = 0f;
                return MonsterPower.Ninguno;
            }
            interval = Instance.monsters[monster].powerInterval;
            return Instance.monsters[monster].power;
        }

        // Grupo del monstruo de ese indice ("Minotauro", "Gorgona"...); si es un gladiador, null.
        public static string MonsterGroup(int index)
        {
            int monster = index - Count;
            return Instance != null && monster >= 0 && monster < MonsterCount ? Instance.monsters[monster].group : null;
        }

        // Nombre para mostrar si el indice es de un monstruo; si es un gladiador, null.
        public static string MonsterName(int index)
        {
            int monster = index - Count;
            return Instance != null && monster >= 0 && monster < MonsterCount ? Instance.monsters[monster].name : null;
        }

        // Un aspecto al azar, evitando el indicado (para que los dos rivales no se vean iguales).
        public static int RandomIndex(int exclude = -1)
        {
            int count = Count;
            if (count <= 1) return 0;

            int index = Random.Range(0, count);
            if (index == exclude)
                index = (index + 1 + Random.Range(0, count - 1)) % count;
            return index;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;
    }
}
