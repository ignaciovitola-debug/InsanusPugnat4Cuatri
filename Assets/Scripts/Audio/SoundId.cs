namespace GladiusAI
{
    // Lista de todos los sonidos del juego, por nombre. 
    public enum SoundId
    {
        None = 0,

        // Combate
        SwordHit = 1,       // golpe que conecta
        ShieldBlock = 2,    // golpe parado con el escudo
        KillingBlow = 3,    // golpe que mata

        // Público
        CrowdCheer = 4,     // ganaste el combate
        CrowdBoo = 5,       // perdiste o te rendiste

        // Ambientes en loop
        ArenaCrowd = 6,     // público de fondo durante las peleas
        Rain = 7,           // lluvia (Menu y Ludus)
        DistantStadium = 8, // estadio de lejos (Menu y Ludus, junto con la lluvia)

        // Monstruos
        LatigoGorgona = 9,  // golpe de una gorgona (latigazo), en lugar de la espada

        // Musica en loop (va como una capa mas del fondo de cada escena, con el slider de Musica)
        MusicaIntro = 10,   // menu principal
        MusicaLudus = 11,   // Ludus
        MusicaCombate = 12, // arenas normales
        MusicaJefes = 13,   // arenas de los jefes (Minotauro y Gorgona)
    }
}
