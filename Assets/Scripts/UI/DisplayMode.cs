using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Tela cheia ou janela pequena (para testar duas instancias lado a lado). A janela e sempre 16:9 e as
// telas escalam junto, entao proporcoes e ancoragens ficam iguais. No editor a resolucao nao muda: so no build.
public static class DisplayMode
{
    const string Key = "Janela";
    const int Width = 960;
    const int Height = 540;

    static bool Windowed => PlayerPrefs.GetInt(Key, 0) == 1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= ScaleWithScreen;
        SceneManager.sceneLoaded += ScaleWithScreen;
        if (Windowed) Apply();
    }

    static void Apply()
    {
        if (Windowed) Screen.SetResolution(Width, Height, FullScreenMode.Windowed);
        else Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
    }

    // Canvas em pixels fixos (pausa e derrota) nao encolhe com a janela. Em 1080p fica identico ao de antes.
    static void ScaleWithScreen(Scene scene, LoadSceneMode mode)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var scaler in root.GetComponentsInChildren<CanvasScaler>(true))
            {
                if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ConstantPixelSize) continue;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = 0.5f;
            }
    }

    // Botao nas Opcoes, copiado do "Voltar" para ter o mesmo visual.
    public static void AddToggle(Button template)
    {
        var button = Object.Instantiate(template, template.transform.parent);
        button.name = "BotaoJanela";
        button.onClick = new Button.ButtonClickedEvent(); // descarta o "Voltar" copiado

        var rect = (RectTransform)button.transform;
        rect.anchoredPosition = new Vector2(0f, -120f);
        rect.sizeDelta = new Vector2(420f, rect.sizeDelta.y);

        var label = button.GetComponentInChildren<TMP_Text>(true);
        void UpdateLabel()
        {
            if (label != null) label.text = Windowed ? "TELA CHEIA" : "MODO JANELA";
        }

        button.onClick.AddListener(() =>
        {
            PlayerPrefs.SetInt(Key, Windowed ? 0 : 1);
            PlayerPrefs.Save();
            Apply();
            UpdateLabel();
        });
        UpdateLabel();
    }
}
