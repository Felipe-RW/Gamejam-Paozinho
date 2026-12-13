using UnityEngine;

[CreateAssetMenu(menuName = "Game/Class", fileName = "Class")]
public class ClassData : ScriptableObject
{
    public PlayerClass playerClass;
    public string displayName;
    public Suit suit;
    [Tooltip("Chance (%) de cada carta comprada ser do naipe da classe. 25 = sorteio igual; o resto divide entre os outros tres.")]
    [Range(25, 100)] public int classSuitChance = 40;
    public int maxHealth = 20;
    public Sprite portrait;
    public Sprite suitSprite;
}
