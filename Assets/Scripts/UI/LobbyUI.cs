using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Painel de salas do Photon (nick, criar sala com 2 a 4 jogadores, ver salas criadas).
// Montado por codigo com os sprites que o Menu ja usa. Entrando numa sala, abre a selecao de personagem.
// Fica no objeto do MenuMeneger (sempre ativo) para nao perder os callbacks do Photon.
public partial class LobbyUI : MonoBehaviourPunCallbacks
{
    const string ChaveNick = "Nick";
    const int MinJogadores = 2;
    const int MaxJogadores = 4;

    readonly Dictionary<string, RoomInfo> salas = new();

    MenuMeneger menu;
    TMP_FontAsset fonte;
    Image botaoLargo;
    Image botaoQuadrado;
    Sprite molduraFatiada; // wide_button com borda, para esticar sem distorcer

    GameObject painel;
    GameObject abaCriar;
    GameObject abaSalas;
    RectTransform linhas;
    TMP_InputField campoNick;
    TMP_InputField campoSala;
    TMP_Text textoJogadores;
    TMP_Text textoStatus;
    TMP_Text semSalas;
    Button botaoVerCriar;
    Button botaoVerSalas;
    Button botaoCriar;
    Button botaoVoltar;

    int jogadores = MaxJogadores;
    bool pendente; // pedido de criar/entrar enviado, esperando resposta

    public GameObject Painel => painel;
    public bool Aberto => painel != null && painel.activeInHierarchy;
    public bool Digitando => campoNick != null && (campoNick.isFocused || campoSala.isFocused);

    static bool NoServidorDeSalas => PhotonNetwork.NetworkClientState is
        ClientState.ConnectedToMasterServer or ClientState.JoiningLobby or ClientState.JoinedLobby;

    public void Montar(MenuMeneger dono)
    {
        menu = dono;
        var selecao = FindAnyObjectByType<PlayerSelectMenu>(FindObjectsInactive.Include);
        var botaoDoMenu = menu.painelMenuPrincipal.GetComponentInChildren<Button>(true);
        botaoLargo = botaoDoMenu.GetComponent<Image>();
        botaoQuadrado = selecao.cards[0].arrowLeft.GetComponent<Image>();
        fonte = menu.painelMenuPrincipal.GetComponentInChildren<TMP_Text>(true).font;

        // Saindo da selecao de personagem, sai da sala tambem.
        if (selecao.closeButton != null)
            selecao.closeButton.onClick.AddListener(() => { if (PhotonNetwork.InRoom) PhotonNetwork.LeaveRoom(); });

        var largo = botaoLargo.sprite;
        molduraFatiada = Sprite.Create(largo.texture, largo.rect, new Vector2(0.5f, 0.5f), largo.pixelsPerUnit,
            0, SpriteMeshType.FullRect, new Vector4(52, 52, 52, 44));
        Construir(selecao.GetComponent<Image>());
        painel.SetActive(false);
    }

    public void Abrir()
    {
        pendente = false;
        painel.SetActive(true);
        MostrarAba(false);
        textoStatus.text = string.IsNullOrEmpty(PhotonNetwork.CloudRegion)
            ? "" : "Regiao: " + PhotonNetwork.CloudRegion.Replace("/*", "");
        EntrarNoLobby();
    }

    public void Voltar()
    {
        if (FecharTeclado()) return;
        if (pendente) return;
        // Na lista, voltar leva ao formulario de criar; so dali sai para o menu.
        if (abaSalas.activeSelf) { MostrarAba(false); return; }
        Fechar();
        menu.painelMenuPrincipal.SetActive(true);
    }

    void Fechar()
    {
        FecharTeclado();
        if (EventSystem.current != null)
        {
            EventSystem.current.sendNavigationEvents = true;
            EventSystem.current.SetSelectedGameObject(null);
        }
        painel.SetActive(false);
    }

