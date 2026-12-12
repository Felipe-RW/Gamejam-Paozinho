using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class PlayerSelectCard : MonoBehaviour
{
    public Button selectButton;
    public TMP_Text emptyText;

    public GameObject pickerRoot;
    public Image portrait;
    public TMP_Text nameText;
    public Button arrowLeft;
    public Button arrowRight;
    public Button confirmButton;
    [Tooltip("Texto 'Select Player' da vaga vazia. Vazio = procura o filho 'txt_Player'.")]
    public GameObject titleText;

    public ClassData Confirmed { get; private set; }
    public int Owner { get; private set; } = PlayerInputs.None;
    public bool Occupied => Owner != PlayerInputs.None;
    public int Index => index;
    public string Nick { get; private set; } // so no online
    public event Action Changed;
    public event Action<PlayerSelectCard> MouseJoinRequested;

    ClassData[] classes;
    GameObject[] joinHints; // icones "entre com PS/Xbox" da vaga vazia (btn_PS, btn_Xbox)
    Image confirmGlyph;
    TMP_Text confirmLabel;
    string confirmText;
    int index;
    TMP_Text title;
    string titleDefault;
    string emptyDefault;

    public void Setup(ClassData[] available)
    {
        classes = available;
        if (titleText == null)
        {
            var t = transform.Find("txt_Player");
            if (t != null) titleText = t.gameObject;
        }
        var hints = new System.Collections.Generic.List<GameObject>();
        foreach (Transform child in transform)
            if (child.name.StartsWith("btn_PS") || child.name.StartsWith("btn_Xbox")) hints.Add(child.gameObject);
        joinHints = hints.ToArray();
        AddConfirmGlyph();
        title = titleText != null ? titleText.GetComponent<TMP_Text>() : null;
        titleDefault = title != null ? title.text : "";
        emptyDefault = emptyText.text;
        selectButton.onClick.AddListener(() => MouseJoinRequested?.Invoke(this));
        arrowLeft.onClick.AddListener(() => { if (MouseAllowed) Move(-1); });
        arrowRight.onClick.AddListener(() => { if (MouseAllowed) Move(1); });
        confirmLabel = confirmButton.GetComponentInChildren<TMP_Text>(true);
        confirmText = confirmLabel != null ? confirmLabel.text : "Confirmar";
        confirmButton.onClick.AddListener(() =>
        {
            if (MouseAllowed) ToggleConfirm();
        });
        ShowEmpty();
    }

    // Online o seu quadro e o unico com dono local, entao o mouse vale mesmo entrando com controle.
    bool MouseAllowed => Owner == PlayerInputs.KeyboardMouse || (Nick != null && Occupied);

    // Icone do botao de confirmar do controle de quem ocupa a vaga (mouse/teclado: so o texto).
    void AddConfirmGlyph()
    {
        var go = new GameObject("Glyph", typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(confirmButton.transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(64, 64);
        confirmGlyph = go.GetComponent<Image>();
        confirmGlyph.preserveAspect = true;
        confirmGlyph.raycastTarget = false;
        UpdateConfirmGlyph();
    }

    void UpdateConfirmGlyph()
    {
        Sprite sprite = null;
        foreach (var pad in Gamepad.all)
            if (Occupied && pad.deviceId == Owner) sprite = ControllerGlyphs.Get(GlyphRole.Confirm, pad);
        confirmGlyph.sprite = sprite;
        confirmGlyph.enabled = sprite != null;
        // Com controle, fica so o icone: some a moldura e o texto do botao.
        bool iconOnly = sprite != null;
        if (confirmButton.targetGraphic != null) confirmButton.targetGraphic.enabled = !iconOnly;
        if (confirmLabel != null) confirmLabel.enabled = !iconOnly;
    }

    void SetJoinHints(bool on)
    {
        foreach (var h in joinHints) h.SetActive(on);
    }

    public void Join(int deviceId)
    {
        if (classes == null || classes.Length == 0 || Occupied) return;
        Owner = deviceId;
        Open();
        UpdateConfirmGlyph();
    }

    public void ToggleConfirm()
    {
        if (Confirmed != null) Unconfirm();
        else Confirm();
    }

    // Cancelar: confirmado volta a escolher; escolhendo libera a vaga.
    public void Back()
    {
        if (Confirmed != null) Unconfirm();
        else ShowEmpty();
    }

    public void Move(int step)
    {
        if (!Occupied || Confirmed != null) return;
        index = (index + step + classes.Length) % classes.Length;
        ShowCurrent();
        Changed?.Invoke();
    }

    // ---------- Online ----------

    public void SetNick(string nick)
    {
        Nick = nick;
        nameText.richText = false; // nick vem de outros jogadores
        nameText.rectTransform.sizeDelta = new Vector2(340, 56);
        nameText.fontSize = 20;
        ShowTitle(nick);
        if (Occupied) ShowCurrent();
    }

    // Nick ou aviso no topo, encolhido para caber dentro da moldura do quadro.
    void ShowTitle(string text)
    {
        if (title == null) return;
        title.richText = false;
        title.enableAutoSizing = true;
        title.fontSizeMin = 14;
        title.fontSizeMax = 36;
        title.margin = new Vector4(36, 0, 36, 0);
        title.text = text;
    }

    // Vaga local: entra ja no personagem que estava escolhendo (a vaga pode mudar se alguem sair).
    public void Restore(int deviceId, int classIndex, bool confirmed)
    {
        Join(deviceId);
        Move(classIndex);
        if (confirmed) Confirm();
    }

    // Vaga de outro jogador: so mostra, sem dono local.
    public void ShowRemote(string nick, int classIndex, bool confirmed)
    {
        SetNick(nick);
        if (classIndex < 0 || classIndex >= classes.Length)
        {
            ShowUnavailable(nick, "Escolhendo...");
            return;
        }
        index = classIndex;
        ShowPicker();
        arrowLeft.gameObject.SetActive(false);
        arrowRight.gameObject.SetActive(false);
        confirmButton.interactable = false;
        SetConfirmLabel(confirmed ? "Pronto" : "...");
        UpdateConfirmGlyph();
        ShowCurrent();
    }

    // Vaga sem ninguem (ou fechada): nao da para entrar.
    public void ShowUnavailable(string header, string message)
    {
        ResetVisuals();
        SetJoinHints(false);
        selectButton.interactable = false; // o texto da vaga fica dentro deste botao
        ShowTitle(header);
        emptyText.enableAutoSizing = true;
        emptyText.fontSizeMin = 12;
        emptyText.fontSizeMax = 24;
        emptyText.text = message;
    }

    public void Clear()
    {
        Nick = null;
        ShowEmpty();
    }

    void ShowEmpty()
    {
        ResetVisuals();
        Changed?.Invoke();
    }

    void ResetVisuals()
    {
        if (title != null) title.text = Nick ?? titleDefault;
        emptyText.text = emptyDefault;
        confirmButton.interactable = true;
        selectButton.interactable = true;
        Confirmed = null;
        Owner = PlayerInputs.None;
        UpdateConfirmGlyph();
        SetConfirmLabel(confirmText);
        selectButton.gameObject.SetActive(true);
        SetJoinHints(true);
        emptyText.gameObject.SetActive(true);
        if (titleText != null) titleText.SetActive(true);
        pickerRoot.SetActive(false);
    }

    void Open()
    {
        index = 0;
        confirmButton.interactable = true;
        ShowPicker();
        ShowCurrent();
        Changed?.Invoke();
    }

    void ShowPicker()
    {
        selectButton.gameObject.SetActive(false);
        SetJoinHints(false);
        emptyText.gameObject.SetActive(false);
        if (titleText != null) titleText.SetActive(false);
        pickerRoot.SetActive(true);
        arrowLeft.gameObject.SetActive(true);
        arrowRight.gameObject.SetActive(true);
        confirmButton.gameObject.SetActive(true);
    }

    void ShowCurrent()
    {
        portrait.sprite = classes[index].portrait;
        nameText.text = Nick == null ? classes[index].displayName : $"{Nick}\n{classes[index].displayName}";
    }

    void SetConfirmLabel(string text)
    {
        if (confirmLabel != null) confirmLabel.text = text;
    }

    void Confirm()
    {
        if (!Occupied) return;
        Confirmed = classes[index];
        arrowLeft.gameObject.SetActive(false);
        arrowRight.gameObject.SetActive(false);
        SetConfirmLabel("Cancelar");
        Changed?.Invoke();
    }

    void Unconfirm()
    {
        Confirmed = null;
        arrowLeft.gameObject.SetActive(true);
        arrowRight.gameObject.SetActive(true);
        SetConfirmLabel(confirmText);
        Changed?.Invoke();
    }
}
