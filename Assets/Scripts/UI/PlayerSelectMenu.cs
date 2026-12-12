using System.Linq;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Selecao de personagem. Numa sala do Photon cada jogador controla so a propria vaga e o master comeca;
// as escolhas viajam nas propriedades do jogador e o inicio numa propriedade da sala.
public class PlayerSelectMenu : MonoBehaviourPunCallbacks
{
    public PlayerSelectCard[] cards;
    public ClassData[] classes;
    public Button startButton;
    public Button closeButton;
    public string battleScene;
    [Tooltip("Cena do prologo/tutorial, tocada sempre antes da batalha (com opcao de pular). Vazio = sem prologo.")]
    public string prologueScene = "Prologo";

    const string ClassKey = "c";   // jogador: indice da classe (-1 = ainda nao entrou na vaga)
    const string ReadyKey = "k";   // jogador: confirmou
    const string StartKey = "ini"; // sala: classes na ordem das vagas
    const string ActorKey = "atr"; // sala: ActorNumber de cada vaga
    const string SeedKey = "sem";  // sala: semente dos sorteios da partida

    bool starting;
    bool online;
    bool clearCards;   // entrou numa sala nova: zera as vagas (depois do Start)
    bool dirty;        // a sala mudou: redesenha as vagas
    bool redrawing;    // nao publicar as mudancas feitas pelo proprio redesenho
    int mySeat = -1;
    TMP_Text status;
    Button[] kickButtons; // um por vaga, so o master ve
    int kickFocus = -1;  // vaga apontada pelo controle/teclado para expulsar

    // Chamado antes de criar/entrar numa sala: o Photon guarda as propriedades entre salas.
    public static void ResetChoice() => Publish(-1, false);

