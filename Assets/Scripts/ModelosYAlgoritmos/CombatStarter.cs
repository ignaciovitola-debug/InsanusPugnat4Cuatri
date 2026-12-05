using UnityEngine;
using System.Collections;
using TMPro;
using UnityEngine.SceneManagement;

namespace GladiusAI
{
    // Maneja el flujo de un combate: crea a los gladiadores, las oleadas y el resultado.
    // El tutorial y los puntos de aparicion los resuelven TutorialFlow y SpawnPicker.
    public class CombatStarter : MonoBehaviour
    {
        [System.Serializable]
        public struct EnemyWave
        {
            public string label;
            public float maxHP;
            public float minDamage;
            public float maxDamage;
            public float attackCooldown;
            [Tooltip("Tipo de rival (Flyweight). Vacio en el tutorial.")]
            public EnemyArchetype archetype;

            [Header("Tutorial (opcional)")]
            [Tooltip("Botones de orden visibles en este combate. Nothing = todos.")]
            public OrderSet availableOrders;
            [Tooltip("Lo que dice el instructor antes de que arranque el combate.")]
            public DialogueLine[] introDialogue;
            [Tooltip("Si no es None, el combate espera a que toquen ese boton.")]
            public PlayerIntent requiredIntentToStart;
            [Tooltip("Cartel que se ve mientras se espera ese boton.")]
            [TextArea] public string tutorialHint;
            public bool invulnerable;
            [Tooltip("Boton resaltado durante toda la pelea.")]
            public PlayerIntent highlightDuringFight;
            [Tooltip("Lo que dice el instructor en medio del combate (pausa la pelea).")]
            public DialogueLine[] midFightDialogue;
            public float midFightDelaySeconds;
            [Tooltip("Cartel que queda despues del dialogo de mitad de pelea.")]
            [TextArea] public string midFightHint;
        }

        [Header("Factory")]
        [SerializeField] private GladiatorFactory factory;

        [Header("Puntos de spawn")]
        [SerializeField] private Transform playerSpawnPoint;
        [SerializeField] private Transform enemySpawnPoint;
        [SerializeField] private Transform enemySpawnPoint2;

        [Tooltip("Cuanto se corre el lugar de aparicion de cada punto (X costados, Z fondo).")]
        [SerializeField] private Vector2 spawnJitter = new Vector2(1.5f, 1.5f);

        [Header("Rivales monstruo (Arena del Jefe Final)")]
        [Tooltip("Grupo de monstruos de GladiatorSkins (ej. \"Minotauro\"): se pelea 1 vs 1 contra uno de ese grupo " +
                 "al azar. Vacio = rivales gladiadores, como siempre.")]
        [SerializeField] private string grupoMonstruos;

        private bool soloMonstruos => !string.IsNullOrEmpty(grupoMonstruos);

        [Header("Oleadas secuenciales (opcional, Nivel 1)")]
        [Tooltip("Si tiene elementos, los enemigos salen uno tras otro con estas stats.")]
        [SerializeField] private EnemyWave[] waves;

        [Header("Cuenta regresiva")]
        [SerializeField] private float countdownSeconds = 3f;
        [SerializeField] private TMP_Text countdownLabel;
        [Tooltip("Cartel aparte para los mensajes del tutorial.")]
        [SerializeField] private TMP_Text tutorialHintLabel;

        [Header("Consignas del jugador")]
        [SerializeField] private PlayerIntentController intentController;

        [Header("Tutorial (opcional, Nivel 1)")]
        [SerializeField] private TutorialDialogue dialogue;
        [Tooltip("En este orden: Ataca, Defiende, Rindete.")]
        [SerializeField] private GameObject[] orderButtons = new GameObject[0];
        [Tooltip("Lo que dice el instructor al entrar a la arena.")]
        [SerializeField] private DialogueLine[] levelIntroDialogue;
        [Tooltip("Practica de movimiento despues del dialogo de entrada: metros que hay que caminar con el " +
                 "joystick antes de seguir. 0 = sin practica.")]
        [SerializeField] private float movementPracticeDistance;
        [Tooltip("Cartel que se ve durante la practica de movimiento.")]
        [TextArea] [SerializeField] private string movementPracticeHint;
        [Tooltip("Lo que dice el instructor al terminar el nivel sin morir.")]
        [SerializeField] private DialogueLine[] levelOutroDialogue;

