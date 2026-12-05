using System.Collections.Generic;

namespace GladiusAI
{
    // Lo que hace falta para entrar a pelear contra un Jefe Final (los numeros de cada jefe estan en EconomyConfig):
    // haber ganado varios contratos dificiles en la partida y que el gladiador elegido tenga bastante vida.
    public static class BossRequirements
    {
        // true si el gladiador elegido puede entrar; si no, "missing" dice que le falta (se muestra en la fila).
        public static bool AreMet(EconomyConfig.BossFight boss, int gladiatorIndex, out string missing)
        {
            var pending = new List<string>();

            int won = GladiatorRoster.HardContractsWon + RemoteTuning.BonusContratosDificiles;
            if (won < boss.hardContractsRequired)
                pending.Add($"Difíciles ganados {won}/{boss.hardContractsRequired}");

            float hp = GladiatorRoster.Slots[gladiatorIndex].maxHP;
            if (hp < boss.minHP)
                pending.Add($"Vida {hp:F0}/{boss.minHP:F0}");

            missing = string.Join("  ·  ", pending);
            return pending.Count == 0;
        }
    }
}
