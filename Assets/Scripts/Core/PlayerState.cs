using System.Collections.Generic;

public class PlayerState
{
    public readonly ClassData classData;
    public readonly Hand hand;
    public readonly Deck deck;
    public readonly CardData[] slots;
    public readonly int[] slotPlayedBy;
    // Indice do inimigo alvo de cada slot (usado pelas cartas de Espadas).
    public readonly int[] slotTarget;
    public readonly List<RelicData> relics = new();

    public int health;
    public int block;
    public int diamondsPlayedCount;

    public bool IsAlive => health > 0;

    public PlayerState(ClassData classData, int slotCount, int handLimit, Deck deck)
    {
        this.classData = classData;
        this.deck = deck;
        hand = new Hand(handLimit);
        health = classData.maxHealth;
        slots = new CardData[slotCount];
        slotPlayedBy = new int[slotCount];
        slotTarget = new int[slotCount];
    }

    public int FreeSlotIndex()
    {
        for (int i = 0; i < slots.Length; i++)
            if (slots[i] == null) return i;
        return -1;
    }

    public void Heal(int amount)
    {
        if (!IsAlive) return;
        health = System.Math.Min(classData.maxHealth, health + amount);
    }

    // Retorna quanto o bloqueio absorveu.
    public int TakeDamage(int amount)
    {
        int absorbed = System.Math.Min(block, amount);
        block -= absorbed;
        health = System.Math.Max(0, health - (amount - absorbed));
        return absorbed;
    }

    public void AddRelic(RelicData relic)
    {
        if (relic != null) relics.Add(relic);
    }

    public bool HasRelic(RelicEffect effect) => CountRelics(effect) > 0;

    public int CountRelics(RelicEffect effect)
    {
        int count = 0;
        for (int i = 0; i < relics.Count; i++)
            if (relics[i] != null && relics[i].effect == effect) count++;
        return count;
    }

    public RelicData GetRelic(RelicEffect effect)
    {
        for (int i = 0; i < relics.Count; i++)
            if (relics[i] != null && relics[i].effect == effect) return relics[i];
        return null;
    }

    public bool IsAtOrBelowHealthFraction(float fraction) =>
        IsAlive && health <= classData.maxHealth * fraction + 0.0001f;
}
