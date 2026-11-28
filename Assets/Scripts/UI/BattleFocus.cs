using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Navegacao simultanea por foco (d-pad/setas) para cada jogador com controle ou teclado.
// Cada jogador tem seu proprio cursor colorido e navega de forma independente.
// O foco de um jogador so aparece depois que uma tecla/botao de navegacao dele e usado e some quando o mouse e usado (apenas para quem usa teclado/mouse).
public class BattleFocus : MonoBehaviour
{
    enum Kind { Hand, Slots, EndTurn, Enemies }

    struct Row
    {
        public Kind kind;
        public int player;
        public int count;
    }

    class PlayerCursor
    {
        public int index;
        public RectTransform rect;
        public PlayerPanelView handPanel;
        public int row, col;
        public bool wasChoosing;
        public bool navActive;
        public readonly List<Row> rows = new();
        public readonly List<int> aliveEnemies = new();
    }

    static readonly Color[] PlayerColors =
    {
        new(1f, 0.9f, 0.2f),    // P1: Dourado
        new(0.25f, 0.9f, 1f),   // P2: Ciano
        new(0.35f, 1f, 0.45f),  // P3: Verde
        new(1f, 0.45f, 0.85f),  // P4: Magenta
    };

    BattleUI ui;
    GameManager gm;
    Selectable highlighted;
    Vector3 highlightedScale;
    readonly PlayerCursor[] cursors = new PlayerCursor[4];
    readonly Vector3[] corners = new Vector3[4];

    public void Init(BattleUI battleUI, GameManager manager)
    {
        ui = battleUI;
        gm = manager;
        for (int i = 0; i < cursors.Length; i++)
            cursors[i] = new PlayerCursor { index = i, rect = BuildCursor(i) };
    }

    RectTransform BuildCursor(int index)
    {
        var canvas = ui.EndTurnButton != null
            ? ui.EndTurnButton.GetComponentInParent<Canvas>().rootCanvas
            : GetComponentInParent<Canvas>().rootCanvas;
        var go = new GameObject($"FocusCursor_P{index + 1}", typeof(RectTransform), typeof(Image), typeof(Outline));
        var rt = (RectTransform)go.transform;
        rt.SetParent(canvas.transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);

        Color c = PlayerColors[index % PlayerColors.Length];
        var image = go.GetComponent<Image>();
        image.color = new Color(c.r, c.g, c.b, 0.22f);
        image.raycastTarget = false;

        var outline = go.GetComponent<Outline>();
        outline.effectColor = new Color(c.r, c.g, c.b, 1f);
        outline.effectDistance = new Vector2(4f, 4f);

        go.SetActive(false);
        return rt;
    }

    IEnumerable<int> Joined()
    {
        foreach (int dev in ui.PlayerDevices)
        {
            if (dev == PlayerInputs.None)
            {
                foreach (int any in PlayerInputs.Devices()) yield return any;
                yield break;
            }
            yield return dev;
        }
    }

    bool DeviceOwnedByOther(int dev, int playerIndex)
    {
        for (int i = 0; i < gm.Players.Count; i++)
            if (i != playerIndex && ui.DeviceOf(i) == dev) return true;
        return false;
    }

    bool Pressed(int playerIndex, Func<int, bool> check)
    {
        int dev = ui.DeviceOf(playerIndex);
        if (dev != PlayerInputs.None) return check(dev);

        // Sem menu (teste no editor): apenas o jogador 0 aceita dispositivos nao atribuidos.
        if (playerIndex != 0) return false;
        foreach (int any in PlayerInputs.Devices())
            if (!DeviceOwnedByOther(any, playerIndex) && check(any)) return true;
        return false;
    }

    void Update()
    {
        if (gm.Players.Count == 0) { HideAll(); return; }

        bool menuOpen = gm.menuPanel != null && gm.menuPanel.activeSelf;
        bool defeatOpen = gm.defeatPanel != null && gm.defeatPanel.activeSelf;
        UpdatePanelNavigation(menuOpen ? gm.menuPanel : defeatOpen ? gm.defeatPanel : null);

        foreach (int dev in Joined())
        {
            if (PlayerInputs.Start(dev)) { gm.ToggleMenu(); return; }
            if (menuOpen && (PlayerInputs.Select(dev) || PlayerInputs.Cancel(dev))) { gm.ToggleMenu(); return; }
        }

        if (gm.Phase != GamePhase.PlayerTurn || menuOpen) { HideAll(); return; }

        bool mouseUsed = MouseUsed();
        for (int p = 0; p < gm.Players.Count && p < cursors.Length; p++)
            UpdatePlayerCursor(cursors[p], mouseUsed);
        for (int p = gm.Players.Count; p < cursors.Length; p++)
            HideCursor(cursors[p]);
    }