    static void Publish(int classIndex, bool ready) =>
        PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { ClassKey, classIndex }, { ReadyKey, ready } });

    static int ClassOf(Player p) => p.CustomProperties.TryGetValue(ClassKey, out var v) && v is int i ? i : -1;
    static bool IsReady(Player p) => p.CustomProperties.TryGetValue(ReadyKey, out var v) && v is bool b && b;

    void Start()
    {
        foreach (var card in cards)
        {
            card.Setup(classes);
            card.Changed += () => OnCardChanged(card);
            card.MouseJoinRequested += OnMouseJoin;
        }
        startButton.onClick.AddListener(OnStartClicked);
        UpdateStartButton();
    }

    // Sem isso o controle "clica" no ultimo botao selecionado pelo mouse.
    public override void OnEnable()
    {
        base.OnEnable();
        online = PhotonNetwork.InRoom;
        starting = false;
        clearCards = dirty = online;
        mySeat = -1;
        kickFocus = -1;
        PhotonNetwork.EnableCloseConnection = true; // sem isso o pedido de expulsao e ignorado
        if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = false;
    }

    public override void OnDisable()
    {
        base.OnDisable();
        if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = true;
    }

    void Update()
    {
        if (online) { UpdateOnline(); return; }
        if (starting) return;

        bool backed = false;
        foreach (var card in cards)
        {
            if (!card.Occupied) continue;
            int dev = card.Owner;

            if (PlayerInputs.Left(dev)) card.Move(-1);
            if (PlayerInputs.Right(dev)) card.Move(1);
            if (PlayerInputs.Cancel(dev)) { card.Back(); backed = true; continue; }

            if (PlayerInputs.Submit(dev))
            {
                if (card.Confirmed == null) card.ToggleConfirm();
                else if (startButton.interactable) { StartBattle(); return; }
            }
            else if (PlayerInputs.Start(dev) && startButton.interactable)
            {
                StartBattle();
                return;
            }
        }

        // Ninguem na mesa: B volta ao menu principal.
        if (!backed && closeButton != null && cards.All(c => !c.Occupied))
        {
            foreach (int dev in PlayerInputs.Devices())
                if (PlayerInputs.Cancel(dev)) { closeButton.onClick.Invoke(); return; }
        }

        foreach (int dev in PlayerInputs.Devices())
        {
            if (cards.Any(c => c.Owner == dev)) continue;
            if (!PlayerInputs.Submit(dev)) continue;

            var free = cards.FirstOrDefault(c => !c.Occupied);
            if (free == null) break;
            free.Join(dev);
        }
    }

    void UpdateOnline()
    {
        // Caiu a conexao (ou foi tirado da sala): volta ao menu.
        if (!PhotonNetwork.InRoom)
        {
            if (closeButton != null) closeButton.onClick.Invoke();
            return;
        }
        if (starting) return;
        if (dirty) Redraw();
        UpdateStartButton();
        UpdateKickButtons();
        if (mySeat < 0) return;

        var card = cards[mySeat];
        foreach (int dev in PlayerInputs.Devices())
        {
            if ((!card.Occupied || card.Owner == dev) && UpdateKickInput(dev)) return;
            if (!card.Occupied)
            {
                if (PlayerInputs.Submit(dev)) { card.Join(dev); return; }
                if (PlayerInputs.Cancel(dev) && closeButton != null) { closeButton.onClick.Invoke(); return; }
                continue;
            }
            if (card.Owner != dev) continue;

            if (PlayerInputs.Left(dev)) card.Move(-1);
            if (PlayerInputs.Right(dev)) card.Move(1);
            if (PlayerInputs.Cancel(dev)) { card.Back(); return; }
            if (PlayerInputs.Submit(dev))
            {
                if (card.Confirmed == null) card.ToggleConfirm();
                else StartOnline();
                return;
            }
            if (PlayerInputs.Start(dev)) { StartOnline(); return; }
        }
    }

    // ---------- Expulsar (master) ----------

    bool CanKick(int seat) => PhotonNetwork.IsMasterClient && seat != mySeat && seat < PhotonNetwork.PlayerList.Length;

    void Kick(int seat)
    {
        kickFocus = -1;
        if (starting || !CanKick(seat)) return;
        PhotonNetwork.CloseConnection(PhotonNetwork.PlayerList[seat]);
    }

    // Cima aponta para um jogador, esquerda/direita trocam, confirmar expulsa, baixo/cancelar saem.
    bool UpdateKickInput(int dev)
    {
        if (kickFocus < 0)
        {
            if (!PlayerInputs.Up(dev)) return false;
            kickFocus = NextKickable(-1, 1);
            return kickFocus >= 0;
        }
        if (PlayerInputs.Left(dev)) kickFocus = NextKickable(kickFocus, -1);
        else if (PlayerInputs.Right(dev)) kickFocus = NextKickable(kickFocus, 1);
        else if (PlayerInputs.Down(dev) || PlayerInputs.Cancel(dev)) kickFocus = -1;
        else if (PlayerInputs.Submit(dev)) Kick(kickFocus);
        return true; // apontando: nada mexe no seu quadro nem comeca a partida
    }

    int NextKickable(int from, int step)
    {
        for (int i = 1; i <= cards.Length; i++)
        {
            int seat = ((from + step * i) % cards.Length + cards.Length) % cards.Length;
            if (CanKick(seat)) return seat;
        }
        return -1;
    }

    void UpdateKickButtons()
    {
        if (kickButtons == null) kickButtons = cards.Select((card, seat) => CreateKickButton(card, seat)).ToArray();
        if (kickFocus >= 0 && !CanKick(kickFocus)) kickFocus = -1;
        for (int i = 0; i < kickButtons.Length; i++)
        {
            kickButtons[i].gameObject.SetActive(CanKick(i));
            kickButtons[i].transform.localScale = Vector3.one * (i == kickFocus ? 1.25f : 1f);
            kickButtons[i].image.color = i == kickFocus ? new Color(1f, 0.45f, 0.4f) : Color.white;
        }
    }

    // Copia o "X" de fechar para ter o mesmo visual.
    Button CreateKickButton(PlayerSelectCard card, int seat)
    {
        var button = Instantiate(closeButton, card.transform);
        button.name = "Expulsar";
        button.onClick = new Button.ButtonClickedEvent(); // descarta o "fechar" copiado
        button.onClick.AddListener(() => Kick(seat));

        // O quadro enfileira os filhos: o botao fica fora da fila, onde estariam as setas.
        var element = button.GetComponent<LayoutElement>();
        if (element == null) element = button.gameObject.AddComponent<LayoutElement>();
        element.ignoreLayout = true;
        var rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0, -150);
        rect.sizeDelta = new Vector2(230, 56);

        var label = button.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            label.font = card.nameText.font;
            label.fontSize = 20;
            label.text = "Expulsar";
            var labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
        }
        return button;
    }

    // Vaga = posicao na lista de jogadores (ordenada por ActorNumber, igual em todos os clientes).
    void Redraw()
    {
        dirty = false;
        redrawing = true;
        if (clearCards)
        {
            clearCards = false;
            foreach (var c in cards) c.Clear();
        }

        var players = PhotonNetwork.PlayerList;
        int seat = System.Array.FindIndex(players, p => p.IsLocal);
        if (seat >= cards.Length) seat = -1;

        int device = PlayerInputs.None, classIndex = 0;
        bool confirmed = false;
        if (mySeat >= 0 && seat != mySeat)
        {
            var old = cards[mySeat];
            device = old.Owner;
            classIndex = old.Index;
            confirmed = old.Confirmed != null;
            old.Clear();
        }

        for (int i = 0; i < cards.Length; i++)
        {
            if (i == seat) continue;
            if (i < players.Length)
                cards[i].ShowRemote(players[i].NickName, ClassOf(players[i]), IsReady(players[i]));
            else if (i < PhotonNetwork.CurrentRoom.MaxPlayers)
                cards[i].ShowUnavailable("Vaga livre", "Aguardando jogador");
            else
                cards[i].ShowUnavailable("Fechada", "");
        }

        if (seat >= 0)
        {
            var mine = cards[seat];
            if (seat != mySeat) mine.Clear(); // podia estar mostrando outro jogador
            mine.SetNick(PhotonNetwork.LocalPlayer.NickName);
            if (device != PlayerInputs.None) mine.Restore(device, classIndex, confirmed);
        }
        bool moved = seat != mySeat;
        mySeat = seat;
        redrawing = false;
        if (moved && seat >= 0) OnCardChanged(cards[seat]);
    }

    bool CanStart()
    {
        var players = PhotonNetwork.PlayerList;
        return players.Length >= 2 && players.All(p => IsReady(p) && ClassOf(p) >= 0 && ClassOf(p) < classes.Length);
    }

    // So o master: fecha a sala e grava as escolhas; todos (ele tambem) comecam ao receber.
    void StartOnline()
    {
        if (starting || !PhotonNetwork.IsMasterClient || !CanStart()) return;
        starting = true;

        var room = PhotonNetwork.CurrentRoom;
        room.IsOpen = false;
        room.IsVisible = false;
        var players = PhotonNetwork.PlayerList;
        room.SetCustomProperties(new Hashtable
        {
            { ActorKey, players.Select(p => p.ActorNumber).ToArray() },
            { StartKey, players.Select(ClassOf).ToArray() },
            { SeedKey, Random.Range(1, int.MaxValue) },
        });
    }

    public override void OnRoomPropertiesUpdate(Hashtable changed)
    {
        if (!changed.TryGetValue(StartKey, out var c) || !changed.TryGetValue(ActorKey, out var a)
            || !changed.TryGetValue(SeedKey, out var seed)) return;
        var chosen = (int[])c;
        var actors = (int[])a;
        int device = mySeat >= 0 ? cards[mySeat].Owner : PlayerInputs.None;

        System.Array.Clear(GameSession.SeatClasses, 0, GameSession.SeatClasses.Length);
        for (int i = 0; i < GameSession.SeatDevices.Length; i++)
        {
            bool used = i < chosen.Length;
            if (used) GameSession.SeatClasses[i] = classes[chosen[i]];
            GameSession.SeatDevices[i] = used && actors[i] == PhotonNetwork.LocalPlayer.ActorNumber
                ? device : used ? PlayerInputs.Remote : PlayerInputs.None;
        }

        starting = true;
        GameSession.HasSelection = true;
        GameSession.Online = true;
        GameSession.SeatActors = actors;
        GameSession.Seed = (int)seed;
        // Jogadas que chegarem durante o carregamento esperam ate a batalha estar pronta.
        PhotonNetwork.IsMessageQueueRunning = false;
        SceneManager.LoadScene(battleScene); // sem prologo: o tutorial e local, cada um andaria num ritmo
    }

    public override void OnPlayerEnteredRoom(Player player) => dirty = true;
    public override void OnPlayerLeftRoom(Player player) => dirty = true;
    public override void OnPlayerPropertiesUpdate(Player player, Hashtable changed) => dirty = true;

    void OnCardChanged(PlayerSelectCard card)
    {
        if (!online) { UpdateStartButton(); return; }
        if (redrawing) return; // o Redraw publica o estado final
        if (mySeat >= 0 && card == cards[mySeat])
            Publish(card.Occupied ? card.Index : -1, card.Confirmed != null);
    }

    void OnMouseJoin(PlayerSelectCard card)
    {
        if (online && (mySeat < 0 || card != cards[mySeat])) return;
        if (card.Occupied || cards.Any(c => c.Owner == PlayerInputs.KeyboardMouse)) return;
        card.Join(PlayerInputs.KeyboardMouse);
    }

    void UpdateStartButton()
    {
        if (online)
        {
            if (!PhotonNetwork.InRoom) return;
            bool master = PhotonNetwork.IsMasterClient;
            bool ready = CanStart();
            startButton.gameObject.SetActive(master);
            startButton.interactable = ready;
            ShowStatus(PhotonNetwork.CurrentRoom.PlayerCount < 2 ? "Aguardando outro jogador"
                : !ready
                ? $"{PhotonNetwork.CurrentRoom.PlayerCount}/{PhotonNetwork.CurrentRoom.MaxPlayers} - esperando todos confirmarem"
                : master ? "Todos prontos!" : "Aguardando o host comecar");
            if (master && PhotonNetwork.CurrentRoom.PlayerCount > 1) status.text += "  |  Cima: expulsar";
            return;
        }

        bool anyConfirmed = cards.Any(c => c.Confirmed != null);
        bool allReady = cards.All(c => !c.Occupied || c.Confirmed != null);
        startButton.interactable = anyConfirmed && allReady;
    }

    void ShowStatus(string message)
    {
        if (status == null)
        {
            var go = new GameObject("Status", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(transform, false);
            // O painel enfileira os filhos: sem isso o texto vira uma quinta vaga e empurra os quadros.
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rect = (RectTransform)go.transform;
            rect.anchoredPosition = new Vector2(0, -522); // abaixo do Start, fora da moldura
            rect.sizeDelta = new Vector2(1300, 40);
            status = go.AddComponent<TextMeshProUGUI>();
            status.font = cards[0].nameText.font;
            status.fontSize = 22;
            status.alignment = TextAlignmentOptions.Center;
            status.raycastTarget = false;
            TextStyle.Apply3D(status);
        }
        status.text = message;
    }

    void OnStartClicked()
    {
        if (online) { StartOnline(); return; }
        if (cards.Any(c => c.Owner == PlayerInputs.KeyboardMouse)) StartBattle();
    }

    void StartBattle()
    {
        if (starting) return;
        starting = true;

        System.Array.Clear(GameSession.SeatClasses, 0, GameSession.SeatClasses.Length);
        for (int i = 0; i < GameSession.SeatDevices.Length; i++) GameSession.SeatDevices[i] = PlayerInputs.None;

        int next = 0;
        foreach (var card in cards)
        {
            if (card.Confirmed == null || next >= GameSession.SeatClasses.Length) continue;
            GameSession.SeatClasses[next] = card.Confirmed;
            GameSession.SeatDevices[next] = card.Owner;
            next++;
        }

        GameSession.HasSelection = true;
        SceneManager.LoadScene(ShouldPlayPrologue() ? prologueScene : battleScene);
    }

    bool ShouldPlayPrologue()
    {
        if (string.IsNullOrEmpty(prologueScene)) return false;
        return Application.CanStreamedLevelBeLoaded(prologueScene); // false = cena fora do Build Settings
    }
}
