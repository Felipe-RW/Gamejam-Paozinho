using UnityEngine;

public enum RelicRarity
{
    Common,       // Comum
    Intermediate, // Intermediaria
    Runic         // Runica
}

public enum RelicEffect
{
    AdaptiveShield,   // Comum: cartas de Paus dao +1 defesa
    CardCycle,        // Comum: ao jogar 3 cartas de Ouros, roda todas as cartas do deck
    LightningStrike,  // Intermediaria: 25% de chance de paralisar o inimigo ao atacar
    ShieldBreaker,    // Intermediaria: ao atacar um inimigo, remove 1 ponto de bloqueio dele
    LastChance,       // Runica: ao sofrer ataque e ficar com <= 5 HP, 50% de chance de recuperar todo HP
    FullStrength      // Runica: com <= 35% de HP, ganha +2 no naipe da classe
}

[CreateAssetMenu(menuName = "Game/Relic", fileName = "Relic")]
public class RelicData : ScriptableObject
{
    public string id;
    public string displayName;
    [TextArea(2, 4)] public string description;
    public RelicRarity rarity = RelicRarity.Common;
    public RelicEffect effect;
    public Sprite icon;

    [Header("Parametros do efeito")]
    [Tooltip("Bonus numerico (ex.: +1 defesa, -1 bloqueio, +2 naipe da classe, ou limiar de cartas/HP).")]
    public int intValue = 1;
    [Tooltip("Limiar secundario (ex.: 3 cartas de Ouros, 5 HP, ou 0.35 para 35% de HP).")]
    public float threshold = 0f;
    [Range(0f, 1f)]
    [Tooltip("Chance de ativacao (0..1), quando aplicavel (ex.: 0.25 = 25%, 0.50 = 50%).")]
    public float procChance = 1f;

    [Header("Loja (uso futuro)")]
    [Min(0)] public int shopPrice = 10;

    public string RarityLabel => rarity switch
    {
        RelicRarity.Common => "Comum",
        RelicRarity.Intermediate => "Intermediária",
        RelicRarity.Runic => "Rúnica",
        _ => rarity.ToString()
    };

    public Color RarityColor => rarity switch
    {
        RelicRarity.Common => new Color(0.78f, 0.82f, 0.86f, 1f),
        RelicRarity.Intermediate => new Color(0.32f, 0.78f, 1f, 1f),
        RelicRarity.Runic => new Color(0.8f, 0.45f, 1f, 1f),
        _ => Color.white
    };

    public static RelicData CreateDefault(RelicEffect effect)
    {
        var r = CreateInstance<RelicData>();
        ConfigureDefault(r, effect);
        return r;
    }

    public static void ConfigureDefault(RelicData r, RelicEffect effect)
    {
        r.effect = effect;
        r.id = effect.ToString();
        switch (effect)
        {
            case RelicEffect.AdaptiveShield:
                r.displayName = "Escudo Adaptativo";
                r.description = "As cartas de Paus dão +1 ponto de defesa.";
                r.rarity = RelicRarity.Common;
                r.intValue = 1;
                r.threshold = 0f;
                r.procChance = 1f;
                r.shopPrice = 10;
                break;
            case RelicEffect.CardCycle:
                r.displayName = "Giro de Carta";
                r.description = "Ao jogar 3 cartas de Ouros, roda todas as cartas do seu deck.";
                r.rarity = RelicRarity.Common;
                r.intValue = 3;
                r.threshold = 3f;
                r.procChance = 1f;
                r.shopPrice = 12;
                break;
            case RelicEffect.LightningStrike:
                r.displayName = "Ataque Relâmpago";
                r.description = "Ao atacar um inimigo, tem 25% de chance de deixá-lo Paralisado.";
                r.rarity = RelicRarity.Intermediate;
                r.intValue = 1;
                r.threshold = 0f;
                r.procChance = 0.25f;
                r.shopPrice = 20;
                break;
            case RelicEffect.ShieldBreaker:
                r.displayName = "Quebra Escudo";
                r.description = "Ao atacar um inimigo, remove 1 ponto de bloqueio dele.";
                r.rarity = RelicRarity.Intermediate;
                r.intValue = 1;
                r.threshold = 0f;
                r.procChance = 1f;
                r.shopPrice = 20;
                break;
            case RelicEffect.LastChance:
                r.displayName = "Última Chance";
                r.description = "Ao sofrer um ataque e ficar com 5 de HP ou menos, tem 50% de chance de recuperar totalmente o HP.";
                r.rarity = RelicRarity.Runic;
                r.intValue = 5;
                r.threshold = 5f;
                r.procChance = 0.5f;
                r.shopPrice = 35;
                break;
            case RelicEffect.FullStrength:
                r.displayName = "Força Total";
                r.description = "Com 35% ou menos de HP, recebe +2 pontos extras no naipe da classe.";
                r.rarity = RelicRarity.Runic;
                r.intValue = 2;
                r.threshold = 0.35f;
                r.procChance = 1f;
                r.shopPrice = 35;
                break;
        }
    }
}
