using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Layout da batalha online, visto por quem esta neste computador: aliados compactos no topo,
// inimigos no meio e a propria mao grande embaixo. A mao de um aliado aparece com o mouse em cima
// dele (ou segurando LT/R1 no controle). Reposiciona os paineis que a cena ja tem.
public class OnlineBattleLayout : MonoBehaviour
{
    // Coordenadas num canvas de 1920x1080, com (0,0) no centro.
    const float AllySpacing = 630f;
    const float AllyY = 420f;
    const float PopupLimit = 440f; // o quadro da mao (1000 de largura) nao sai da tela
    const float HandCardScale = 1.8f; // 7 cartas (2 jogadores) cabem entre o retrato e a borda

    class Ally
    {
        public RectTransform hand;
        public TMP_Text count;
        public bool hovered;
        public PlayerPanelView panel;
        public Image photo;
    }

    readonly List<Ally> allies = new();

    public void Apply(BattleUI ui, PlayerPanelView[] panels, IReadOnlyList<int> devices, IReadOnlyList<string> names)
    {
        var canvas = panels[0].GetComponentInParent<Canvas>().rootCanvas;
        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler != null)
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
        }

        int count = devices.Count, allyIndex = 0;
        for (int i = 0; i < count && i < panels.Length; i++)
        {
            var panel = panels[i];
            Stretch((RectTransform)panel.transform);
            if (devices[i] != PlayerInputs.Remote)
            {
                PlaceLocal(panel, names[i]);
                continue;
            }
            float x = (allyIndex++ - (count - 2) * 0.5f) * AllySpacing;
            PlaceAlly(panel, x, names[i]);
        }

        // Chefe (e a fileira de inimigos, que nasce no lugar dele) menor, entre os aliados e a sua mao.
        if (ui.bossSprite != null && ui.bossSprite.transform.parent != canvas.transform)
        {
            var boss = (RectTransform)ui.bossSprite.transform.parent;
            Place(boss, new Vector2(0, 110), boss.sizeDelta);
            boss.localScale = Vector3.one * 0.65f;
            Place(ui.bossSprite.rectTransform, Vector2.zero, ui.bossSprite.rectTransform.sizeDelta);
            // Nas cenas de 2 e 3 jogadores o golpe do chefe fica fora do grupo, onde agora estao os aliados.
            Attach(ui.bossMoveImage, boss, new Vector2(-170, 265));
            Attach(ui.bossMoveText, boss, new Vector2(10, 265));
        }
        ui.enemyScale = Mathf.Min(ui.enemyScale, 1.35f);

        if (ui.endTurnButton != null)
        {
            var end = (RectTransform)ui.endTurnButton.transform;
            Place(end, new Vector2(370, -130), end.sizeDelta); // ao lado dos seus slots, fora da mao
            end.localScale = Vector3.one * 1.8f;
        }
    }

    void PlaceLocal(PlayerPanelView panel, string nick)
    {
        Place((RectTransform)panel.portrait.transform, new Vector2(-800, -290), new Vector2(230, 300));
        if (panel.cardMarker != null) Place(panel.cardMarker.rectTransform, new Vector2(-680, -380), new Vector2(60, 84));
        Place((RectTransform)panel.healthBar.transform, new Vector2(-800, -470), new Vector2(240, 22));
        PlaceSlots(panel, new Vector2(40, -130), 100f, 1.1f);

        Place((RectTransform)panel.handRoot, new Vector2(100, -390), new Vector2(100, 100));
        panel.handRoot.localScale = Vector3.one * HandCardScale;
        panel.fanHand = true;
        panel.fanSpacing = 105f;

        Label(panel.transform, nick + " (voce)", new Vector2(-800, -118), 22);
    }

    void PlaceAlly(PlayerPanelView panel, float x, string nick)
    {
        Place((RectTransform)panel.portrait.transform, new Vector2(x - 180, AllyY), new Vector2(150, 190));
        if (panel.cardMarker != null) Place(panel.cardMarker.rectTransform, new Vector2(x - 105, AllyY - 70), new Vector2(40, 56));
        Place((RectTransform)panel.healthBar.transform, new Vector2(x + 75, AllyY + 72), new Vector2(240, 20));
        PlaceSlots(panel, new Vector2(x + 75, AllyY - 35), 88f, 0.9f);
        Label(panel.transform, nick, new Vector2(x - 180, AllyY + 108), 18);

        // A mao do aliado vira um quadro que abre por cima de tudo, abaixo da faixa dele.
        var hand = (RectTransform)panel.handRoot;
        Place(hand, new Vector2(Mathf.Clamp(x, -PopupLimit, PopupLimit), 130), new Vector2(1000, 230));
        hand.localScale = Vector3.one;
        var back = hand.GetComponent<Image>();
        if (back == null) back = hand.gameObject.AddComponent<Image>();
        back.color = new Color(0.08f, 0.05f, 0.08f, 0.94f);
        back.raycastTarget = false;
        hand.gameObject.AddComponent<Canvas>(); // a ordem de desenho so pode ser definida com o objeto ativo
        panel.fanHand = true;
        panel.fanSpacing = 100f;
        panel.readOnlyHand = true;
        // De quem e esta mao: foto e nick na esquerda do quadro, longe das cartas (ate 7).
        var photo = new GameObject("Foto", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        photo.transform.SetParent(hand, false);
        Place(photo.rectTransform, new Vector2(-420, 22), new Vector2(120, 150));
        photo.preserveAspect = true;
        photo.raycastTarget = false;
        photo.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var name = Label(hand, nick, new Vector2(-420, -80), 20);
        name.rectTransform.sizeDelta = new Vector2(150, 50);
        name.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        hand.gameObject.SetActive(false);

        var ally = new Ally { hand = hand, panel = panel, photo = photo };
        allies.Add(ally);

        var chip = new GameObject("VerMao", typeof(RectTransform), typeof(Image), typeof(EventTrigger));
        chip.transform.SetParent(panel.transform, false);
        Place((RectTransform)chip.transform, new Vector2(x + 75, AllyY - 108), new Vector2(240, 34));
        chip.GetComponent<Image>().color = new Color(0.12f, 0.1f, 0.14f, 0.92f);
        var trigger = chip.GetComponent<EventTrigger>();
        Hover(trigger, EventTriggerType.PointerEnter, () => ally.hovered = true);
        Hover(trigger, EventTriggerType.PointerExit, () => ally.hovered = false);
        ally.count = Label(chip.transform, "", Vector2.zero, 16);
    }

    void Update()
    {
        bool showAll = false;
        foreach (int dev in PlayerInputs.Devices())
            if (PlayerInputs.PeekHeld(dev)) showAll = true;

        int open = 0;
        foreach (var ally in allies)
        {
            if (ally.panel == null) continue;
            int cards = ally.panel.HandViews.Count;
            ally.count.text = $"Ver mao ({cards})";
            ally.photo.sprite = ally.panel.portrait.sprite; // a classe so chega quando a partida comeca
            bool show = ally.hovered || showAll;
            ally.hand.gameObject.SetActive(show);
            if (ally.hand.gameObject.activeInHierarchy)
            {
                var overlay = ally.hand.GetComponent<Canvas>();
                overlay.overrideSorting = true;
                overlay.sortingOrder = 50;
            }
            // Varias abertas pelo controle: empilha para uma nao cobrir a outra.
            if (show && showAll) ally.hand.anchoredPosition = new Vector2(0, 240 - 240 * open++);
            else ally.hand.anchoredPosition = new Vector2(Mathf.Clamp(HomeX(ally), -PopupLimit, PopupLimit), 130);
        }
    }

    float HomeX(Ally ally) => (allies.IndexOf(ally) - (allies.Count - 1) * 0.5f) * AllySpacing;

    static void PlaceSlots(PlayerPanelView panel, Vector2 center, float spacing, float scale)
    {
        if (panel.slotImages.Length == 0) return;
        var row = (RectTransform)panel.slotImages[0].transform.parent;
        var group = row.GetComponent<LayoutGroup>();
        if (group != null) group.enabled = false;
        Place(row, center, Vector2.zero);
        row.localScale = Vector3.one;

        for (int i = 0; i < panel.slotImages.Length; i++)
        {
            var slot = panel.slotImages[i].rectTransform;
            Place(slot, new Vector2((i - (panel.slotImages.Length - 1) * 0.5f) * spacing, 0), slot.sizeDelta);
            slot.localScale = Vector3.one * scale;
        }
    }

    static void Attach(Component item, RectTransform parent, Vector2 position)
    {
        if (item == null) return;
        var rect = (RectTransform)item.transform;
        rect.SetParent(parent, false);
        Place(rect, position, rect.sizeDelta);
    }

    // Posiciona pelo centro do pai (todos os pais aqui cobrem a tela ou sao o proprio grupo).
    static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
    }

    static TMP_Text Label(Transform parent, string text, Vector2 position, float size)
    {
        var go = new GameObject("Label", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, position, new Vector2(330, 30));
        var label = go.AddComponent<TextMeshProUGUI>();
        var source = parent.GetComponentInParent<Canvas>().rootCanvas.GetComponentInChildren<TMP_Text>(true);
        if (source != null && source != label) label.font = source.font;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.Center;
        label.richText = false; // nick vem de outros jogadores
        label.raycastTarget = false;
        label.text = text;
        TextStyle.Apply3D(label);
        return label;
    }

    static void Hover(EventTrigger trigger, EventTriggerType type, System.Action action)
    {
        var entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(_ => action());
        trigger.triggers.Add(entry);
    }
}