    void UpdatePlayerCursor(PlayerCursor c, bool mouseUsed)
    {
        int p = c.index;
        var player = gm.Players[p];
        if (!player.IsAlive)
        {
            HideCursor(c);
            return;
        }

        if (gm.IsPlayerReady(p))
        {
            HideCursor(c);
            if (ui.actionFilter == null && Pressed(p, PlayerInputs.Cancel))
                gm.SetPlayerReady(p, false);
            return;
        }

        bool choosing = ui.IsChoosingTargetFor(p);
        if (choosing != c.wasChoosing)
        {
            c.wasChoosing = choosing;
            if (choosing) c.row = c.col = 0;
        }

        BuildRows(c, player);
        if (c.rows.Count == 0) { HideCursor(c); return; }
        c.row = Mathf.Clamp(c.row, 0, c.rows.Count - 1);
        c.col = Mathf.Clamp(c.col, 0, c.rows[c.row].count - 1);

        int dev = ui.DeviceOf(p);
        if (mouseUsed && (dev == PlayerInputs.KeyboardMouse || (dev == PlayerInputs.None && p == 0)))
            c.navActive = false;

        if (!c.navActive)
        {
            if (!NavPressed(p)) { HideCursor(c); return; }
            c.navActive = true;
            // Seta/confirmar so mostram o foco onde ele esta (sem mover nem confirmar algo invisivel).
            // Cancelar age direto, para desfazer uma selecao feita com o mouse.
            if (!Pressed(p, PlayerInputs.Cancel)) { Place(c, player); return; }
        }

        if (ReadInput(c, player)) return;
        Place(c, player);
    }

    bool NavPressed(int p) =>
        Pressed(p, PlayerInputs.Up) || Pressed(p, PlayerInputs.Down) || Pressed(p, PlayerInputs.Left) ||
        Pressed(p, PlayerInputs.Right) || Pressed(p, PlayerInputs.Submit) || Pressed(p, PlayerInputs.Cancel);

    bool MouseUsed()
    {
        var mouse = Mouse.current;
        if (mouse == null) return false;
        return mouse.delta.ReadValue().sqrMagnitude > 4f
            || mouse.leftButton.wasPressedThisFrame
            || mouse.rightButton.wasPressedThisFrame
            || mouse.scroll.ReadValue().sqrMagnitude > 0f;
    }

    void HideAll()
    {
        for (int i = 0; i < cursors.Length; i++) HideCursor(cursors[i]);
    }

    void HideCursor(PlayerCursor c)
    {
        if (c == null) return;
        if (c.rect != null && c.rect.gameObject.activeSelf) c.rect.gameObject.SetActive(false);
        SetHandFocus(c, null, -1);
        SetEnemyFocus(c.index, -1);
    }