        [Header("Despues del combate")]
        [Tooltip("Escena que se carga unos segundos despues de terminar el combate.")]
        [SerializeField] private string nextSceneAfterCombat = "Menu";
        [SerializeField] private float delayBeforeNextScene = 2.5f;
        [Tooltip("Segundos entre un combate y el siguiente.")]
        [SerializeField] private float delayBetweenWaves = 1f;
        [Tooltip("Segundos que se muestra el titulo de cada combate.")]
        [SerializeField] private float waveTitleSeconds = 3f;
        [Tooltip("Solo en la Arena 2: ganar desbloquea al siguiente gladiador.")]
        [SerializeField] private bool grantsGladiatorUnlock;
        [Tooltip("Denarios que se ganan al vencer (0 = ninguno).")]
        [SerializeField] private int victoryReward;

        private GladiatorNPC player;
        private GladiatorNPC enemy;
        private GladiatorNPC enemy2;
        private bool singleEncounterEnded;
        private bool offerCoinsAd;
        private bool fightResolved;
        private GladiatorPool enemyPool;
        private SpawnPicker spawnPicker;
        private TutorialFlow tutorial;
        private BloodField blood;
        private CorpseField corpses;

        // True si el combate viene de un contrato elegido en la Ludus.
        private bool contractMode;

        private bool IsWaveMode => waves != null && waves.Length > 0;

        private void OnEnable()
        {
            EventManager.Subscribe<GladiatorDiedEvent>(OnGladiatorDied);
            EventManager.Subscribe<GladiatorSurrenderedEvent>(OnGladiatorSurrendered);
        }

        private void OnDisable()
        {
            EventManager.Unsubscribe<GladiatorDiedEvent>(OnGladiatorDied);
            EventManager.Unsubscribe<GladiatorSurrenderedEvent>(OnGladiatorSurrendered);

            // La sangre se guarda al irse de la arena (por fin de combate o por salir desde la pausa).
            if (blood != null)
            {
                blood.Dispose();
                blood = null;
                EventManager.Raise(new SaveRequestedEvent());
            }
        }

        private void Start()
        {
            enemyPool = new GladiatorPool(factory, GladiatorKind.Enemy);
            spawnPicker = new SpawnPicker(spawnJitter);
            tutorial = new TutorialFlow(dialogue, tutorialHintLabel, orderButtons, intentController);
            // Sangre de combates anteriores en esta arena, y la que salpiquen los golpes de ahora.
            blood = new BloodField();
            // Cuerpos de combates anteriores en esta arena (se limpian cada 3 combates) y los que caigan ahora.
            corpses = new CorpseField(factory != null ? factory.GetPrefab(GladiatorKind.Enemy) : null);

            if (!IsWaveMode && CombatSetup.Current != null)
                BuildWavesFromContract(CombatSetup.Current);

            if (IsWaveMode)
                StartCoroutine(RunWaveSequence());
            else
                StartSingleEncounter();
        }

        // Arma una oleada por rival: arquetipo al azar y stats que decide la dificultad (Strategy).
        private void BuildWavesFromContract(CombatContract contract)
        {
            // Contra los monstruos siempre es un solo rival.
            int enemyCount = soloMonstruos ? 1 : contract.enemyCount;
            waves = new EnemyWave[enemyCount];
            EnemyArchetype previous = null;

            for (int i = 0; i < waves.Length; i++)
            {
                var archetype = PickArchetype(previous);
                previous = archetype;

                var stats = contract.difficulty.Scale(archetype.BaseStats, contract.levelMultiplier);
                string title = enemyCount == 1 ? contract.Title : $"Rival {i + 1} de {enemyCount}";

                waves[i] = new EnemyWave
                {
                    label = $"{title}: {archetype.DisplayName}",
                    archetype = archetype,
                    maxHP = stats.maxHP,
                    minDamage = stats.minDamage,
                    maxDamage = stats.maxDamage,
                    attackCooldown = stats.attackCooldown,
                };
            }
            contractMode = true;
        }

