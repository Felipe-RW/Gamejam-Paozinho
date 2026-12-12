using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Tela de recompensa pos-chefe: exibe 3 cartas de reliquia no centro da tela e permite que
// todos os jogadores escolham a sua simultaneamente de forma independente.
public class RelicRewardUI : MonoBehaviour
{
    static readonly Color[] PlayerColors =
    {
        new(1f, 0.9f, 0.2f),    // P1: Dourado
        new(0.25f, 0.9f, 1f),   // P2: Ciano
        new(0.35f, 1f, 0.45f),  // P3: Verde
        new(1f, 0.45f, 0.85f),  // P4: Magenta
    };

    class CardSlot
    {
        public GameObject root;
        public Button button;
        public Outline outline;
        public TMP_Text rarityText;
        public Image rarityBg;
        public Image icon;
        public TMP_Text title;
        public TMP_Text description;
        public readonly Image[] playerBadges = new Image[4];
        public readonly TMP_Text[] playerBadgeLabels = new TMP_Text[4];
        public RelicData relic;
    }

    class PlayerStatusRow
    {
        public GameObject root;
        public Image bg;
        public TMP_Text label;
    }

    BattleUI ui;
    GameManager gm;
    TMP_FontAsset font;

    GameObject overlayRoot;
    TMP_Text subtitleText;
    readonly List<CardSlot> cardSlots = new();
    readonly List<PlayerStatusRow> playerRows = new();
    readonly int[] hoverIndex = new int[4];
    bool visible;

    public void Init(BattleUI battleUI, GameManager manager, TMP_FontAsset uiFont)
    {
        ui = battleUI;
        gm = manager;
        font = uiFont != null ? uiFont : TMP_Settings.defaultFontAsset;

        BuildOverlay();

        gm.OnRelicRewardStarted += ShowChoices;
        gm.OnRelicSelected += OnRelicSelected;
        gm.OnPhaseChanged += OnPhaseChanged;
    }

    void OnDestroy()
    {
        if (gm == null) return;
        gm.OnRelicRewardStarted -= ShowChoices;
        gm.OnRelicSelected -= OnRelicSelected;
        gm.OnPhaseChanged -= OnPhaseChanged;
    }

    void OnPhaseChanged(GamePhase phase)
    {
        if (phase != GamePhase.RelicReward) Hide();
    }

    void ShowChoices(IReadOnlyList<RelicData> choices)
    {
        if (choices == null || choices.Count == 0) { Hide(); return; }

        visible = true;
        overlayRoot.SetActive(true);
        overlayRoot.transform.SetAsLastSibling();
        // Canvas filho so passa por cima dos paineis com overrideSorting, que so pega com o objeto ativo.
        var canvas = overlayRoot.GetComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 900;

        int n = gm.Players.Count;
        for (int p = 0; p < 4; p++)
            hoverIndex[p] = p % choices.Count;

        for (int i = 0; i < cardSlots.Count; i++)
        {
            var slot = cardSlots[i];
            bool active = i < choices.Count;
            slot.root.SetActive(active);
            if (!active) continue;

            var r = choices[i];
            slot.relic = r;
            slot.rarityText.text = r.RarityLabel.ToUpperInvariant();
            slot.rarityBg.color = new Color(r.RarityColor.r * 0.35f, r.RarityColor.g * 0.35f, r.RarityColor.b * 0.35f, 0.95f);
            slot.outline.effectColor = r.RarityColor;
            slot.title.text = r.displayName;
            slot.title.color = r.RarityColor;
            slot.description.text = r.description;
            slot.icon.enabled = r.icon != null;
            slot.icon.sprite = r.icon;
            UiJuice.On(slot.root.transform).Pop(0.35f, i * 0.08f);
        }

        for (int p = 0; p < playerRows.Count; p++)
            playerRows[p].root.SetActive(p < n);

        RefreshDisplay();
    }

    void Hide()
    {
        visible = false;
        if (overlayRoot != null) overlayRoot.SetActive(false);
    }

    void OnRelicSelected(int playerIndex, RelicData relic) => RefreshDisplay();

    void Update()
    {
        if (!visible || gm == null || gm.Phase != GamePhase.RelicReward) return;
        bool paused = gm.menuPanel != null && gm.menuPanel.activeSelf;
        overlayRoot.GetComponent<Canvas>().overrideSorting = !paused; // a pausa fica por cima
        if (paused) return;

        int choicesCount = gm.CurrentRelicChoices.Count;
        if (choicesCount == 0) return;

        bool changed = false;
        for (int p = 0; p < gm.Players.Count && p < 4; p++)
        {
            if (Pressed(p, PlayerInputs.Cancel) && gm.HasSelectedRelic(p))
            {
                gm.SelectRelic(p, null);
                changed = true;
                continue;
            }

            if (gm.HasSelectedRelic(p)) continue;

            if (Pressed(p, PlayerInputs.Left))
            {
                hoverIndex[p] = (hoverIndex[p] - 1 + choicesCount) % choicesCount;
                changed = true;
            }
            if (Pressed(p, PlayerInputs.Right))
            {
                hoverIndex[p] = (hoverIndex[p] + 1) % choicesCount;
                changed = true;
            }
            if (Pressed(p, PlayerInputs.Submit))
            {
                gm.SelectRelic(p, hoverIndex[p]);
                changed = true;
            }
        }

        if (changed) RefreshDisplay();
    }

