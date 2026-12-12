using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

// Batalha online: todos os computadores rodam o mesmo GameManager, com a mesma semente de sorteio,
// e trocam so as jogadas. Cada jogada passa pelo servidor (ate a propria) e e aplicada na mesma ordem em todos.
public class NetBattle : MonoBehaviourPunCallbacks, IOnEventCallback
{
    public enum Kind { Start, Play, Return, Ready, ForceEnd, Relic, Check }

    const byte EventCode = 1;
    const string LoadedKey = "carregou"; // jogador: semente da partida que ja carregou

    GameManager game;
    int[] seatActors;
    int seed;
    Action startBattle;
    bool started;
    bool startSent;
    int forcedEpoch = -1;

    readonly Queue<int[]> pending = new();
    readonly HashSet<(int epoch, int seat)> coveredAbsent = new();
    readonly Dictionary<int, int> localChecks = new();
    readonly Dictionary<int, int> masterChecks = new();

    // Verdadeiro enquanto aplica uma jogada recebida (o GameManager entao executa em vez de reenviar).
    public bool Applying { get; private set; }

    public void Init(GameManager manager, int[] actors, int matchSeed, Action start)
    {
        game = manager;
        seatActors = actors;
        seed = matchSeed;
        startBattle = start;
        game.Net = this;
        game.Rng = new System.Random(seed);
        PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { LoadedKey, seed } });
        PhotonNetwork.IsMessageQueueRunning = true; // foi pausada antes de carregar a cena
    }

    public string[] SeatNames()
    {
        var names = new string[seatActors.Length];
        for (int i = 0; i < names.Length; i++)
            names[i] = PhotonNetwork.CurrentRoom != null
                       && PhotonNetwork.CurrentRoom.Players.TryGetValue(seatActors[i], out var p) ? p.NickName : "Saiu";
        return names;
    }

    public void Send(Kind kind, int seat, int a = 0, int b = 0, int c = 0, int d = 0) =>
        PhotonNetwork.RaiseEvent(EventCode, new[] { (int)kind, game.InputEpoch, seat, a, b, c, d },
            new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendReliable);

    // Fim do tempo: so o master decide.
    public void SendForceEnd()
    {
        if (!PhotonNetwork.IsMasterClient || forcedEpoch == game.InputEpoch) return;
        forcedEpoch = game.InputEpoch;
        Send(Kind.ForceEnd, -1);
    }

    // Comparado a cada turno para descobrir se os computadores saíram de sincronia.
    public void CheckState(int hash)
    {
        localChecks[game.InputEpoch] = hash;
        if (PhotonNetwork.IsMasterClient) Send(Kind.Check, -1, hash);
        Compare(game.InputEpoch);
    }

    void Compare(int epoch)
    {
        if (localChecks.TryGetValue(epoch, out int mine) && masterChecks.TryGetValue(epoch, out int theirs) && mine != theirs)
            Debug.LogError($"NetBattle: partida fora de sincronia no turno {epoch}");
    }

    public void OnEvent(EventData photonEvent)
    {
        if (photonEvent.Code != EventCode || game == null || photonEvent.CustomData is not int[] data || data.Length != 7) return;

        var kind = (Kind)data[0];
        int seat = data[2];
        bool fromMaster = PhotonNetwork.CurrentRoom != null && photonEvent.Sender == PhotonNetwork.CurrentRoom.MasterClientId;

        switch (kind)
        {
            case Kind.Start:
                if (!fromMaster || started) return;
                started = true;
                startBattle();
                return;
            case Kind.Check:
                if (!fromMaster) return;
                masterChecks[data[1]] = data[3];
                Compare(data[1]);
                return;
            case Kind.ForceEnd:
                if (!fromMaster) return;
                break;
            default:
                // Cada um so joga pela propria vaga; o master so cobre quem saiu.
                if (seat < 0 || seat >= seatActors.Length) return;
                bool covering = fromMaster && !InRoom(seatActors[seat]) && kind is Kind.Ready or Kind.Relic;
                if (photonEvent.Sender != seatActors[seat] && !covering) return;
                break;
        }
        pending.Enqueue(data);
    }

    void Update()
    {
        if (game == null) return;
        if (!started) { TryStart(); return; }

        // Jogada de um turno que este computador ainda nao alcancou espera na fila.
        while (pending.Count > 0 && pending.Peek()[1] <= game.InputEpoch)
        {
            var data = pending.Dequeue();
            if (data[1] == game.InputEpoch) Apply(data);
        }

        if (PhotonNetwork.IsMasterClient) CoverAbsent();
    }

    void TryStart()
    {
        if (startSent || !PhotonNetwork.IsMasterClient) return;
        foreach (var p in PhotonNetwork.PlayerList)
            if (!p.CustomProperties.TryGetValue(LoadedKey, out var v) || v is not int i || i != seed) return;
        startSent = true;
        Send(Kind.Start, -1);
    }

    // O GameManager valida a jogada de novo: se o turno ja mudou de fase, ela e descartada em todos igualmente.
    void Apply(int[] data)
    {
        int seat = data[2], a = data[3], b = data[4], c = data[5], d = data[6];
        Applying = true;
        try
        {
            switch ((Kind)data[0])
            {
                case Kind.Play:
                    if (a >= 0 && a < game.allCards.Count) game.PlayCard(seat, game.allCards[a], b, c, d);
                    break;
                case Kind.Return: game.ReturnCard(seat, a, b); break;
                case Kind.Ready: game.SetPlayerReady(seat, a == 1); break;
                case Kind.ForceEnd: game.ForceEndAllTurns(); break;
                case Kind.Relic:
                    if (a < 0) game.SelectRelic(seat, (RelicData)null);
                    else game.SelectRelic(seat, a);
                    break;
            }
        }
        finally { Applying = false; }
    }

    static bool InRoom(int actor) =>
        PhotonNetwork.CurrentRoom != null && PhotonNetwork.CurrentRoom.Players.ContainsKey(actor);

    // Quem saiu da sala nao trava a partida: passa a vez e pega a primeira reliquia.
    void CoverAbsent()
    {
        bool turn = game.Phase == GamePhase.PlayerTurn;
        if (!turn && game.Phase != GamePhase.RelicReward) return;

        for (int seat = 0; seat < seatActors.Length && seat < game.Players.Count; seat++)
        {
            if (InRoom(seatActors[seat]) || !coveredAbsent.Add((game.InputEpoch, seat))) continue;
            if (turn) Send(Kind.Ready, seat, 1);
            else Send(Kind.Relic, seat, 0);
        }
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        Debug.LogError("Photon: conexao perdida na batalha - " + cause);
        if (game != null) game.BackToMenu();
    }

    // Sair da cena por qualquer caminho tambem sai da sala.
    void OnDestroy()
    {
        PhotonNetwork.IsMessageQueueRunning = true;
        if (PhotonNetwork.InRoom) PhotonNetwork.LeaveRoom();
    }
}
