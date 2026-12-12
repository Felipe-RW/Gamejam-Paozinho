public static class GameSession
{

    public static ClassData[] SeatClasses = new ClassData[4];
    public static int[] SeatDevices = { PlayerInputs.None, PlayerInputs.None, PlayerInputs.None, PlayerInputs.None };
    public static bool HasSelection;

    // Partida online (preenchido pela selecao de personagem, consumido pela batalha).
    public static bool Online;
    public static int[] SeatActors; // ActorNumber do Photon em cada vaga
    public static int Seed;
}