    bool DeviceOwnedByOther(int dev, int playerIndex)
    {
        for (int i = 0; i < gm.Players.Count; i++)
            if (i != playerIndex && ui.DeviceOf(i) == dev) return true;
        return false;
    }

    // Modos virtuais de teclado por slot (modo editor, sem menu de selecao de controle).
    // P1 (slot 0): Setas + Enter/Backspace.  P2 (slot 1): WASD + Space/Tab.
    // Outros slots: sem input de teclado (precisam de controle real).
    bool Pressed(int playerIndex, System.Func<int, bool> check)
    {
        int dev = ui.DeviceOf(playerIndex);

        // Dispositivo real atribuido: usa diretamente.
        if (dev != PlayerInputs.None) return check(dev);

        // Modo editor (sem menu): teclas virtuais exclusivas por slot.
        if (playerIndex > 1) return false;

        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == null) return false;

        if (playerIndex == 0)
        {
            // P1 no editor: Setas + Enter + Backspace (mapeamento padrao do KeyboardMouse).
            return check(PlayerInputs.KeyboardMouse);
        }

        // P2 no editor: WASD + Space + Tab — comparamos o metodo do delegate via reflection.
        var m = check.Method;
        if (m == ((System.Func<int, bool>)PlayerInputs.Left).Method)
            return kb[UnityEngine.InputSystem.Key.A].wasPressedThisFrame;
        if (m == ((System.Func<int, bool>)PlayerInputs.Right).Method)
            return kb[UnityEngine.InputSystem.Key.D].wasPressedThisFrame;
        if (m == ((System.Func<int, bool>)PlayerInputs.Up).Method)
            return kb[UnityEngine.InputSystem.Key.W].wasPressedThisFrame;
        if (m == ((System.Func<int, bool>)PlayerInputs.Down).Method)
            return kb[UnityEngine.InputSystem.Key.S].wasPressedThisFrame;
        if (m == ((System.Func<int, bool>)PlayerInputs.Submit).Method)
            return kb[UnityEngine.InputSystem.Key.Space].wasPressedThisFrame;
        if (m == ((System.Func<int, bool>)PlayerInputs.Cancel).Method)
            return kb[UnityEngine.InputSystem.Key.Tab].wasPressedThisFrame;
        return false;
    }

    void OnCardClicked(int cardIndex)
    {
        if (!visible || gm.Phase != GamePhase.RelicReward) return;

        int actor = MouseTargetPlayer();
        if (actor < 0) return;

        hoverIndex[actor] = cardIndex;
        gm.SelectRelic(actor, cardIndex);
        RefreshDisplay();
    }

    int MouseTargetPlayer()
    {
        int kbm = -1;
        for (int i = 0; i < gm.Players.Count; i++)
            if (ui.DeviceOf(i) == PlayerInputs.KeyboardMouse) { kbm = i; break; }

        if (kbm >= 0) return kbm;
        if (ui.SoloPlayer >= 0) return ui.SoloPlayer;

        // Modo de teste no editor (sem menu): seleciona para o proximo jogador sem reliquia escolhida.
        for (int i = 0; i < gm.Players.Count; i++)
            if (ui.DeviceOf(i) == PlayerInputs.None && !gm.HasSelectedRelic(i)) return i;
        return -1;
    }

    void RefreshDisplay()
    {
        if (gm == null) return;
        int n = gm.Players.Count;
        int choicesCount = gm.CurrentRelicChoices.Count;
        int solo = ui.SoloPlayer; // com um jogador neste computador, a escolha dos outros nao aparece

        for (int i = 0; i < cardSlots.Count && i < choicesCount; i++)
        {
            var slot = cardSlots[i];
            for (int p = 0; p < 4; p++)
            {
                bool active = p < n && (solo < 0 || p == solo);
                var picked = active ? gm.SelectedRelicFor(p) : null;
                bool isPickedHere = picked == slot.relic;
                bool isHoverHere = active && picked == null && hoverIndex[p] == i;

                slot.playerBadges[p].gameObject.SetActive(isPickedHere || isHoverHere);
                if (isPickedHere || isHoverHere)
                {
                    Color pc = PlayerColors[p % PlayerColors.Length];
                    slot.playerBadges[p].color = isPickedHere ? pc : new Color(pc.r, pc.g, pc.b, 0.38f);
                    slot.playerBadgeLabels[p].text = isPickedHere ? $"P{p + 1} ✓" : $"P{p + 1}";
                    slot.playerBadgeLabels[p].color = isPickedHere ? Color.black : Color.white;
                }
            }
        }

        for (int p = 0; p < playerRows.Count && p < n; p++)
        {
            var row = playerRows[p];
            row.root.SetActive(solo < 0 || p == solo);
            var picked = gm.SelectedRelicFor(p);
            string cls = gm.Players[p].classData != null ? gm.Players[p].classData.displayName : $"Jogador {p + 1}";
            Color pc = PlayerColors[p % PlayerColors.Length];
            row.bg.color = picked != null
                ? new Color(pc.r * 0.25f, pc.g * 0.25f, pc.b * 0.25f, 0.92f)
                : new Color(0.1f, 0.08f, 0.12f, 0.85f);
            row.label.color = picked != null ? pc : Color.white;
            row.label.text = picked != null ? $"P{p + 1} ({cls}): {picked.displayName} ✓" : $"P{p + 1} ({cls}): Escolhendo...";
        }

        if (subtitleText != null)
        {
            int mouseNext = MouseTargetPlayer();
            bool hasKbm = false;
            for (int i = 0; i < n; i++) if (ui.DeviceOf(i) == PlayerInputs.KeyboardMouse) hasKbm = true;
            if (solo >= 0 && n > 1 && gm.HasSelectedRelic(solo))
            {
                subtitleText.text = "Aguardando os outros jogadores...";
            }
            else if (!hasKbm && mouseNext >= 0)
            {
                string cls = gm.Players[mouseNext].classData != null ? gm.Players[mouseNext].classData.displayName : "";
                subtitleText.text = $"Clique em uma relíquia para Jogador {mouseNext + 1} ({cls})";
            }
            else
            {
                subtitleText.text = "Cada jogador deve escolher 1 relíquia (individual)";
            }
        }
    }

    void BuildOverlay()
    {
        var go = new GameObject("RelicRewardCanvas", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
        overlayRoot = go;

        var root = (RectTransform)go.transform;
        var dim = NewImage("Dim", root, new Color(0.03f, 0.02f, 0.05f, 0.88f), true);
        Stretch(dim.rectTransform);

        var title = NewText("Title", root, "Chefe Derrotado! Escolha sua Relíquia", 44f, new Color(1f, 0.84f, 0.3f));
        title.rectTransform.anchoredPosition = new Vector2(0f, 385f);
        TextStyle.Apply3D(title, 2f);

        subtitleText = NewText("Subtitle", root, "Cada jogador deve escolher 1 relíquia", 24f, Color.white);
        subtitleText.rectTransform.anchoredPosition = new Vector2(0f, 325f);
        TextStyle.Apply3D(subtitleText, 1f);

        // 3 cartas no centro da tela.
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var card = BuildCardSlot(root, new Vector2((i - 1) * 420f, 15f), () => OnCardClicked(idx));
            cardSlots.Add(card);
        }

        // Faixa inferior com o status de cada jogador.
        var strip = new GameObject("PlayerStatusStrip", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        var stripRt = (RectTransform)strip.transform;
        stripRt.SetParent(root, false);
        stripRt.anchorMin = stripRt.anchorMax = stripRt.pivot = new Vector2(0.5f, 0.5f);
        stripRt.anchoredPosition = new Vector2(0f, -355f);
        stripRt.sizeDelta = new Vector2(1680f, 64f);
        var hlg = strip.GetComponent<HorizontalLayoutGroup>();
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.spacing = 18f;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;

        for (int p = 0; p < 4; p++)
        {
            var pill = NewImage($"Status_P{p + 1}", stripRt, new Color(0.1f, 0.08f, 0.12f, 0.85f), false);
            pill.rectTransform.sizeDelta = new Vector2(390f, 54f);
            var o = pill.gameObject.AddComponent<Outline>();
            o.effectColor = PlayerColors[p % PlayerColors.Length];
            o.effectDistance = new Vector2(2f, 2f);

            var lbl = NewText("Text", pill.rectTransform, "", 18f, Color.white);
            Stretch(lbl.rectTransform, 10f);
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 12f;
            lbl.fontSizeMax = 18f;
            TextStyle.Apply3D(lbl, 0.8f);

            playerRows.Add(new PlayerStatusRow { root = pill.gameObject, bg = pill, label = lbl });
        }

        overlayRoot.SetActive(false);
    }

    CardSlot BuildCardSlot(Transform parent, Vector2 anchoredPos, System.Action onClick)
    {
        var bg = NewImage("RelicCard", parent, new Color(0.12f, 0.09f, 0.14f, 0.97f), true);
        var rt = bg.rectTransform;
        rt.sizeDelta = new Vector2(360f, 500f);
        rt.anchoredPosition = anchoredPos;

        var outline = bg.gameObject.AddComponent<Outline>();
        outline.effectColor = Color.white;
        outline.effectDistance = new Vector2(5f, 5f);

        var btn = bg.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(() => onClick());

        // Faixa de raridade no topo.
        var rarityBg = NewImage("Rarity", rt, new Color(0.25f, 0.25f, 0.3f, 0.95f), false);
        rarityBg.rectTransform.anchorMin = new Vector2(0.06f, 0.87f);
        rarityBg.rectTransform.anchorMax = new Vector2(0.94f, 0.96f);
        rarityBg.rectTransform.offsetMin = rarityBg.rectTransform.offsetMax = Vector2.zero;

        var rarityText = NewText("RarityText", rarityBg.rectTransform, "COMUM", 18f, Color.white);
        Stretch(rarityText.rectTransform, 4f);
        TextStyle.Apply3D(rarityText, 0.8f);

        // Icone centralizado no topo-meio.
        var iconFrame = NewImage("IconFrame", rt, new Color(0.06f, 0.04f, 0.08f, 0.85f), false);
        iconFrame.rectTransform.anchorMin = new Vector2(0.28f, 0.56f);
        iconFrame.rectTransform.anchorMax = new Vector2(0.72f, 0.83f);
        iconFrame.rectTransform.offsetMin = iconFrame.rectTransform.offsetMax = Vector2.zero;

        var icon = NewImage("Icon", iconFrame.rectTransform, Color.white, false);
        icon.preserveAspect = true;
        Stretch(icon.rectTransform, 14f);

        // Nome da reliquia.
        var title = NewText("Name", rt, "Relíquia", 25f, Color.white);
        title.rectTransform.anchorMin = new Vector2(0.06f, 0.43f);
        title.rectTransform.anchorMax = new Vector2(0.94f, 0.54f);
        title.rectTransform.offsetMin = title.rectTransform.offsetMax = Vector2.zero;
        title.enableAutoSizing = true;
        title.fontSizeMin = 16f;
        title.fontSizeMax = 26f;
        TextStyle.Apply3D(title, 1f);

        // Descricao.
        var desc = NewText("Desc", rt, "", 19f, new Color(0.92f, 0.92f, 0.95f));
        desc.textWrappingMode = TextWrappingModes.Normal;
        desc.rectTransform.anchorMin = new Vector2(0.08f, 0.14f);
        desc.rectTransform.anchorMax = new Vector2(0.92f, 0.42f);
        desc.rectTransform.offsetMin = desc.rectTransform.offsetMax = Vector2.zero;
        desc.enableAutoSizing = true;
        desc.fontSizeMin = 13f;
        desc.fontSizeMax = 20f;
        TextStyle.Apply3D(desc, 0.7f);

        // Chips dos jogadores na parte inferior da carta.
        var badgeRow = new GameObject("Badges", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        var badgeRt = (RectTransform)badgeRow.transform;
        badgeRt.SetParent(rt, false);
        badgeRt.anchorMin = new Vector2(0.06f, 0.03f);
        badgeRt.anchorMax = new Vector2(0.94f, 0.12f);
        badgeRt.offsetMin = badgeRt.offsetMax = Vector2.zero;
        var hlg = badgeRow.GetComponent<HorizontalLayoutGroup>();
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.spacing = 8f;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;

        var slot = new CardSlot
        {
            root = bg.gameObject,
            button = btn,
            outline = outline,
            rarityText = rarityText,
            rarityBg = rarityBg,
            icon = icon,
            title = title,
            description = desc
        };

        for (int p = 0; p < 4; p++)
        {
            var badge = NewImage($"P{p + 1}", badgeRt, PlayerColors[p], false);
            badge.rectTransform.sizeDelta = new Vector2(68f, 34f);
            var lbl = NewText("Label", badge.rectTransform, $"P{p + 1}", 16f, Color.white);
            Stretch(lbl.rectTransform, 2f);
            slot.playerBadges[p] = badge;
            slot.playerBadgeLabels[p] = lbl;
            badge.gameObject.SetActive(false);
        }

        return slot;
    }

    Image NewImage(string name, Transform parent, Color color, bool raycast)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    TMP_Text NewText(string name, Transform parent, string text, float size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        ((RectTransform)go.transform).sizeDelta = new Vector2(1200f, size * 2f);
        return tmp;
    }

    static void Stretch(RectTransform rt, float pad = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }
}
