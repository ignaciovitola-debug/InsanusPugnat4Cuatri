using System.Collections.Generic;
using UnityEngine;

namespace GladiusAI
{
    // Público de fondo: una multitud de personitas pixel art que se balancean, saltan y levantan los brazos.
    // Los dibujos salen de la lista "Personas" (sprites de Art/Personajes/Publico/Publico.png):
    // cada persona tiene un sprite con brazos abajo y otro con brazos arriba.
    // Para cambiar cómo se ven, se edita el PNG; para sumar o sacar personas, se edita la lista.

    public class Publico : MonoBehaviour
    {
        public enum Modo
        {
            Tribuna,   // en las arenas: miran el combate, saltan y festejan los golpes
            Pueblo,    // en la Ludus: pasan caminando y hacen lo suyo, sin darle importancia a nada
        }

        [Tooltip("Tribuna = festejan el combate. Pueblo = gente que pasa caminando.")]
        [SerializeField] private Modo modo = Modo.Tribuna;
        [System.Serializable]
        public class Pose
        {
            public Sprite brazosAbajo;
            public Sprite brazosArriba;
        }

        [Tooltip("Las personas que pueden aparecer. Cada una: brazos abajo y brazos arriba.")]
        [SerializeField] private Pose[] personas;
        [Tooltip("Color que multiplica a toda la gente (más oscuro = más metida en el fondo).")]
        [SerializeField] private Color tinte = Color.white;

        [Header("Lugar")]
        [Tooltip("Ancho de la tribuna, en unidades del mundo (centrado en este objeto).")]
        [SerializeField] private float width = 24f;
        [Tooltip("Filas de gente; cada fila va un poco más atrás y más arriba.")]
        [SerializeField] private int rows = 2;
        [SerializeField] private float rowDepth = 0.35f;
        [SerializeField] private float rowRise = 0.12f;
        [Tooltip("Personas por fila.")]
        [SerializeField] private int peoplePerRow = 38;

        [Header("Aspecto")]
        [Tooltip("Las filas de atrás se oscurecen un poco para dar profundidad.")]
        [SerializeField] private float backRowShade = 0.75f;
        [SerializeField] private int seed = 7;
        [Tooltip("Orden de dibujo de la gente. Negativo = se dibuja antes que los muros y decorados (sprites en 0), " +
                 "así queda siempre detrás aunque por la inclinación de la cámara parezca \"más cerca\".")]
        [SerializeField] private int sortingOrder = -20;

        [Header("Ánimo")]
        [Tooltip("Entusiasmo de base (0 = quietos, 1 = todos festejando).")]
        [Range(0f, 1f)] [SerializeField] private float baseExcitement = 0.25f;
        [Tooltip("Cuánto se calma por segundo después de un festejo.")]
        [SerializeField] private float calmDownPerSecond = 0.25f;

        private class Person
        {
            public Transform transform;
            public SpriteRenderer renderer;
            public Vector3 basePosition;
            public int variant;
            public float phase;
            public float speed;
            public float nextArmChange;
            public bool armsUp;

            // Solo en modo Pueblo.
            public float walkSpeed;      // con signo: positivo camina a la derecha
            public float stopUntil;      // si es mayor que el tiempo actual, está parado
            public float nextDecision;   // cuándo decide si para, sigue o se da vuelta
        }

        private readonly List<Person> people = new List<Person>();
        private float excitement;

        private void Awake()
        {
            excitement = baseExcitement;
            if (personas == null || personas.Length == 0)
            {
                Debug.LogWarning($"[Publico] {name}: la lista de personas está vacía.", this);
                return;
            }
            BuildCrowd();
        }

        private Sprite SpriteOf(Person p) => p.armsUp ? personas[p.variant].brazosArriba : personas[p.variant].brazosAbajo;

        private void OnEnable()
        {
            EventManager.Subscribe<GladiatorHitEvent>(OnHit);
            EventManager.Subscribe<CombatEndedEvent>(OnCombatEnded);
        }

        private void OnDisable()
        {
            EventManager.Unsubscribe<GladiatorHitEvent>(OnHit);
            EventManager.Unsubscribe<CombatEndedEvent>(OnCombatEnded);
        }

        // En modo Pueblo nadie le presta atención al combate.
        private void OnHit(GladiatorHitEvent e)
        {
            if (modo == Modo.Tribuna) excitement = Mathf.Min(1f, excitement + (e.killingBlow ? 0.8f : 0.25f));
        }

        private void OnCombatEnded(CombatEndedEvent e)
        {
            if (modo == Modo.Tribuna) excitement = 1f;
        }

        private void Update()
        {
            if (modo == Modo.Pueblo) UpdateTownsfolk();
            else UpdateCrowd();
        }

