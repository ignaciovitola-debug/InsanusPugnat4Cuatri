using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace GladiusAI
{
    [RequireComponent(typeof(Rigidbody))]
    public class GladiatorNPC : MonoBehaviour
    {
        // Gladiadores activos en la escena (lo usa ArenaBeast para no hacer FindObjectsByType cada frame).
        public static readonly List<GladiatorNPC> All = new List<GladiatorNPC>();

        [Header("Identidad")]
        [SerializeField] private string gladiatorName = "Gladiator";

        [Header("Objetivo (asignar en Inspector)")]
        [SerializeField] private Transform target;

        [Header("Movimiento")]
        [SerializeField] private float moveSpeed = 2.5f;

        [Header("Evasión de obstáculos")]
        [SerializeField] private float avoidCastDistance = 1.5f;
        [SerializeField] private float avoidRadius = 0.4f;
        [SerializeField] private LayerMask obstacleLayer;

        [Header("Rangos")]
        [SerializeField] private float detectionRange = 6f;
        [SerializeField] private float attackRange = 1.5f;

        [Header("Combate")]
        [SerializeField] private float maxHP = 100f;
        [SerializeField] private float minDamage = 10f;
        [SerializeField] private float maxDamage = 20f;
        [SerializeField] private float attackCooldown = 1.2f;

        [Header("Bufo al atacar (orden Atacar del jugador)")]
        [Tooltip("Segundos que dura el bufo.")]
        [SerializeField] private float frenzySeconds = 3f;
        [Tooltip("Multiplica la velocidad al caminar mientras dura.")]
        [SerializeField] private float frenzyMoveMultiplier = 1.6f;
        [Tooltip("Multiplica la espera entre golpes (menos de 1 = golpea mas seguido).")]
        [SerializeField] private float frenzyAttackMultiplier = 0.55f;
        [SerializeField] private Color frenzyTint = new Color(1f, 0.72f, 0.5f);

        [Header("Guardia")]
        [Tooltip("Segundos que dura el bloqueo antes de entrenar la guardia.")]
        [SerializeField] private float guardSeconds = 2f;

        [Header("Knockback / Stagger")]
        [SerializeField] private float knockbackForce = 5f;
        [SerializeField] private float staggerDuration = 0.4f;

        [Header("Consigna del jugador (solo en el gladiador del jugador)")]
        [SerializeField] private PlayerIntentController intentController;

        [Header("Control con joystick (solo el gladiador del jugador)")]
        [Tooltip("Accion de movimiento del Input System (Player/Move: joystick en pantalla, WASD y flechas). " +
                 "Solo se usa si este gladiador recibe ordenes del jugador.")]
        [SerializeField] private UnityEngine.InputSystem.InputActionReference moveInput;
        private const float ManualDeadZone = 0.2f;

        [Header("Espera de los botones (compartida: el que se toca bloquea a los dos)")]
        [Tooltip("Segundos que hay que esperar despues de tocar Ataca.")]
        [SerializeField] private float attackOrderCooldown = 1f;
        [Tooltip("Segundos que hay que esperar despues de tocar Defiendete.")]
        [SerializeField] private float defendOrderCooldown = 1.25f;
        // Velocidad de costado a partir de la cual se da vuelta para mirar hacia donde camina.
        private const float WalkFacingSpeed = 0.6f;

        [Header("Debug visual")]
        [SerializeField] private Renderer bodyRenderer;

        [Header("Feedback de consignas")]
        [Tooltip("Altura sobre el gladiador donde aparece el cartel (\"¡En guardia!\", etc).")]
        [SerializeField] private float feedbackHeight = 2f;

        [Header("Animaciones")]
        [Tooltip("Segundos que queda el cuerpo en la arena después de morir.")]
        [SerializeField] private float corpseLifetime = 2f;
        [Tooltip("Velocidad mínima para considerar que está caminando (si no, Idle).")]
        [SerializeField] private float walkSpeedThreshold = 0.2f;

        // Segundos de bloqueo que suma cada mejora de guardia entrenada.
        public const float GuardBonusPerLevel = 0.5f;

        public Blackboard Blackboard { get; private set; }
        public float CurrentHP { get; private set; }
        public float MaxHP => maxHP;
        public bool IsDead => CurrentHP <= 0f;
        public bool HasSurrendered { get; private set; }
        public float OrderCooldownRatio => combat != null ? combat.OrderCooldownRatio : 0f;
        public float CorpseLifetime => corpseLifetime;
        public bool CombatEnabled => combatEnabled;
        // Solo el tutorial: deja caminar con el joystick antes de que arranque el combate.
        public bool FreeWalk { get; set; }

        // Ralentizado por un poder (1 = normal). Frena el paso, los ataques y la animacion.
        public float SlowMultiplier { get; set; } = 1f;

        // Hecho piedra: no camina ni ataca (sigue recibiendo golpes). Lo pone y lo saca la petrificacion.
        public bool Frozen { get; set; }

        public PlayerIntentController IntentController => intentController;
        public EnemyArchetype Archetype => archetype;

        // Aspecto puesto con ApplySkin (-1 = el que trae el prefab). Lo usa CorpseField para dibujar el cuerpo.
        public int SkinIndex { get; private set; } = -1;

        // Sprite animado del personaje (no incluye la sombra de los pies).
        public SpriteRenderer CharacterSprite { get; private set; }

        private Node behaviorTreeRoot;
        private Rigidbody rb;
        private Collider[] bodyColliders;

        private GladiatorMovement movement;
        private GladiatorCombat combat;
        private GladiatorIntentHandler intentHandler;
        private GladiatorAnimator animator;
        private Animator bodyAnimator;
        private EnemyArchetype archetype;

        private bool combatEnabled = true;
        private string lastAction;
        private bool invulnerable;
        private bool corpseCleanupDone;
        private Color currentColor;
        private bool hasColor;
        private int guardLevel;
        private bool frenzyTinted;

        private void OnEnable()
        {
            All.Add(this);
            moveInput?.action?.Enable();
        }

        private void OnDisable() => All.Remove(this);

        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            // La fisica corre a paso fijo (50 Hz) y la pantalla a 60+: sin interpolar,
            // el gladiador avanza "a saltos" entre pasos de fisica y se ven tirones.
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            if (bodyRenderer == null)
                bodyRenderer = GetComponent<Renderer>();

            bodyColliders = GetComponentsInChildren<Collider>();

            // El sprite del personaje es el que lleva el Animator; el gladiador tiene otros
            // SpriteRenderer (la sombra de los pies) que no se animan ni se espejan.
            bodyAnimator = GetComponentInChildren<Animator>();
            CharacterSprite = bodyAnimator != null ? bodyAnimator.GetComponent<SpriteRenderer>() : null;
            animator = new GladiatorAnimator(bodyAnimator, CharacterSprite, walkSpeedThreshold);

            CurrentHP = maxHP;

            BuildComponents();
            if (intentController != null)
                intentController.SetOwner(this);
            Blackboard = new Blackboard();
            behaviorTreeRoot = BuildTree();

            Log($"Listo para combate. HP: {CurrentHP}/{maxHP}");
        }

        private void BuildComponents()
        {
            movement = new GladiatorMovement(transform, rb, moveSpeed,
                avoidCastDistance, avoidRadius, obstacleLayer, knockbackForce);

            combat = new GladiatorCombat(minDamage, maxDamage, attackCooldown,
                staggerDuration)
            {
                AttackOrderCooldown = attackOrderCooldown,
                DefendOrderCooldown = defendOrderCooldown,
            };

            intentHandler = new GladiatorIntentHandler(intentController);
        }

       
        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            CacheTargetNPC();
        }

        public void SetCombatEnabled(bool enabled)
        {
            combatEnabled = enabled;
            // Con el combate apagado Update no corre: si no se frena aca, sigue deslizandose con la ultima velocidad.
            if (!enabled)
                movement?.Stop();
        }

        // Mueve al gladiador al instante y sin inercia. Hay que mover el Rigidbody y no solo el transform:
        // con interpolacion activada, la fisica pisaria el transform y lo devolveria a donde estaba.
        public void TeleportTo(Vector3 position)
        {
            rb.position = position;
            transform.position = position;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        // Usado por CombatStarter en la ola-tutorial invulnerable: TakeDamage no le hace nada mientras esto sea true.
        public void SetInvulnerable(bool value) => invulnerable = value;

        // Restaura la vida al maximo actual (usado al reiniciar el spawn entre olas del tutorial).
        public void FullyHeal() => CurrentHP = maxHP;

        public void ResetForReuse()
        {
            corpseCleanupDone = false;
            HasSurrendered = false;
            invulnerable = false;
            archetype = null;
            guardLevel = 0;
            SlowMultiplier = 1f;
            Frozen = false;
            ShowFrenzyTint(false);
            lastAction = null;
            FullyHeal();
            SetColor(Color.white);
            SetPhysicalBodyEnabled(true);
            SetBodyVisible(true);
            animator.ResetToIdle();
        }

        // Muestra u oculta el dibujo (personaje y sombra). Al morir lo reemplaza el cuerpo fijo de CorpseField.
        public void SetBodyVisible(bool visible)
        {
            foreach (var sprite in GetComponentsInChildren<SpriteRenderer>(true))
                sprite.enabled = visible;
        }

        // Cambia el aspecto (Gladiator 1-3, Amazon 1-3): cada uno es un controlador de animacion con sus sprites.
        public void ApplySkin(int skinIndex)
        {
            var controller = GladiatorSkins.Get(skinIndex);
            if (controller == null || bodyAnimator == null) return;

            bodyAnimator.runtimeAnimatorController = controller;
            SkinIndex = skinIndex;
            animator.ResetToIdle();
        }

        public void SetIntentController(PlayerIntentController controller)
        {
            intentController = controller;
            intentHandler = new GladiatorIntentHandler(controller);
            if (controller != null)
                controller.SetOwner(this);
        }

        // Cuantas mejoras de guardia tiene entrenadas (cada una alarga el bloqueo).
        public void SetGuardLevel(int level) => guardLevel = Mathf.Max(0, level);

        // Guarda el arquetipo compartido (Flyweight) y los stats propios de este rival.
        public void ApplyArchetype(EnemyArchetype newArchetype, CombatStats stats)
        {
            archetype = newArchetype;
            ConfigureStats(stats.maxHP, stats.minDamage, stats.maxDamage, stats.attackCooldown);
        }

        public void ConfigureStats(float newMaxHP, float newMinDamage, float newMaxDamage, float newAttackCooldown)
        {
            maxHP = newMaxHP;
            CurrentHP = newMaxHP;
            minDamage = newMinDamage;
            maxDamage = newMaxDamage;
            attackCooldown = newAttackCooldown;
            BuildComponents();
        }
        

        private GladiatorNPC cachedTargetNPC;

        private void CacheTargetNPC()
        {
            cachedTargetNPC = null;
            if (target != null)
                cachedTargetNPC = target.GetComponent<GladiatorNPC>();
        }

        private void Update()
        {
            TickBehaviour();
            UpdateAnimation();
        }

        private void FixedUpdate() => movement.KeepInsideArena();

        // El stick va en pantalla (x derecha, y arriba) y la camara mira de frente: arriba = hacia el fondo (+Z).
        private bool TryManualMove()
        {
            if (moveInput == null || intentController == null || HasSurrendered) return false;

            Vector2 stick = moveInput.action.ReadValue<Vector2>();
            if (stick.sqrMagnitude < ManualDeadZone * ManualDeadZone) return false;

            // Bloqueando con el escudo no se puede caminar: se queda plantado hasta que termina la guardia.
            if (combat.IsDefending)
            {
                movement.Stop();
                return true;
            }

            movement.MoveInDirection(new Vector3(stick.x, 0f, stick.y), stick.magnitude);
            return true;
        }

        private void TickBehaviour()
        {
            // Los tiempos de espera corren aunque el combate esté en pausa;
            // si no, los botones quedaban bloqueados durante el cartel del tutorial.
            if (!IsDead)
            {
                combat.Tick(Time.deltaTime);
                movement.SpeedMultiplier = (combat.IsFrenzied ? frenzyMoveMultiplier : 1f) * SlowMultiplier;
                combat.SlowMultiplier = SlowMultiplier;
                if (bodyAnimator != null) bodyAnimator.speed = SlowMultiplier;
                ShowFrenzyTint(combat.IsFrenzied);
            }

            if (!combatEnabled)
            {
                // Practica de movimiento del tutorial: camina con el joystick aunque el combate no arranco.
                if (FreeWalk && !IsDead && !TryManualMove())
                    movement.Stop();
                return;
            }

            if (IsDead)
            {
                // "¿Estoy muerto?" -> ActionDie
                // limpie el cuerpo.
                Blackboard.Set("target", target);
                Blackboard.Set("self", this);
                behaviorTreeRoot.Tick(Blackboard);
                return;
            }

            if (combat.IsStunned || Frozen)
            {
                SetColor(Color.white);
                movement.Stop();
                return;
            }

            // Control hibrido: mientras el jugador mueve el joystick (o WASD), camina hacia donde apunta;
            // al soltarlo, la IA sigue peleando sola como siempre.
            if (TryManualMove()) return;

            Blackboard.Set("target", target);
            Blackboard.Set("self", this);
            behaviorTreeRoot.Tick(Blackboard);
        }

        private Node BuildTree()
        {
            return new Selector("Root",
                new QuestionNode("¿Estoy muerto?", AmIDead,
                    onTrue: new ActionNode("Morir", ActionDie)),
                new QuestionNode("¿Consigna de Rendirse?", WantsToSurrender,
                    onTrue: new ActionNode("Rendirse", ActionSurrender)),
                new QuestionNode("¿Enemigo muerto?", IsTargetDead,
                    onTrue: new ActionNode("Victoria", ActionVictory)),
                new ActionNode("Aplicar consigna Atacar", ApplyAttackIntent),
                new ActionNode("Aplicar consigna Defender", ApplyDefendIntent),
                new QuestionNode("¿En guardia?", IsDefending,
                    onTrue: new ActionNode("Defender", ActionHoldGuard)),
                new Sequence("Secuencia Ataque",
                    new QuestionNode("¿En rango de ataque?", IsTargetInAttackRange,
                        onTrue: new ActionNode("CheckOK", (bb) => NodeState.Success)),
                    new ActionNode("Atacar", ActionAttack)
                ),
                new QuestionNode("¿En rango de detección?", IsTargetInDetectionRange,
                    onTrue: new ActionNode("Perseguir", ActionChase)),
                new ActionNode("Patrullar", ActionPatrol)
            );
        }

        //Condiciones
        private bool AmIDead(Blackboard bb) => IsDead;

        private bool WantsToSurrender(Blackboard bb)
            => intentHandler.HasController && intentHandler.TryConsume(PlayerIntent.Surrender);

        private bool IsTargetDead(Blackboard bb)
            => cachedTargetNPC != null && cachedTargetNPC.IsDead;

        private bool IsTargetInAttackRange(Blackboard bb)
        {
            if (target == null) return false;
            return Vector3.Distance(transform.position, target.position) <= attackRange;
        }

        private bool IsTargetInDetectionRange(Blackboard bb)
        {
            if (target == null) return false;
            return Vector3.Distance(transform.position, target.position) <= detectionRange;
        }

        private bool IsDefending(Blackboard bb) => combat.IsDefending;

        // Acciones
        private NodeState ActionAttack(Blackboard bb)
        {
            SetColor(Color.red);
            movement.Stop();

            if (combat.IsOnCooldown) return NodeState.Running;
            if (cachedTargetNPC == null) return NodeState.Failure;

            float damage = combat.RollDamage();
            cachedTargetNPC.TakeDamage(damage, gladiatorName, transform.position, this);
            combat.RegisterAttack();
            animator.PlayAttack();

            if (IsNewAction("Attack"))
                Log($">>> GOLPE a {cachedTargetNPC.gladiatorName}! Daño: {damage} | HP enemigo: {cachedTargetNPC.CurrentHP}/{cachedTargetNPC.maxHP}");
            return NodeState.Success;
        }

        private NodeState ActionChase(Blackboard bb)
        {
            SetColor(new Color(1f, 0.5f, 0f));
            if (target == null) return NodeState.Failure;

            // El texto se arma solo si de verdad se va a loguear: antes se construia un string nuevo
            // cada frame (aunque despues se descartara) y esa basura le hacia saltar al GC.
            if (IsNewAction("Chase"))
                Log($"Persiguiendo enemigo... distancia: {Vector3.Distance(transform.position, target.position):F1}m");
            movement.MoveToward(target.position, target);
            return NodeState.Running;
        }

        private NodeState ActionPatrol(Blackboard bb)
        {
            SetColor(Color.green);
            if (target == null)
            {
                movement.Stop();
                LogAction("Patrol", "Patrullando, sin objetivo asignado...");
                return NodeState.Running;
            }

            if (IsNewAction("Patrol"))
                Log($"Buscando enemigo... distancia: {Vector3.Distance(transform.position, target.position):F1}m");
            movement.MoveToward(target.position, target);
            return NodeState.Running;
        }

        private NodeState ActionDie(Blackboard bb)
        {
            SetColor(Color.gray);
            movement.Stop();
            LogAction("Dead", "MUERTO.");

            if (!corpseCleanupDone)
            {
                corpseCleanupDone = true;
                animator.PlayDeath();

                // El cuerpo deja de chocar al instante (no estorba al resto) y queda en la arena para
                // que se vea la animación Dead, hasta que quien lo creó lo devuelve (CombatStarter -> pool).
                SetPhysicalBodyEnabled(false);
                EventManager.Raise(new GladiatorDiedEvent(this));
            }

            return NodeState.Success;
        }

        private NodeState ActionVictory(Blackboard bb)
        {
            SetColor(Color.yellow);
            movement.Stop();
            LogAction("Victory", "VICTORIA! Enemigo derrotado.");
            return NodeState.Success;
        }

        private NodeState ActionSurrender(Blackboard bb)
        {
            SetColor(Color.blue);
            movement.Stop();
            bool firstTime = !HasSurrendered;
            HasSurrendered = true;

            if (IsNewAction("Surrender"))
                Log($"{gladiatorName} se rinde! {cachedTargetNPC?.gladiatorName ?? "El rival"} gana el combate.");
            ShowFeedback("¡Me rindo!", Color.white);

            SetCombatEnabled(false);
            cachedTargetNPC?.SetCombatEnabled(false);

            if (firstTime)
                EventManager.Raise(new GladiatorSurrenderedEvent(this));

            return NodeState.Success;
        }

        // Mientras dura la espera entre ordenes no se consume la consigna: antes se tiraba
        // sin hacer nada y el jugador sentia que el gladiador lo ignoraba.
        private NodeState ApplyAttackIntent(Blackboard bb)
        {
            if (combat.CanReceiveOrder && intentHandler.TryConsume(PlayerIntent.Attack)
                && combat.TryRedoubleAttack(frenzySeconds, frenzyAttackMultiplier))
            {
                if (IsNewAction("Intent"))
                    Log($"{gladiatorName} redobla el ataque por orden del jugador!");
                ShowFeedback("¡A la carga!", new Color(1f, 0.45f, 0.3f));
            }

            return NodeState.Failure;
        }

        private NodeState ApplyDefendIntent(Blackboard bb)
        {
            if (combat.CanReceiveOrder && intentHandler.TryConsume(PlayerIntent.Defend)
                && combat.TryDefend(guardSeconds + guardLevel * GuardBonusPerLevel))
            {
                if (IsNewAction("Intent"))
                    Log($"{gladiatorName} se pone en guardia por orden del jugador!");
                ShowFeedback("¡En guardia!", new Color(0.4f, 0.85f, 1f));
            }

            return NodeState.Failure;
        }

        private NodeState ActionHoldGuard(Blackboard bb)
        {
            SetColor(Color.cyan);
            movement.Stop();
            return NodeState.Running;
        }

        public void Startle(Vector3 sourcePosition)
        {
            if (IsDead) return;
            movement.ApplyKnockback(sourcePosition);
            combat.ApplyStagger();
        }

        //  Daño
        public void TakeDamage(float damage, string attackerName, Vector3 attackerPosition, GladiatorNPC attacker = null)
        {
            if (IsDead) return;

            if (invulnerable)
            {
                SoundManager.Play(SoundId.SwordHit);
                Flinch(attackerPosition);
                return;
            }

            if (combat.IsDefending)
            {
                // Parry: el golpe no hace daño, el ATACANTE es quien recibe el empujón.
                Log($"Paró el golpe de {attackerName}!");
                SoundManager.Play(SoundId.ShieldBlock);
                ShowFeedback("¡Bloqueó!", new Color(0.4f, 0.85f, 1f));
                attacker?.Startle(transform.position);
                return;
            }

            CurrentHP = Mathf.Max(0f, CurrentHP - damage);
            Log($"Recibió {damage} daño de {attackerName}. HP: {CurrentHP}/{maxHP}");
            EventManager.Raise(new GladiatorHitEvent(this, attackerPosition, IsDead, attacker));

            if (IsDead)
            {
                Log("HA CAÍDO EN COMBATE!");
                SoundManager.Play(SoundId.KillingBlow);
                movement.ApplyKnockback(attackerPosition);
                return;
            }

            SoundManager.Play(HitSoundFrom(attacker));
            Flinch(attackerPosition);
        }

        // Las gorgonas pegan con latigo: su golpe suena distinto al de una espada.
        private static SoundId HitSoundFrom(GladiatorNPC attacker)
            => attacker != null && GladiatorSkins.MonsterGroup(attacker.SkinIndex) == "Gorgona"
                ? SoundId.LatigoGorgona
                : SoundId.SwordHit;

        // Daño de veneno: baja la vida sin empujón ni animación de golpe (no es un espadazo).
        // El escudo no lo para. Si lo mata, el árbol de comportamiento se encarga de la muerte como siempre.
        public void TakePoisonDamage(float damage)
        {
            if (IsDead || invulnerable) return;

            CurrentHP = Mathf.Max(0f, CurrentHP - damage);
            ShowFeedback($"-{damage:0}", new Color(0.45f, 1f, 0.35f));
            if (IsDead)
            {
                Log("Murió envenenado.");
                EventManager.Raise(new GladiatorHitEvent(this, transform.position, true));
            }
        }

        // Reacción a un golpe que no lo mata: empujón, aturdimiento y animación Hurt.
        private void Flinch(Vector3 attackerPosition)
        {
            movement.ApplyKnockback(attackerPosition);
            combat.ApplyStagger();
            animator.PlayHurt();
        }

        //  Animación

        // Estados continuos (Idle/Walk, Block mientras dure la guardia) y orientación.
        // Attack, Hurt y Dead son instantáneos: los disparan las acciones que los causan.
        private void UpdateAnimation()
        {
            if (IsDead) return;

            animator.UpdateLocomotion(rb.linearVelocity);
            animator.SetGuarding(combat.IsDefending);

            // Caminando, mira hacia donde va (asi no camina de espaldas). Quieto, atacando, defendiendo o
            // empujado por un golpe, mira al rival.
            float vx = rb.linearVelocity.x;
            bool walking = Mathf.Abs(vx) > WalkFacingSpeed && !combat.IsStunned && !combat.IsDefending;
            if (walking)
                animator.FaceDirection(vx);
            else if (target != null)
                animator.FaceTowards(transform.position, target.position);
        }

        // Al morir el cuerpo deja de chocar y queda clavado en el lugar; al reusarlo vuelve a la normalidad.
        private void SetPhysicalBodyEnabled(bool enabled)
        {
            foreach (var bodyCollider in bodyColliders)
                bodyCollider.enabled = enabled;

            rb.constraints = enabled ? RigidbodyConstraints.FreezeRotation : RigidbodyConstraints.FreezeAll;
        }

        //  Utilidades

        // true solo la primera vez que se entra a esta accion (para no repetir el mismo log cada frame).
        private bool IsNewAction(string action)
        {
            if (lastAction == action) return false;
            lastAction = action;
            return true;
        }

        private void LogAction(string action, string message)
        {
            if (IsNewAction(action))
                Log(message);
        }

        // Solo existe en el Editor y en Development Builds: en el build final para el celular
        // el compilador borra estas llamadas (y el armado de sus textos), que en mobile son caras.
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        private void Log(string message) => Debug.Log($"[{gladiatorName}] {message}");

        // Color de debug del estado (rojo atacando, verde patrullando...) sobre la forma básica del gladiador.
        // En los prefabs esa forma está apagada: si se reactiva su MeshRenderer, vuelven a verse.
        private void SetColor(Color c)
        {
            if (!IsBodyShapeVisible || (hasColor && currentColor == c)) return;
            currentColor = c;
            hasColor = true;
            bodyRenderer.material.color = c;
        }

        private bool IsBodyShapeVisible =>
            bodyRenderer != null && bodyRenderer.enabled && bodyRenderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly;

        // Tiñe el dibujo mientras dura el bufo de ataque, para que se note.
        private void ShowFrenzyTint(bool on)
        {
            if (frenzyTinted == on || CharacterSprite == null) return;
            frenzyTinted = on;
            CharacterSprite.color = on ? frenzyTint : Color.white;
        }

        private void ShowFeedback(string message, Color color)
            => FloatingText.Spawn(transform.position + Vector3.up * feedbackHeight, message, color);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, detectionRange);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, attackRange);
        }
    }
}