        // Elige un arquetipo al azar, sin repetir el del rival anterior.
        private static EnemyArchetype PickArchetype(EnemyArchetype previous)
        {
            var all = EconomyConfig.Instance.archetypes;
            if (all.Length == 0)
            {
                Debug.LogWarning("EconomyConfig no tiene arquetipos: se usa uno por defecto.");
                return ScriptableObject.CreateInstance<EnemyArchetype>();
            }

            var pick = all[Random.Range(0, all.Length)];
            if (pick == previous && all.Length > 1)
                pick = all[(System.Array.IndexOf(all, pick) + 1) % all.Length];
            return pick;
        }

        // El aspecto sale del arquetipo; si es igual al del jugador o no tiene, se sortea otro.
        // En la arena de los monstruos se sortea entre ellos.
        private int ChooseEnemySkin(EnemyWave wave)
        {
            if (soloMonstruos) return GladiatorSkins.RandomMonsterIndex(grupoMonstruos);

            int playerSkin = GladiatorRoster.GetSelected().skin;
            bool usable = wave.archetype != null && wave.archetype.SkinIndex >= 0 && wave.archetype.SkinIndex != playerSkin;
            return usable ? wave.archetype.SkinIndex : GladiatorSkins.RandomIndex(playerSkin);
        }

        private void StartSingleEncounter()
        {
            var selected = GladiatorRoster.GetSelected();
            player = factory.Create(GladiatorKind.Player, spawnPicker.Pick(playerSpawnPoint), Quaternion.identity);
            if (player != null)
            {
                player.ConfigureStats(selected.maxHP + RemoteTuning.BonusVidaGladiador, selected.minDamage + RemoteTuning.BonusDanioGladiador, selected.maxDamage + RemoteTuning.BonusDanioGladiador, selected.attackCooldown);
                player.ApplySkin(selected.skin);
            }

            int enemySkin = soloMonstruos ? GladiatorSkins.RandomMonsterIndex(grupoMonstruos) : GladiatorSkins.RandomIndex(selected.skin);
            enemy = enemyPool.Get(spawnPicker.Pick(enemySpawnPoint), Quaternion.identity);
            enemy?.ApplySkin(enemySkin);
            ApplyMonsterStats(enemy, enemySkin);

            if (player != null && enemy != null)
            {
                player.SetTarget(enemy.transform);
                enemy.SetTarget(player.transform);
            }

            // Contra un monstruo es 1 vs 1: no hay segundo rival.
            if (enemySpawnPoint2 != null && !soloMonstruos)
            {
                enemy2 = enemyPool.Get(spawnPicker.Pick(enemySpawnPoint2), Quaternion.identity);
                enemy2?.ApplySkin(GladiatorSkins.RandomIndex(selected.skin));
                if (player != null && enemy2 != null)
                    enemy2.SetTarget(player.transform);
                enemy2?.SetCombatEnabled(false);
            }

            player?.SetIntentController(intentController);
            player?.SetGuardLevel(selected.guardLevel);

            player?.SetCombatEnabled(false);
            enemy?.SetCombatEnabled(false);

            AnnounceCombatants(selected.label, GladiatorSkins.MonsterName(enemySkin) ?? "Rival");
            StartCoroutine(RunCountdown(activateCombatAfter: true));
        }

        // Avisa quienes pelean para que se dibujen las barras de vida.
        private void AnnounceCombatants(string playerName, string enemyName)
            => EventManager.Raise(new CombatantsChangedEvent(player, enemy, enemy2, playerName, enemyName));

        // Los monstruos traen su propia vida y dano (GladiatorSkins), que suben con el nivel del gladiador
        // igual que los rivales de los contratos. Si el rival es un gladiador comun, no cambia nada.
        // Tambien le pone su poder especial (o se lo apaga si este rival no es un monstruo).
        private void ApplyMonsterStats(GladiatorNPC monster, int skinIndex)
        {
            if (monster == null) return;

            var power = GladiatorSkins.GetMonsterPower(skinIndex, out float powerInterval);
            MonsterPowers.Attach(monster, player, power, powerInterval);

            if (!GladiatorSkins.TryGetMonsterStats(skinIndex, out var stats)) return;
            float scale = ProgressionTables.EnemyScaleForLevel(GladiatorRoster.GetSelected().level);
            monster.ConfigureStats(stats.maxHP * scale, stats.minDamage * scale, stats.maxDamage * scale, stats.attackCooldown);
        }

