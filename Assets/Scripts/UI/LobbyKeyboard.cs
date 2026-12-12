using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Teclado na tela do lobby: abre ao apertar A (controle) num campo de texto. B ou OK fecha.
public partial class LobbyUI
{
    static readonly string[] Teclas = { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM-" };

    readonly List<TMP_Text> letras = new();
    GameObject teclado;
    TMP_Text previa;
    TMP_InputField alvo;
    bool minusculas;

    void LigarTeclado(TMP_InputField campo)
    {
        var gatilho = campo.gameObject.AddComponent<EventTrigger>();
        var entrada = new EventTrigger.Entry { eventID = EventTriggerType.Submit };
        entrada.callback.AddListener(_ =>
        {
            foreach (var pad in Gamepad.all)
                if (pad.buttonSouth.wasPressedThisFrame) { StartCoroutine(AbrirTeclado(campo)); return; }
        });
        gatilho.triggers.Add(entrada);
    }

    // Espera um frame para o mesmo aperto de A nao digitar a primeira tecla.
    System.Collections.IEnumerator AbrirTeclado(TMP_InputField campo)
    {
        yield return null;
        if (!Aberto) yield break;
        campo.DeactivateInputField();
        alvo = campo;
        if (teclado == null) ConstruirTeclado();
        TravarFundo(true);
        teclado.SetActive(true);
        previa.text = alvo.text;
        EventSystem.current.SetSelectedGameObject(teclado.GetComponentInChildren<Button>().gameObject);
    }

    bool FecharTeclado()
    {
        if (teclado == null || !teclado.activeSelf) return false;
        teclado.SetActive(false);
        TravarFundo(false);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(alvo.gameObject);
        return true;
    }

    // Com o teclado aberto o controle so navega nas teclas.
    void TravarFundo(bool travar)
    {
        foreach (Transform filho in painel.transform)
            if (filho.gameObject != teclado) filho.GetComponent<CanvasGroup>().interactable = !travar;
    }

    void Digitar(string texto)
    {
        if (alvo.text.Length + texto.Length <= alvo.characterLimit) alvo.text += texto;
        previa.text = alvo.text;
    }

    void Apagar()
    {
        if (alvo.text.Length > 0) alvo.text = alvo.text.Substring(0, alvo.text.Length - 1);
        previa.text = alvo.text;
    }

    void AlternarCaixa()
    {
        minusculas = !minusculas;
        foreach (var letra in letras)
            letra.text = minusculas ? letra.text.ToLowerInvariant() : letra.text.ToUpperInvariant();
    }

    void ConstruirTeclado()
    {
        foreach (Transform filho in painel.transform) filho.gameObject.AddComponent<CanvasGroup>();

        var tela = Caixa("Teclado", painel.transform, Vector2.zero, new Vector2(4000, 2400));
        teclado = tela.gameObject;
        teclado.AddComponent<Image>().color = new Color(0.05f, 0.03f, 0.06f, 0.97f); // tapa o lobby e o mouse

        previa = Texto(tela, "", new Vector2(0, 300), new Vector2(1400, 80), 44);
        for (int linha = 0; linha < Teclas.Length; linha++)
            for (int i = 0; i < Teclas[linha].Length; i++)
            {
                var posicao = new Vector2((i - (Teclas[linha].Length - 1) * 0.5f) * 125, 170 - linha * 115);
                TMP_Text rotulo = null;
                var botao = Botao(tela, Teclas[linha][i].ToString(), botaoQuadrado, posicao, new Vector2(105, 100),
                    () => Digitar(rotulo.text));
                rotulo = botao.GetComponentInChildren<TMP_Text>();
                letras.Add(rotulo);
            }

        Botao(tela, "Aa", botaoLargo, new Vector2(-480, -320), new Vector2(240, 100), AlternarCaixa);
        Botao(tela, "Espaco", botaoLargo, new Vector2(-160, -320), new Vector2(320, 100), () => Digitar(" "));
        Botao(tela, "Apagar", botaoLargo, new Vector2(200, -320), new Vector2(320, 100), Apagar);
        Botao(tela, "OK", botaoLargo, new Vector2(500, -320), new Vector2(220, 100), () => FecharTeclado());
    }
}
