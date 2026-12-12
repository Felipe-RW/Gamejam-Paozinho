using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlayerPanelView : MonoBehaviour
{
    [Header("Referencias (arraste do Canvas)")]
    public Image portrait;
    public Image cardMarker;
    public Slider healthBar;
    public TMP_Text healthText;
    public Image[] slotImages;
    public Transform handRoot;
    public GameObject[] extraObjects;

    [Header("Cartas")]
    public CardView cardPrefab;
    public Sprite cardBack;

    [Header("Turno simultaneo (opcional)")]
    public Button readyButton;
    public TMP_Text readyText;

    [Header("Leque da Mao")]
    public bool fanHand = true;
    public float fanSpacing = 64f;
    public float fanAngleStep = 5f;
    public float fanArcHeight = 16f;
    [System.NonSerialized] public bool readOnlyHand; // mao de outro jogador (online): so para olhar

    public RectTransform effectArea;
    public RectTransform EffectAnchor => effectArea != null ? effectArea : portrait != null ? portrait.rectTransform : (RectTransform)transform;
    public RectTransform ReadyRect => readyButton != null ? (RectTransform)readyButton.transform : null;

    public event Action<CardView> HandCardClicked;
    public event Action<int> SlotClicked;
    public event Action ReadyClicked;

    readonly System.Collections.Generic.List<CardView> handViews = new();
    readonly System.Collections.Generic.List<GameObject> relicBadges = new();
    SlotView[] slots;
    Image readyBg;
    RectTransform relicsRow;

    static readonly Color ReadyIdleBg = new(0.12f, 0.1f, 0.14f, 0.88f);
    static readonly Color ReadyDoneBg = new(0.15f, 0.55f, 0.25f, 0.96f);

    void Awake()
    {
        slots = new SlotView[slotImages.Length];
        for (int i = 0; i < slotImages.Length; i++)
        {
            var slot = slotImages[i].GetComponent<SlotView>();
            if (slot == null) slot = slotImages[i].gameObject.AddComponent<SlotView>();
            slot.Index = i;
            slot.Clicked += idx => SlotClicked?.Invoke(idx);
            slots[i] = slot;
        }

        EnsureReadyButton();
    }

    void EnsureReadyButton()
    {
        if (readyButton != null)
        {
            readyBg = readyButton.GetComponent<Image>();
            readyButton.onClick.AddListener(() => ReadyClicked?.Invoke());
            return;
        }

        var parent = portrait != null ? portrait.rectTransform : (RectTransform)transform;
        var go = new GameObject("ReadyButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 4f);
        rt.sizeDelta = new Vector2(124f, 30f);

        readyBg = go.GetComponent<Image>();
        readyBg.color = ReadyIdleBg;

        var outline = go.GetComponent<Outline>();
        outline.effectColor = new Color(1f, 0.84f, 0.3f, 0.9f);
        outline.effectDistance = new Vector2(2f, 2f);

        readyButton = go.GetComponent<Button>();
        readyButton.targetGraphic = readyBg;
        readyButton.onClick.AddListener(() => ReadyClicked?.Invoke());

        var textGo = new GameObject("Label", typeof(RectTransform));
        textGo.transform.SetParent(rt, false);
        var trt = (RectTransform)textGo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(4f, 2f);
        trt.offsetMax = new Vector2(-4f, -2f);

        var tmp = textGo.AddComponent<TextMeshProUGUI>();
        if (healthText != null && healthText.font != null) tmp.font = healthText.font;
        tmp.text = "PRONTO";
        tmp.fontSize = 15f;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 9f;
        tmp.fontSizeMax = 15f;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        TextStyle.Apply3D(tmp, 0.8f);
        readyText = tmp;

        go.SetActive(false);
    }

    public IReadOnlyList<CardView> HandViews => handViews;

    // Online: em cada carta colocada num slot, foto e nick de quem jogou.
    public void ShowSlotOwners(PlayerState player, IReadOnlyList<PlayerState> players, string[] nicks)
    {
        var font = healthText != null ? healthText.font : null;
        for (int i = 0; i < slots.Length; i++)
        {
            bool used = i < player.slots.Length && player.slots[i] != null;
            int by = used ? player.slotPlayedBy[i] : -1;
            bool known = by >= 0 && by < players.Count && by < nicks.Length;
            slots[i].ShowOwner(known ? players[by].classData.portrait : null, known ? nicks[by] : "", font);
        }
    }

    public RectTransform GetSlotRect(int index) =>
        index >= 0 && index < slots.Length ? (RectTransform)slots[index].transform : null;

    public void SetVisible(bool visible)
    {
        gameObject.SetActive(visible);
        healthBar.gameObject.SetActive(visible);
        if (slotImages.Length > 0) slotImages[0].transform.parent.gameObject.SetActive(visible);
        foreach (var obj in extraObjects) if (obj != null) obj.SetActive(visible);
    }

    public void Refresh(PlayerState player, bool isPlayerTurn, bool isReady, CardData selected)
    {
        if (portrait != null)
        {
            portrait.sprite = player.classData.portrait;
            portrait.color = !player.IsAlive ? new Color(1, 1, 1, 0.35f)
                           : isReady ? new Color(0.75f, 1f, 0.8f, 1f)
                           : Color.white;
            portrait.transform.localScale = Vector3.one;
        }

        if (cardMarker != null) cardMarker.sprite = player.classData.suitSprite;

        healthBar.maxValue = player.classData.maxHealth;
        healthBar.value = player.health;
        if (healthText != null) healthText.text = $"{player.health}/{player.classData.maxHealth}";

        for (int i = 0; i < slots.Length; i++)
            slots[i].Show(i < player.slots.Length ? player.slots[i] : null);

        if (readyButton != null)
        {
            bool showReady = isPlayerTurn && player.IsAlive;
            readyButton.gameObject.SetActive(showReady);
            readyButton.interactable = showReady;
            if (readyBg != null) readyBg.color = isReady ? ReadyDoneBg : ReadyIdleBg;
            if (readyText != null) readyText.text = isReady ? "PRONTO ✓" : "PRONTO";
        }

        RefreshRelics(player);
        RebuildHand(player, !readOnlyHand && isPlayerTurn && !isReady, selected);
    }

    void RefreshRelics(PlayerState player)
    {
        foreach (var b in relicBadges) if (b != null) Destroy(b);
        relicBadges.Clear();
        if (player == null || player.relics.Count == 0) return;

        if (relicsRow == null)
        {
            var parent = portrait != null ? portrait.rectTransform : (RectTransform)transform;
            var go = new GameObject("RelicsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            relicsRow = (RectTransform)go.transform;
            relicsRow.SetParent(parent, false);
            relicsRow.anchorMin = new Vector2(0.5f, 1f);
            relicsRow.anchorMax = new Vector2(0.5f, 1f);
            relicsRow.pivot = new Vector2(0.5f, 1f);
            relicsRow.anchoredPosition = new Vector2(0f, -4f);
            relicsRow.sizeDelta = new Vector2(180f, 34f);

            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 4f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
        }

        for (int i = 0; i < player.relics.Count; i++)
        {
            var relic = player.relics[i];
            if (relic == null) continue;

            var badgeGo = new GameObject($"Relic_{relic.id}", typeof(RectTransform), typeof(Image), typeof(Outline));
            var rt = (RectTransform)badgeGo.transform;
            rt.SetParent(relicsRow, false);
            rt.sizeDelta = new Vector2(30f, 30f);

            var bg = badgeGo.GetComponent<Image>();
            bg.color = new Color(0.08f, 0.06f, 0.1f, 0.9f);
            bg.raycastTarget = false;

            var outline = badgeGo.GetComponent<Outline>();
            outline.effectColor = relic.RarityColor;
            outline.effectDistance = new Vector2(2f, 2f);

            if (relic.icon != null)
            {
                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                var irt = (RectTransform)iconGo.transform;
                irt.SetParent(rt, false);
                irt.anchorMin = Vector2.zero;
                irt.anchorMax = Vector2.one;
                irt.offsetMin = new Vector2(3f, 3f);
                irt.offsetMax = new Vector2(-3f, -3f);
                var iconImg = iconGo.GetComponent<Image>();
                iconImg.sprite = relic.icon;
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
            }
            else if (healthText != null)
            {
                var tGo = new GameObject("Glyph", typeof(RectTransform));
                var trt = (RectTransform)tGo.transform;
                trt.SetParent(rt, false);
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = trt.offsetMax = Vector2.zero;
                var tmp = tGo.AddComponent<TextMeshProUGUI>();
                if (healthText.font != null) tmp.font = healthText.font;
                tmp.text = string.IsNullOrEmpty(relic.displayName) ? "R" : relic.displayName.Substring(0, 1);
                tmp.fontSize = 14f;
                tmp.color = relic.RarityColor;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.raycastTarget = false;
            }

            relicBadges.Add(badgeGo);
        }
    }

    void RebuildHand(PlayerState player, bool canInteract, CardData selected)
    {
        foreach (var v in handViews) if (v != null) Destroy(v.gameObject);
        handViews.Clear();

        foreach (var card in player.hand.Cards)
        {
            var view = Instantiate(cardPrefab, handRoot);
            if (player.IsAlive)
            {
                view.ShowFront(card, canInteract);
                if (canInteract) view.Clicked += v => HandCardClicked?.Invoke(v);
                view.SetSelected(canInteract && card == selected);
                if (!canInteract && !readOnlyHand)
                {
                    var img = view.GetComponent<Image>();
                    if (img != null) img.color = new Color(0.75f, 0.75f, 0.75f, 0.85f);
                }
            }
            else
            {
                view.ShowBack(cardBack);
            }
            handViews.Add(view);
        }

        if (fanHand) ApplyHandFan();
    }

    void ApplyHandFan()
    {
        if (handRoot == null || handViews.Count == 0) return;

        var hlg = handRoot.GetComponent<HorizontalLayoutGroup>();
        if (hlg != null) hlg.enabled = false;

        bool isTop = transform is RectTransform panelRt && panelRt.anchorMin.y > 0.5f;
        int n = handViews.Count;
        float half = (n - 1) * 0.5f;

        for (int i = 0; i < n; i++)
        {
            var rt = (RectTransform)handViews[i].transform;
            float offset = i - half;
            float norm = half > 0f ? offset / half : 0f;
            float arc = (1f - norm * norm) * fanArcHeight;

            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(offset * fanSpacing, isTop ? -arc : arc);
            rt.localRotation = Quaternion.Euler(0f, 0f, (isTop ? 1f : -1f) * offset * fanAngleStep);
        }
    }
}