    // So dentro do lobby o Photon manda a lista de salas.
    void EntrarNoLobby()
    {
        if (PhotonNetwork.NetworkClientState == ClientState.ConnectedToMasterServer) PhotonNetwork.JoinLobby();
    }

    void Update()
    {
        if (!Aberto) return;

        // Enquanto digita, W/A/S/D nao podem pular de um campo para outro.
        var es = EventSystem.current;
        if (es != null) es.sendNavigationEvents = !Digitando;

        bool livre = !pendente && NoServidorDeSalas;
        botaoCriar.interactable = livre;
        botaoVoltar.interactable = !pendente;
        foreach (var botao in linhas.GetComponentsInChildren<Button>())
            botao.interactable = livre && botao.name == "Aberta";
    }

    bool DefinirNick()
    {
        var nick = campoNick.text.Trim();
        if (nick.Length == 0)
        {
            textoStatus.text = "Digite um nickname";
            return false;
        }
        PhotonNetwork.NickName = nick;
        PlayerPrefs.SetString(ChaveNick, nick);
        PlayerSelectMenu.ResetChoice();
        return true;
    }

    void CriarSala()
    {
        if (!DefinirNick()) return;
        var nome = campoSala.text.Trim();
        if (nome.Length == 0) nome = "Sala de " + PhotonNetwork.NickName;

        Pedir("Criando sala...", PhotonNetwork.CreateRoom(nome, new RoomOptions { MaxPlayers = jogadores }));
    }

    void EntrarNaSala(string nome)
    {
        if (!DefinirNick()) return;
        Pedir("Entrando...", PhotonNetwork.JoinRoom(nome));
    }

    void Pedir(string mensagem, bool enviado)
    {
        pendente = enviado;
        textoStatus.text = enviado ? mensagem : "Sem conexao, tente de novo";
    }

    public override void OnConnectedToMaster()
    {
        if (Aberto) EntrarNoLobby();
    }

    public override void OnJoinedLobby() => LimparSalas();
    public override void OnLeftLobby() => LimparSalas();

    // O Photon manda so o que mudou, nao a lista inteira.
    public override void OnRoomListUpdate(List<RoomInfo> mudancas)
    {
        foreach (var sala in mudancas)
        {
            if (sala.RemovedFromList) salas.Remove(sala.Name);
            else salas[sala.Name] = sala;
        }
        DesenharSalas();
    }

    public override void OnJoinedRoom()
    {
        LimparSalas();
        if (!Aberto) return;
        pendente = false;
        Fechar();
        menu.aoConectar.Invoke();
    }

    public override void OnCreateRoomFailed(short codigo, string mensagem)
    {
        pendente = false;
        textoStatus.text = codigo == ErrorCode.GameIdAlreadyExists
            ? "Ja existe uma sala com esse nome" : "Nao foi possivel criar a sala";
        Debug.LogWarning($"Photon: criar sala falhou ({codigo}) {mensagem}");
    }

    public override void OnJoinRoomFailed(short codigo, string mensagem)
    {
        pendente = false;
        textoStatus.text = codigo == ErrorCode.GameFull ? "Sala cheia" : "Nao foi possivel entrar na sala";
        Debug.LogWarning($"Photon: entrar na sala falhou ({codigo}) {mensagem}");
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        LimparSalas();
        pendente = false;
        if (!Aberto) return;
        Debug.LogError("Photon: conexao perdida - " + cause);
        Fechar();
        menu.FalhaNaConexao(cause.ToString());
    }

    void LimparSalas()
    {
        salas.Clear();
        DesenharSalas();
    }

    void DesenharSalas()
    {
        if (linhas == null) return;
        foreach (Transform linha in linhas)
        {
            linha.gameObject.SetActive(false); // Destroy so vale no fim do frame
            Destroy(linha.gameObject);
        }

        foreach (var sala in salas.Values)
        {
            var nome = sala.Name;
            bool aberta = sala.IsOpen && sala.PlayerCount < sala.MaxPlayers;
            var botao = Botao(linhas, $"{nome}   {sala.PlayerCount}/{sala.MaxPlayers}", botaoLargo,
                Vector2.zero, new Vector2(900, 90), () => EntrarNaSala(nome));
            Fatiar(botao.image);
            botao.name = aberta ? "Aberta" : "Cheia";
            botao.interactable = aberta;
        }
        semSalas.gameObject.SetActive(salas.Count == 0);
    }