        // "Dificil: Mirmillon" + "Minotauro" -> "Dificil: Minotauro".
        // "Jefe Final: Minotauro: Mirmillon" + "Minotauro Salvaje" -> "Jefe Final: Minotauro Salvaje".
        private static string WithEnemyName(string label, string enemyName)
        {
            if (string.IsNullOrEmpty(label)) return enemyName;
            int colon = label.IndexOf(':');
            return colon >= 0 ? label.Substring(0, colon + 1) + " " + enemyName : enemyName;
        }

        // "Rival 1 de 2: Mirmillon" -> "Mirmillon" (el nombre largo no entra al lado de la barra).
        private static string ShortName(string label)
        {
            if (string.IsNullOrEmpty(label)) return "Rival";
            int colon = label.LastIndexOf(':');
            return colon >= 0 ? label.Substring(colon + 1).Trim() : label;
        }

        private void OnGladiatorDied(GladiatorDiedEvent e)
        {
            GladiatorNPC fallen = e.gladiator;

            // El cuerpo queda en la arena para los próximos combates (rivales y tu gladiador).
            if (corpses != null && (fallen == player || fallen == enemy || fallen == enemy2))
                StartCoroutine(corpses.OnGladiatorDied(fallen));

            if (IsWaveMode)
            {
                if (fallen == player || fallen == enemy)
                    fightResolved = true;
                return;
            }

            // Cuando el primer enemigo cae, el jugador pasa a enfrentar al segundo.
            if (fallen == enemy && enemy2 != null && !enemy2.IsDead && player != null)
                player.SetTarget(enemy2.transform);

            if (fallen == enemy || fallen == enemy2)
                StartCoroutine(RetireEnemy(fallen, fallen.CorpseLifetime));

            EvaluateSingleEncounter();
        }

        private void OnGladiatorSurrendered(GladiatorSurrenderedEvent e)
        {
            if (e.gladiator != player) return;

            if (IsWaveMode)
                fightResolved = true;
            else
                EvaluateSingleEncounter();
        }

        // Se revisa cuando llega un evento de muerte o rendicion, no cada frame.
        private void EvaluateSingleEncounter()
        {
            if (singleEncounterEnded || player == null) return;

            if (player.IsDead)
            {
                singleEncounterEnded = true;
                GladiatorRoster.ResetSlotToBasic(GladiatorRoster.SelectedIndex);
                EndCombat(CombatResult.Defeat);
                return;
            }

            if (player.HasSurrendered)
            {
                singleEncounterEnded = true;
                EndCombat(CombatResult.Surrender);
                return;
            }

            bool enemyDefeated = enemy == null || enemy.IsDead;
            bool enemy2Defeated = enemy2 == null || enemy2.IsDead;
            if (enemyDefeated && enemy2Defeated)
            {
                singleEncounterEnded = true;
                EndCombat(CombatResult.Victory);
            }
        }

        // Publica el resultado por EventManager y agenda el cambio de escena.
        private void EndCombat(CombatResult result)
        {
            bool won = result == CombatResult.Victory;

            // Las oleadas sin contrato son el tutorial: al terminarlo no se vuelve a mostrar.
            if (IsWaveMode && !contractMode)
                GladiatorRoster.ArenaTutorialDone = true;

            if (won && grantsGladiatorUnlock)
                GladiatorRoster.UnlockNext();

            // Los contratos dificiles ganados cuentan para poder entrar al Jefe Final.
            var contract = CombatSetup.Current;
            if (won && contractMode && contract != null && !contract.isBoss && contract.difficulty is HardDifficulty)
                GladiatorRoster.AddHardContractWin();

            // El premio del contrato ya viene con el multiplicador remoto; el de la arena fija se lo aplica acá.
            int fixedReward = Mathf.RoundToInt(victoryReward * RemoteTuning.RewardMultiplier);
            int reward = won ? (contractMode ? CombatSetup.Current.reward : fixedReward) : 0;
            Denarii.Add(reward);
            CombatSetup.Current = null;

            // Si ganaste plata y el anuncio esta listo, antes de salir se te ofrece ver uno para ganar mas.
            offerCoinsAd = reward > 0 && AdsService.IsReady(AdSlot.Coins);

            SoundManager.Play(won ? SoundId.CrowdCheer : SoundId.CrowdBoo);
            GameSettings.Vibrate();
            EventManager.Raise(new CombatEndedEvent(result, reward));
            StartCoroutine(LoadNextSceneAfterDelay());
        }

