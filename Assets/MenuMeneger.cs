using System.Collections;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class MenuMeneger : MonoBehaviourPunCallbacks
{
    [Tooltip("O que abrir depois de entrar numa sala (tela de selecao de personagem).")]
    public UnityEvent aoConectar;
    public GameObject painelMenuPrincipal;
    public GameObject painelOpcoes;

    Selectable highlighted;
    Vector3 highlightedScale;
    TMP_Text carregando;
    bool conectando;
    LobbyUI lobby;

    void Start()
    {
        lobby = gameObject.AddComponent<LobbyUI>();
        lobby.Montar(this);
        DisplayMode.AddToggle(painelOpcoes.GetComponentInChildren<Button>(true));
    }

    public void jogar()
    {
        if (conectando) return;
        // Ja conectado e fora de sala: nao precisa carregar de novo.
        if (PhotonNetwork.NetworkClientState is ClientState.ConnectedToMasterServer
            or ClientState.JoiningLobby or ClientState.JoinedLobby)
        {
            painelMenuPrincipal.SetActive(false);
            lobby.Abrir();
            return;
        }

        conectando = true;
        painelMenuPrincipal.SetActive(false);
        MostrarCarregando("Carregando");

        // Voltou de uma partida ainda na sala: sai e espera o OnConnectedToMaster.
        if (PhotonNetwork.InRoom) PhotonNetwork.LeaveRoom();
        // Se ja esta conectado (trocando de servidor), so espera.
        else if (!PhotonNetwork.IsConnected
                 && (string.IsNullOrEmpty(PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime)
                     || !PhotonNetwork.ConnectUsingSettings()))
            FalhaNaConexao("AppId vazio em PhotonServerSettings ou conexao recusada");
    }

    public override void OnConnectedToMaster()
    {
        if (!conectando) return;
        conectando = false;
        carregando.gameObject.SetActive(false);
        lobby.Abrir();
    }

    // Quedas depois de conectado nao tiram o jogador da tela em que esta.
    public override void OnDisconnected(DisconnectCause cause)
    {
        if (conectando) FalhaNaConexao(cause.ToString());
    }

    public void FalhaNaConexao(string motivo)
    {
        conectando = false;
        Debug.LogError("Photon: falha ao conectar - " + motivo);
        StartCoroutine(AvisarFalha());
    }

    IEnumerator AvisarFalha()
    {
        MostrarCarregando("Falha na conexao");
        yield return new WaitForSecondsRealtime(3f);
        carregando.gameObject.SetActive(false);
        painelMenuPrincipal.SetActive(true);
    }

    void MostrarCarregando(string mensagem)
    {
        if (carregando == null)
        {
            var go = new GameObject("Carregando", typeof(RectTransform));
            go.transform.SetParent(painelMenuPrincipal.transform.parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            carregando = go.AddComponent<TextMeshProUGUI>();
            var fonte = painelMenuPrincipal.GetComponentInChildren<TMP_Text>(true);
            if (fonte != null) carregando.font = fonte.font;
            carregando.fontSize = 48;
            carregando.alignment = TextAlignmentOptions.Center;
            carregando.raycastTarget = false;
            TextStyle.Apply3D(carregando, 2f);
        }
        carregando.text = mensagem;
        carregando.gameObject.SetActive(true);
    }

    public void AbrirOpcoes()
    {
        painelMenuPrincipal.SetActive(false);
        painelOpcoes.SetActive(true);

    }
    public void FecharOpcoes()
    {
        painelOpcoes.SetActive(false);
        painelMenuPrincipal.SetActive(true);

    }

     public void Sair()
    {
        Debug.Log("Saiu do Jogo");
        Application.Quit();

    }

    // Controle/teclado: o EventSystem so navega se algo estiver selecionado.
    void Update()
    {
        // Pontinhos animados; maxVisibleCharacters evita o texto "andar" ao centralizar.
        if (conectando)
        {
            carregando.text = "Carregando...";
            carregando.maxVisibleCharacters = "Carregando".Length + (int)(Time.unscaledTime * 3f) % 4;
        }
        else if (carregando != null) carregando.maxVisibleCharacters = int.MaxValue;

        var es = EventSystem.current;
        var panel = lobby.Aberto ? lobby.Painel
                  : painelOpcoes.activeInHierarchy ? painelOpcoes
                  : painelMenuPrincipal.activeInHierarchy ? painelMenuPrincipal
                  : null;
        if (es == null || panel == null)
        {
            ClearHighlight();
            return;
        }

        // Digitando no lobby: Enter, espaco e Backspace pertencem ao campo de texto.
        if (lobby.Digitando)
        {
            foreach (var pad in PlayerInputs.Devices())
                if (pad != PlayerInputs.KeyboardMouse && PlayerInputs.Cancel(pad))
                    es.SetSelectedGameObject(null);
            ClearHighlight();
            return;
        }

        var selected = es.currentSelectedGameObject;
        if (selected == null || !selected.activeInHierarchy)
        {
            foreach (int dev in PlayerInputs.Devices())
            {
                if (!PlayerInputs.Up(dev) && !PlayerInputs.Down(dev) && !PlayerInputs.Left(dev)
                    && !PlayerInputs.Right(dev) && !PlayerInputs.Submit(dev)) continue;
                SelectFirst(es, panel);
                break;
            }
        }

        if (painelOpcoes.activeInHierarchy)
        {
            foreach (int dev in PlayerInputs.Devices())
                if (PlayerInputs.Cancel(dev)) { FecharOpcoes(); break; }
        }
        else if (lobby.Aberto)
        {
            // Campo selecionado mas sem foco (depois do Enter): Backspace ainda e de quem esta digitando.
            bool noCampo = es.currentSelectedGameObject != null
                           && es.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>() != null;
            foreach (int dev in PlayerInputs.Devices())
            {
                if (noCampo && dev == PlayerInputs.KeyboardMouse) continue;
                if (PlayerInputs.Cancel(dev)) { lobby.Voltar(); break; }
            }
        }

        UpdateHighlight(es.currentSelectedGameObject);
    }

    void SelectFirst(EventSystem es, GameObject panel)
    {
        foreach (var s in panel.GetComponentsInChildren<Selectable>())
        {
            if (!s.IsInteractable() || !s.gameObject.activeInHierarchy) continue;
            es.SetSelectedGameObject(s.gameObject);
            return;
        }
    }

    // A cor de "selecionado" dos botoes quase nao muda, entao aumentamos o botao em foco.
    void UpdateHighlight(GameObject selected)
    {
        var next = selected != null ? selected.GetComponent<Selectable>() : null;
        if (next == highlighted) return;

        ClearHighlight();
        if (next == null) return;
        highlighted = next;
        highlightedScale = next.transform.localScale;
        next.transform.localScale = highlightedScale * 1.1f;
    }

    void ClearHighlight()
    {
        if (highlighted != null) highlighted.transform.localScale = highlightedScale;
        highlighted = null;
    }
}
