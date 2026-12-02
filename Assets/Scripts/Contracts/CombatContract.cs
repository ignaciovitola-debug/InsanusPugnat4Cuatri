namespace GladiusAI
{
    // Un combate elegido en la Ludus: zona, dificultad, rivales y premio.
    public class CombatContract
    {
        public DifficultyStrategy difficulty;
        public string zoneScene;
        public string zoneName;
        public int enemyCount;
        public int reward;
        public float levelMultiplier;
        // Titulo propio (ej. "Jefe Final"). Vacio = el nombre de la dificultad.
        public string title;
        public bool isBoss;

        public string Title => string.IsNullOrEmpty(title) ? difficulty.DisplayName : title;
    }

    // Guarda el contrato elegido mientras se pasa de la Ludus a la arena.
    public static class CombatSetup
    {
        public static CombatContract Current { get; set; }
    }
}
