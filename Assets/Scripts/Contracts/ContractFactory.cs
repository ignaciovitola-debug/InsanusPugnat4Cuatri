using System.Collections.Generic;
using UnityEngine;

namespace GladiusAI
{
    // Arma los combates que se ofrecen en la Ludus: uno por cada dificultad.
    public static class ContractFactory
    {
        // El combate contra un jefe: un solo rival (minotauro o gorgona) con su propia vida y dano.
        // La dificultad solo se usa como base; CombatStarter le pone al monstruo sus stats.
        public static CombatContract CreateBoss(EconomyConfig.BossFight boss, int playerLevel)
        {
            var difficulties = EconomyConfig.Instance.difficulties;
            return new CombatContract
            {
                difficulty = difficulties.Length > 0 ? difficulties[difficulties.Length - 1] : null,
                zoneScene = boss.zone.scene,
                zoneName = boss.zone.displayName,
                enemyCount = 1,
                reward = Mathf.RoundToInt(boss.reward * RemoteTuning.RewardMultiplier),
                levelMultiplier = ProgressionTables.EnemyScaleForLevel(playerLevel),
                title = boss.title,
                isBoss = true,
            };
        }

        // playerLevel es el nivel del gladiador elegido; sube la fuerza de los rivales.
        public static List<CombatContract> CreateAll(int playerLevel)
        {
            var config = EconomyConfig.Instance;
            var freeZones = new List<EconomyConfig.Zone>(config.zones);
            float levelMultiplier = ProgressionTables.EnemyScaleForLevel(playerLevel);
            var contracts = new List<CombatContract>();

            foreach (var difficulty in config.difficulties)
            {
                var zone = TakeRandomZone(freeZones, config.zones);
                contracts.Add(new CombatContract
                {
                    difficulty = difficulty,
                    zoneScene = zone.scene,
                    zoneName = zone.displayName,
                    enemyCount = difficulty.EnemyCount,
                    reward = Mathf.RoundToInt(difficulty.Reward() * RemoteTuning.RewardMultiplier),
                    levelMultiplier = levelMultiplier,
                });
            }
            return contracts;
        }

        // Saca una zona al azar sin repetir; si ya se usaron todas, vuelve a empezar.
        private static EconomyConfig.Zone TakeRandomZone(List<EconomyConfig.Zone> remaining, EconomyConfig.Zone[] all)
        {
            if (remaining.Count == 0)
                remaining.AddRange(all);

            int index = Random.Range(0, remaining.Count);
            var zone = remaining[index];
            remaining.RemoveAt(index);
            return zone;
        }
    }
}