        // Gente que pasa: camina a su ritmo, a veces se para un rato, a veces se da vuelta.
        // Al salir por un costado de la franja vuelve a entrar por el otro.
        private void UpdateTownsfolk()
        {
            float t = Time.time, dt = Time.deltaTime, half = width / 2f;
            foreach (var p in people)
            {
                bool walking = t >= p.stopUntil;

                if (t >= p.nextDecision)
                {
                    float roll = Random.value;
                    if (roll < 0.25f) p.stopUntil = t + Random.Range(1f, 4f);        // se para (charla, mira algo)
                    else if (roll < 0.4f) p.walkSpeed = -p.walkSpeed;                  // se da vuelta
                    p.nextDecision = t + Random.Range(2f, 6f);

                    // Muy de vez en cuando alguien estira los brazos o saluda a otro.
                    p.armsUp = !walking && Random.value < 0.15f;
                    p.renderer.sprite = SpriteOf(p);
                }

                if (walking)
                {
                    p.basePosition.x += p.walkSpeed * dt;
                    if (p.basePosition.x > half) p.basePosition.x -= width;
                    else if (p.basePosition.x < -half) p.basePosition.x += width;
                    p.renderer.flipX = p.walkSpeed < 0f;
                }

                // Al caminar se nota el paso (un rebote cortito); parado, quieto.
                float step = walking ? Mathf.Abs(Mathf.Sin(t * Mathf.Abs(p.walkSpeed) * 9f + p.phase)) * 0.035f : 0f;
                p.transform.localPosition = p.basePosition + new Vector3(0f, step, 0f);
            }
        }

        private void UpdateCrowd()
        {
            float t = Time.time;
            excitement = Mathf.MoveTowards(excitement, baseExcitement, calmDownPerSecond * Time.deltaTime);

            // Saltan más alto y más seguido cuanto más entusiasmados están.
            // Saltitos cortos y no muy rápidos: con más fuerza parecía que la tribuna vibraba.
            float jump = Mathf.Lerp(0.015f, 0.09f, excitement);
            foreach (var p in people)
            {
                float hop = Mathf.Abs(Mathf.Sin(t * p.speed * (1f + 0.65f * excitement) + p.phase)) * jump;
                p.transform.localPosition = p.basePosition + new Vector3(0f, hop, 0f);

                if (t >= p.nextArmChange)
                {
                    // Con más entusiasmo, más gente con los brazos arriba y por más tiempo.
                    p.armsUp = Random.value < Mathf.Lerp(0.1f, 0.85f, excitement);
                    p.renderer.sprite = SpriteOf(p);
                    p.nextArmChange = t + Random.Range(0.55f, 1.8f);
                }
            }
        }
        private void BuildCrowd()
        {
            var material = Resources.Load<Material>("Effects/PublicoMat");
            var random = new System.Random(seed);
            float step = width / peoplePerRow;

            for (int row = rows - 1; row >= 0; row--)   // de atrás para adelante
            {
                float shade = Mathf.Lerp(1f, backRowShade, rows > 1 ? row / (float)(rows - 1) : 0f);
                for (int i = 0; i < peoplePerRow; i++)
                {
                    float x = -width / 2f + step * (i + 0.5f) + (float)(random.NextDouble() - 0.5) * step * 0.6f;
                    // Las filas se intercalan para que no queden uno detrás del otro.
                    if (row % 2 == 1) x += step * 0.5f;
                    float y = row * rowRise + (float)random.NextDouble() * 0.05f;
                    float z = row * rowDepth;

                    var go = new GameObject("Persona");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = new Vector3(x, y, z);

                    var sr = go.AddComponent<SpriteRenderer>();
                    int variant = random.Next(personas.Length);
                    sr.sprite = personas[variant].brazosAbajo;
                    sr.flipX = random.Next(2) == 0;
                    sr.color = new Color(tinte.r * shade, tinte.g * shade, tinte.b * shade, tinte.a);
                    if (material != null) sr.sharedMaterial = material;
                    sr.sortingOrder = sortingOrder;

                    float walk = 0.25f + (float)random.NextDouble() * 0.45f;
                    people.Add(new Person
                    {
                        transform = go.transform,
                        renderer = sr,
                        basePosition = go.transform.localPosition,
                        variant = variant,
                        phase = (float)random.NextDouble() * Mathf.PI * 2f,
                        speed = 2.1f + (float)random.NextDouble() * 1.9f,
                        nextArmChange = (float)random.NextDouble() * 1.5f,
                        walkSpeed = random.Next(2) == 0 ? walk : -walk,
                        stopUntil = random.Next(3) == 0 ? (float)random.NextDouble() * 3f : 0f,
                        nextDecision = 1f + (float)random.NextDouble() * 4f,
                    });
                }
            }
        }

        // En el editor se ve una caja con el lugar que ocupa el público.
        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.8f);
            Gizmos.matrix = transform.localToWorldMatrix;
            float alto = personas != null && personas.Length > 0 && personas[0].brazosAbajo != null ? personas[0].brazosAbajo.bounds.size.y : 0.72f;
            float h = alto + (rows - 1) * rowRise;
            float d = Mathf.Max(0.1f, (rows - 1) * rowDepth);
            Gizmos.DrawWireCube(new Vector3(0f, h / 2f, d / 2f), new Vector3(width, h, d));
        }
    }
}