        private IEnumerator LoadNextSceneAfterDelay()
        {
            yield return new WaitForSeconds(delayBeforeNextScene);
            if (offerCoinsAd)
                yield return PostCombatAdOffer.Offer();
            if (string.IsNullOrEmpty(nextSceneAfterCombat)) yield break;

            if (SceneFader.Instance != null)
            {
                SceneFader.Instance.FadeToScene(nextSceneAfterCombat);
            }
            else
            {
                Debug.LogWarning("No hay SceneFader activo (¿arrancaste el juego desde Splash?) -- cargando sin fundido.");
                SceneManager.LoadScene(nextSceneAfterCombat);
            }
        }

        private IEnumerator RunCountdown(bool activateCombatAfter)
        {
            float remaining = countdownSeconds;

            while (remaining > 0f)
            {
                if (countdownLabel != null)
                    countdownLabel.text = Mathf.CeilToInt(remaining).ToString();

                yield return null;
                remaining -= Time.deltaTime;
            }

            if (countdownLabel != null)
                countdownLabel.text = "¡FIGHT!";

            if (activateCombatAfter)
            {
                player?.SetCombatEnabled(true);
                enemy?.SetCombatEnabled(true);
                enemy2?.SetCombatEnabled(true);
                EventManager.Raise(new CombatStartedEvent());
            }

            yield return new WaitForSeconds(1f);

            if (countdownLabel != null)
                countdownLabel.gameObject.SetActive(false);
        }