    void MostrarAba(bool verSalas)
    {
        abaCriar.SetActive(!verSalas);
        abaSalas.SetActive(verSalas);
        // Aba atual em dourado (cinza parecia botao desativado).
        var atual = new Color(1f, 0.85f, 0.45f);
        botaoVerCriar.image.color = verSalas ? Color.white : atual;
        botaoVerSalas.image.color = verSalas ? atual : Color.white;
    }

    void MudarJogadores(int passo)
    {
        jogadores = Mathf.Clamp(jogadores + passo, MinJogadores, MaxJogadores);
        textoJogadores.text = jogadores.ToString();
    }

    // ---------- montagem ----------

    void Construir(Image moldura)
    {
        painel = Caixa("Painel_Lobby", menu.painelMenuPrincipal.transform.parent, Vector2.zero, Vector2.zero).gameObject;
        var tela = (RectTransform)painel.transform;
        tela.anchorMin = Vector2.zero;
        tela.anchorMax = Vector2.one;

        var quadro = Caixa("Moldura", painel.transform, new Vector2(0, 50), new Vector2(1800, 880)).gameObject.AddComponent<Image>();
        quadro.sprite = moldura.sprite;
        quadro.color = moldura.color;
        var q = quadro.transform;

        Texto(q, "Salas online", new Vector2(0, 265), new Vector2(900, 70), 48);

        Texto(q, "Nickname", new Vector2(-420, 175), new Vector2(420, 60), 30);
        campoNick = Campo(q, new Vector2(180, 175), 12, "Seu nick");
        campoNick.text = PlayerPrefs.GetString(ChaveNick, "Jogador" + Random.Range(100, 1000));
        LigarTeclado(campoNick);

        botaoVerCriar = Botao(q, "Criar sala", botaoLargo, new Vector2(-230, 75), new Vector2(385, 110), () => MostrarAba(false));
        botaoVerSalas = Botao(q, "Ver salas", botaoLargo, new Vector2(230, 75), new Vector2(385, 110), () => MostrarAba(true));

        abaCriar = Caixa("Aba_Criar", q, Vector2.zero, Vector2.zero).gameObject;
        var c = abaCriar.transform;
        Texto(c, "Nome da sala", new Vector2(-420, -30), new Vector2(420, 60), 30);
        campoSala = Campo(c, new Vector2(180, -30), 16, "Nome da sala");
        LigarTeclado(campoSala);
        Texto(c, "Jogadores", new Vector2(-420, -125), new Vector2(420, 60), 30);
        Botao(c, "<", botaoQuadrado, new Vector2(30, -125), new Vector2(80, 80), () => MudarJogadores(-1));
        textoJogadores = Texto(c, jogadores.ToString(), new Vector2(180, -125), new Vector2(120, 80), 44);
        Botao(c, ">", botaoQuadrado, new Vector2(330, -125), new Vector2(80, 80), () => MudarJogadores(1));
        botaoCriar = Botao(c, "Criar", botaoLargo, new Vector2(0, -225), new Vector2(350, 100), CriarSala);

        abaSalas = Caixa("Aba_Salas", q, Vector2.zero, Vector2.zero).gameObject;
        linhas = Lista(abaSalas.transform, new Vector2(0, -120), new Vector2(1100, 260));
        semSalas = Texto(abaSalas.transform, "Nenhuma sala criada", new Vector2(0, -120), new Vector2(1000, 60), 30);

        textoStatus = Texto(q, "", new Vector2(0, -300), new Vector2(1300, 40), 24);
        botaoVoltar = Botao(painel.transform, "Voltar", botaoLargo, new Vector2(0, -465), new Vector2(315, 90), Voltar);
    }

