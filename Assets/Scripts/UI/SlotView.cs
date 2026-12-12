using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public class SlotView : MonoBehaviour, IPointerClickHandler
{
    public int Index { get; set; }
    public event Action<int> Clicked;

    Image image;
    Sprite emptySprite;
    Image ownerPhoto;
    GameObject ownerStrip;
    TMP_Text ownerName;

    void Awake()
    {
        image = GetComponent<Image>();
        emptySprite = image.sprite;
    }

    public void Show(CardData card)
    {
        image.sprite = card != null ? card.sprite : emptySprite;
    }

    // Foto e nome de quem jogou a carta (online). Foto nula = slot vazio.
    public void ShowOwner(Sprite photo, string nick, TMP_FontAsset font)
    {
        if (ownerPhoto == null)
        {
            if (photo == null) return;
            ownerPhoto = Child("OwnerPhoto", transform, new Vector2(0f, 0.62f), new Vector2(0.55f, 1.04f)).AddComponent<Image>();
            ownerPhoto.preserveAspect = true;
            ownerPhoto.raycastTarget = false;

            ownerStrip = Child("OwnerName", transform, new Vector2(-0.1f, 0f), new Vector2(1.1f, 0.22f));
            var back = ownerStrip.AddComponent<Image>();
            back.color = new Color(0.05f, 0.03f, 0.06f, 0.9f);
            back.raycastTarget = false;

            ownerName = Child("Text", ownerStrip.transform, Vector2.zero, Vector2.one).AddComponent<TextMeshProUGUI>();
            if (font != null) ownerName.font = font;
            ownerName.enableAutoSizing = true;
            ownerName.fontSizeMin = 5f;
            ownerName.fontSizeMax = 16f;
            ownerName.alignment = TextAlignmentOptions.Center;
            ownerName.richText = false; // nick vem de outros jogadores
            ownerName.raycastTarget = false;
        }

        ownerPhoto.gameObject.SetActive(photo != null);
        ownerStrip.SetActive(photo != null);
        if (photo == null) return;
        ownerPhoto.sprite = photo;
        ownerName.text = nick;
    }

    static GameObject Child(string name, Transform parent, Vector2 min, Vector2 max)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect.gameObject;
    }

    public void OnPointerClick(PointerEventData eventData) => Clicked?.Invoke(Index);
}