        private IEnumerator RunWaveSequence()
        {
            player = factory.Create(GladiatorKind.Player, spawnPicker.Pick(playerSpawnPoint), Quaternion.identity);
            player?.ApplySkin(GladiatorRoster.GetSelected().skin);
            if (contractMode)
            {
                var selected = GladiatorRoster.GetSelected();
                player?.ConfigureStats(selected.maxHP + RemoteTuning.BonusVidaGladiador, selected.minDamage + RemoteTuning.BonusDanioGladiador, selected.maxDamage + RemoteTuning.BonusDanioGladiador, selected.attackCooldown);
                player?.SetGuardLevel(selected.guardLevel);
            }
            player?.SetIntentController(intentController);
            player?.SetCombatEnabled(false);

            yield return tutorial.PlayDialogue(levelIntroDialogue);
            if (movementPracticeDistance > 0f && !contractMode)
                yield return StartCoroutine(tutorial.WaitForMovement(player, movementPracticeHint, movementPracticeDistance));
            yield return StartCoroutine(RunCountdown(activateCombatAfter: false));

            for (int i = 0; i < waves.Length; i++)
            {
                // Si se rindio mientras se esperaba al proximo rival, el combate termina ahora.
                if (player != null && player.HasSurrendered)
                {
                    EndCombat(CombatResult.Surrender);
                    yield break;
                }

                EnemyWave wave = waves[i];
                tutorial.ShowAvailableOrders(wave.availableOrders);

                // Los dos esperan quietos en su punto hasta que arranca el combate.
                if (i > 0 && player != null)
                {
                    player.SetCombatEnabled(false);
                    player.TeleportTo(spawnPicker.Pick(playerSpawnPoint));
                    // En el tutorial se cura entre combates; en los contratos no.
                    if (!contractMode)
                        player.FullyHeal();
                }

                int enemySkin = ChooseEnemySkin(wave);
                string monster = GladiatorSkins.MonsterName(enemySkin);
                if (monster != null)
                    wave.label = WithEnemyName(wave.label, monster);

                enemy = enemyPool.Get(spawnPicker.Pick(enemySpawnPoint), Quaternion.identity);
                enemy?.ApplySkin(enemySkin);
                enemy?.SetCombatEnabled(false);
                enemy?.ApplyArchetype(wave.archetype, new CombatStats(wave.maxHP, wave.minDamage, wave.maxDamage, wave.attackCooldown));
                ApplyMonsterStats(enemy, enemySkin);
                enemy?.SetInvulnerable(wave.invulnerable);

                if (player != null && enemy != null)
                {
                    player.SetTarget(enemy.transform);
                    enemy.SetTarget(player.transform);
                }

                AnnounceCombatants(contractMode ? GladiatorRoster.GetSelected().label : "Tu Gladiador", ShortName(wave.label));
                yield return ShowWaveTitle(wave.label);
                yield return tutorial.PlayDialogue(wave.introDialogue);

                if (wave.requiredIntentToStart != PlayerIntent.None)
                    yield return StartCoroutine(tutorial.WaitForRequiredIntent(wave.requiredIntentToStart, wave.tutorialHint));

                fightResolved = false;
                SetGladiatorsFighting(true);
                tutorial.SetPromptHighlight(wave.highlightDuringFight);
                yield return RunFight(wave);
                tutorial.SetPromptHighlight(PlayerIntent.None);
                tutorial.HideHint();

                if (player == null || player.IsDead)
                {
                    GladiatorRoster.ResetSlotToBasic(contractMode ? GladiatorRoster.SelectedIndex : 0);
                    EndCombat(CombatResult.Defeat);
                    yield break;
                }

                if (player.HasSurrendered)
                {
                    yield return tutorial.PlayDialogue(levelOutroDialogue);
                    EndCombat(CombatResult.Surrender);
                    yield break;
                }

                // Entre combates el publico festeja y el cuerpo queda un rato antes de volver al pool.
                if (i < waves.Length - 1)
                {
                    SoundManager.Play(SoundId.CrowdCheer);
                    yield return RetireEnemy(enemy, delayBetweenWaves);
                }
            }

            yield return tutorial.PlayDialogue(levelOutroDialogue);
            EndCombat(CombatResult.Victory);
        }

        // Espera a que muera alguno o el jugador se rinda. Si hay dialogo de mitad de pelea, pausa y lo muestra.
        private IEnumerator RunFight(EnemyWave wave)
        {
            bool hasMidFightDialogue = wave.midFightDialogue != null && wave.midFightDialogue.Length > 0;
            float fightTime = 0f;

            // Tambien corta si el gladiador esta rendido, aunque se haya perdido el aviso.
            while (!fightResolved && enemy != null && player != null && !player.HasSurrendered)
            {
                if (hasMidFightDialogue && fightTime >= wave.midFightDelaySeconds)
                {
                    hasMidFightDialogue = false;
                    SetGladiatorsFighting(false);
                    yield return tutorial.PlayDialogue(wave.midFightDialogue);
                    tutorial.ShowHint(wave.midFightHint);
                    SetGladiatorsFighting(true);
                }

                fightTime += Time.deltaTime;
                yield return null;
            }
        }

        // Deja el cuerpo un rato en la arena y despues lo devuelve al pool.
        private IEnumerator RetireEnemy(GladiatorNPC fallen, float delay)
        {
            yield return new WaitForSeconds(delay);
            enemyPool.Release(fallen);
        }

        private void SetGladiatorsFighting(bool fighting)
        {
            player?.SetCombatEnabled(fighting);
            enemy?.SetCombatEnabled(fighting);
        }

        // Muestra el nombre del combate con los dos gladiadores quietos.
        private IEnumerator ShowWaveTitle(string title)
        {
            if (countdownLabel == null || string.IsNullOrEmpty(title)) yield break;

            countdownLabel.gameObject.SetActive(true);
            countdownLabel.text = title;
            yield return new WaitForSeconds(waveTitleSeconds);
            countdownLabel.gameObject.SetActive(false);
        }
    }
}