    static RectTransform Caixa(string nome, Transform pai, Vector2 posicao, Vector2 tamanho)
    {
        var rect = (RectTransform)new GameObject(nome, typeof(RectTransform)).transform;
        rect.SetParent(pai, false);
        rect.anchoredPosition = posicao;
        rect.sizeDelta = tamanho;
        return rect;
    }

    TMP_Text Texto(Transform pai, string texto, Vector2 posicao, Vector2 tamanho, float corpo)
    {
        var tmp = Caixa("Texto", pai, posicao, tamanho).gameObject.AddComponent<TextMeshProUGUI>();
        tmp.font = fonte;
        tmp.fontSize = corpo;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.richText = false; // nick e nome de sala vem de outros jogadores
        tmp.raycastTarget = false;
        tmp.text = texto;
        TextStyle.Apply3D(tmp);
        return tmp;
    }

    Button Botao(Transform pai, string texto, Image modelo, Vector2 posicao, Vector2 tamanho,
        UnityEngine.Events.UnityAction aoClicar)
    {
        var rect = Caixa(texto, pai, posicao, tamanho);
        var imagem = rect.gameObject.AddComponent<Image>();
        imagem.sprite = modelo.sprite;

        var botao = rect.gameObject.AddComponent<Button>();
        var original = modelo.GetComponent<Button>();
        botao.targetGraphic = imagem;
        botao.transition = original.transition;
        botao.colors = original.colors;
        botao.spriteState = original.spriteState;
        botao.onClick.AddListener(aoClicar);

        Texto(rect, texto, Vector2.zero, tamanho, 30);
        return botao;
    }

    void Fatiar(Image imagem)
    {
        imagem.sprite = molduraFatiada;
        imagem.type = Image.Type.Sliced;
        imagem.pixelsPerUnitMultiplier = 2f;
        imagem.color = Color.white;
    }

    TMP_InputField Campo(Transform pai, Vector2 posicao, int limite, string dica)
    {
        var go = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
        var rect = (RectTransform)go.transform;
        rect.SetParent(pai, false);
        rect.anchoredPosition = posicao;
        rect.sizeDelta = new Vector2(700, 75);
        Fatiar(go.GetComponent<Image>());

        var campo = go.GetComponent<TMP_InputField>();
        campo.fontAsset = fonte;
        campo.pointSize = 30;
        campo.characterLimit = limite;
        campo.richText = false;
        campo.shouldActivateOnSelect = false; // no controle, passar por cima nao abre a digitacao
        campo.textComponent.color = Color.white;
        campo.textComponent.alignment = TextAlignmentOptions.MidlineLeft;

        var fundo = (TMP_Text)campo.placeholder;
        fundo.text = dica;
        fundo.color = new Color(1f, 1f, 1f, 0.35f);
        fundo.alignment = TextAlignmentOptions.MidlineLeft;
        return campo;
    }

    RectTransform Lista(Transform pai, Vector2 posicao, Vector2 tamanho)
    {
        var go = DefaultControls.CreateScrollView(new DefaultControls.Resources());
        var rect = (RectTransform)go.transform;
        rect.SetParent(pai, false);
        rect.anchoredPosition = posicao;
        rect.sizeDelta = tamanho;
        go.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.35f);

        var scroll = go.GetComponent<ScrollRect>();
        Destroy(scroll.horizontalScrollbar.gameObject);
        scroll.horizontalScrollbar = null;
        scroll.horizontal = false;
        scroll.scrollSensitivity = 30f;

        var conteudo = scroll.content;
        var coluna = conteudo.gameObject.AddComponent<VerticalLayoutGroup>();
        coluna.childAlignment = TextAnchor.UpperCenter;
        coluna.childControlWidth = coluna.childControlHeight = false;
        coluna.childForceExpandWidth = coluna.childForceExpandHeight = false;
        coluna.spacing = 10;
        coluna.padding = new RectOffset(0, 0, 10, 10);
        conteudo.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return conteudo;
    }
}
