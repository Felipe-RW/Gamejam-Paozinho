using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;

// Modo vitrine: se ninguem mexe no jogo por 'idleSeconds', abre o Prologo so com a parte do video
// (lenda, herois e ameacas, em loop, sem tutorial). Qualquer tecla/clique/movimento volta ao menu.
// Cria a si mesmo ao iniciar o jogo; nao precisa ser colocado em cena.
public class IdleAttract : MonoBehaviour
{
    public const string PrologueScene = "Prologo";
    public const string MenuScene = "Menu";

    // Lido pelo PrologueDirector: true = so o video em loop, sem tutorial.
    public static bool Active;

    const float idleSeconds = 300f; // 5 minutos
    const float stickDeadzone = 0.4f;

    float lastInput;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        Active = false;
        var go = new GameObject("IdleAttract");
        DontDestroyOnLoad(go);
        go.AddComponent<IdleAttract>();
    }

    void OnEnable()
    {
        lastInput = Time.unscaledTime;
        InputSystem.onAnyButtonPress.Call(_ => Touch());
    }

    void Touch() => lastInput = Time.unscaledTime;

    void Update()
    {
        // Durante o video quem trata a entrada e o PrologueDirector.
        if (Active) { Touch(); return; }
        // Numa sala online, esperar os outros nao e abandono.
        if (Photon.Pun.PhotonNetwork.InRoom) { Touch(); return; }

        var mouse = Mouse.current;
        if (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 0f || mouse.scroll.ReadValue().sqrMagnitude > 0f)) Touch();
        foreach (var pad in Gamepad.all)
            if (pad.leftStick.ReadValue().magnitude > stickDeadzone || pad.rightStick.ReadValue().magnitude > stickDeadzone) Touch();

        // Ja esta no prologo (tutorial normal): so reinicia a contagem.
        if (SceneManager.GetActiveScene().name == PrologueScene) { Touch(); return; }

        if (Time.unscaledTime - lastInput >= idleSeconds) Begin();
    }

    void Begin()
    {
        Active = true;
        Touch();
        Time.timeScale = 1f;
        SceneManager.LoadScene(PrologueScene);
    }

    // Chamado pelo prologo quando o video acaba por entrada do jogador.
    public static void Leave()
    {
        Active = false;
        GameSession.HasSelection = false;
        Time.timeScale = 1f;
        SceneManager.LoadScene(MenuScene);
    }
}