    // Paineis de pausa/derrota: liga a navegacao do EventSystem so enquanto estao abertos.
    void UpdatePanelNavigation(GameObject panel)
    {
        var es = EventSystem.current;
        if (es == null) return;

        es.sendNavigationEvents = panel != null;
        if (panel == null) { ClearHighlight(); return; }

        var selected = es.currentSelectedGameObject;
        if (selected == null || !selected.activeInHierarchy || !selected.transform.IsChildOf(panel.transform))
        {
            foreach (var s in panel.GetComponentsInChildren<Selectable>())
            {
                if (!s.IsInteractable() || !s.gameObject.activeInHierarchy) continue;
                es.SetSelectedGameObject(s.gameObject);
                break;
            }
        }

        var next = es.currentSelectedGameObject != null ? es.currentSelectedGameObject.GetComponent<Selectable>() : null;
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

    void BuildRows(PlayerCursor c, PlayerState player)
    {
        c.rows.Clear();

        // Escolhendo o alvo de uma carta de Espadas: so os inimigos vivos ficam navegaveis.
        if (ui.IsChoosingTargetFor(c.index))
        {
            c.aliveEnemies.Clear();
            for (int i = 0; i < gm.Enemies.Count; i++)
                if (gm.Enemies[i].IsAlive && ui.EnemyTargetRect(i) != null) c.aliveEnemies.Add(i);
            if (c.aliveEnemies.Count > 0)
            {
                c.rows.Add(new Row { kind = Kind.Enemies, player = -1, count = c.aliveEnemies.Count });
                return;
            }
        }

        if (player.hand.Cards.Count > 0)
            c.rows.Add(new Row { kind = Kind.Hand, player = -1, count = player.hand.Cards.Count });

        for (int p = 0; p < gm.Players.Count; p++)
        {
            if (!gm.Players[p].IsAlive) continue;
            c.rows.Add(new Row { kind = Kind.Slots, player = p, count = gm.Players[p].slots.Length });
        }

        c.rows.Add(new Row { kind = Kind.EndTurn, player = -1, count = 1 });
    }

    // true quando uma acao foi executada (a tela sera reconstruida).
    bool ReadInput(PlayerCursor c, PlayerState player)
    {
        int p = c.index;
        int n = c.rows.Count;
        if (Pressed(p, PlayerInputs.Up)) { c.row = (c.row - 1 + n) % n; c.col = Mathf.Clamp(c.col, 0, c.rows[c.row].count - 1); }
        if (Pressed(p, PlayerInputs.Down)) { c.row = (c.row + 1) % n; c.col = Mathf.Clamp(c.col, 0, c.rows[c.row].count - 1); }
        if (Pressed(p, PlayerInputs.Left)) c.col = (c.col - 1 + c.rows[c.row].count) % c.rows[c.row].count;
        if (Pressed(p, PlayerInputs.Right)) c.col = (c.col + 1) % c.rows[c.row].count;

        if (Pressed(p, PlayerInputs.Cancel) && ui.IsChoosingTargetFor(p))
        {
            ui.CancelTarget(p);
            c.wasChoosing = false;
            BuildRows(c, player);
            FocusOwnSlots(c, player);
            return true;
        }

        if (Pressed(p, PlayerInputs.Cancel) && ui.SelectedFor(p) != null)
        {
            ui.ClearSelection(p);
            c.row = 0;
            return true;
        }

        if (!Pressed(p, PlayerInputs.Submit)) return false;

        var r = c.rows[c.row];
        switch (r.kind)
        {
            case Kind.Hand:
                ui.ActivateHandCard(p, player.hand.Cards[c.col]);
                if (ui.SelectedFor(p) != null) FocusOwnSlots(c, player);
                break;
            case Kind.Slots:
                ui.ActivateSlot(p, r.player, c.col);
                if (ui.SelectedFor(p) == null) c.row = 0;
                break;
            case Kind.EndTurn:
                ui.ToggleReadyPressed(p);
                break;
            case Kind.Enemies:
                ui.ActivateEnemy(p, c.aliveEnemies[c.col]);
                c.row = 0;
                break;
        }
        return true;
    }

    void SetEnemyFocus(int playerIndex, int enemyIndex)
    {
        if (ui.FocusedEnemyFor(playerIndex) == enemyIndex) return;
        ui.SetFocusedEnemyFor(playerIndex, enemyIndex);
        ui.RefreshEnemyFocus();
    }

    void FocusOwnSlots(PlayerCursor c, PlayerState player)
    {
        for (int i = 0; i < c.rows.Count; i++)
        {
            if (c.rows[i].kind != Kind.Slots || gm.Players[c.rows[i].player] != player) continue;
            c.row = i;
            c.col = Mathf.Max(0, player.FreeSlotIndex());
            return;
        }
    }

    void Place(PlayerCursor c, PlayerState player)
    {
        RectTransform target = null;
        var r = c.rows[c.row];
        SetEnemyFocus(c.index, r.kind == Kind.Enemies ? c.aliveEnemies[c.col] : -1);
        switch (r.kind)
        {
            case Kind.Enemies:
                target = ui.EnemyTargetRect(c.aliveEnemies[c.col]);
                break;
            case Kind.Hand:
                // Carta em foco fica maior (sem highlight), como no hover do mouse.
                SetHandFocus(c, ui.GetPanel(player), c.col);
                if (c.rect != null && c.rect.gameObject.activeSelf) c.rect.gameObject.SetActive(false);
                return;
            case Kind.Slots:
                var owner = ui.GetPanel(gm.Players[r.player]);
                if (owner != null) target = owner.GetSlotRect(c.col);
                break;
            case Kind.EndTurn:
                var panel = ui.GetPanel(player);
                target = ui.actionFilter == null && panel != null && panel.ReadyRect != null && panel.ReadyRect.gameObject.activeInHierarchy
                    ? panel.ReadyRect
                    : (RectTransform)ui.EndTurnButton?.transform;
                break;
        }

        if (target == null)
        {
            if (c.rect != null && c.rect.gameObject.activeSelf) c.rect.gameObject.SetActive(false);
            return;
        }

        SetHandFocus(c, null, -1);
        target.GetWorldCorners(corners);
        var scale = c.rect.parent.lossyScale;
        c.rect.gameObject.SetActive(true);
        c.rect.SetAsLastSibling();
        c.rect.position = (corners[0] + corners[2]) * 0.5f;
        c.rect.sizeDelta = new Vector2(
            (corners[2].x - corners[0].x) / scale.x,
            (corners[2].y - corners[0].y) / scale.y);
    }

    void SetHandFocus(PlayerCursor c, PlayerPanelView panel, int index)
    {
        if (c.handPanel != null && c.handPanel != panel)
            foreach (var v in c.handPanel.HandViews) if (v != null) v.SetFocused(false);

        c.handPanel = panel;
        if (panel == null) return;
        for (int i = 0; i < panel.HandViews.Count; i++)
            if (panel.HandViews[i] != null) panel.HandViews[i].SetFocused(i == index);
    }
}
