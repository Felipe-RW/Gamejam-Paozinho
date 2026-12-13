using System.Collections.Generic;
using UnityEngine;

public class Deck
{
    readonly List<CardData> drawPile = new();
    readonly List<CardData> discardPile = new();

    public int Count => drawPile.Count;

    readonly System.Random rng;

    readonly Suit favored;
    readonly int favoredChance; // % de cada compra vir no naipe da classe; o resto divide entre os outros tres
    int forced; // cartas postas no topo por roteiro: saem sem sorteio

    public Deck(IEnumerable<CardData> cards, System.Random rng, Suit favored, int favoredChance)
    {
        this.rng = rng;
        this.favored = favored;
        this.favoredChance = favoredChance;
        drawPile.AddRange(cards);
        Shuffle();
    }

    public void Shuffle()
    {
        forced = 0;
        for (int i = drawPile.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (drawPile[i], drawPile[j]) = (drawPile[j], drawPile[i]);
        }
    }

    public CardData Draw()
    {
        if (drawPile.Count == 0)
        {
            drawPile.AddRange(discardPile);
            discardPile.Clear();
            Shuffle();
        }
        if (drawPile.Count == 0) return null;

        if (forced > 0) forced--;
        else
        {
            // Sorteia o naipe primeiro: so embaralhar daria 25% para cada um no fim das contas.
            var suit = RollSuit();
            int i = drawPile.FindLastIndex(c => c.suit == suit);
            if (i >= 0) return TakeAt(drawPile, i);

            // O naipe acabou no monte: volta uma do descarte (ao acaso).
            var used = discardPile.FindAll(c => c.suit == suit);
            if (used.Count > 0) return TakeAt(discardPile, discardPile.IndexOf(used[rng.Next(used.Count)]));
        }
        return TakeAt(drawPile, drawPile.Count - 1);
    }

    Suit RollSuit()
    {
        if (rng.Next(100) < favoredChance) return favored;
        int other = rng.Next(3);
        return (Suit)(other >= (int)favored ? other + 1 : other);
    }

    static CardData TakeAt(List<CardData> pile, int index)
    {
        var card = pile[index];
        pile.RemoveAt(index);
        return card;
    }

    public CardData TakeMatching(System.Predicate<CardData> match)
    {
        int i = drawPile.FindIndex(match);
        if (i >= 0)
        {
            var card = drawPile[i];
            drawPile.RemoveAt(i);
            return card;
        }

        i = discardPile.FindIndex(match);
        if (i >= 0)
        {
            var card = discardPile[i];
            discardPile.RemoveAt(i);
            return card;
        }

        return null;
    }

    public void Discard(CardData card) => discardPile.Add(card);

    // Junta o descarte de volta ao monte de compra e embaralha tudo.
    public void RecycleAllAndShuffle()
    {
        if (discardPile.Count > 0)
        {
            drawPile.AddRange(discardPile);
            discardPile.Clear();
        }
        Shuffle();
    }

    // Coloca a carta no topo: ela sera a proxima comprada (usado pelo teaser para montar a mao).
    public void PutOnTop(CardData card)
    {
        if (!drawPile.Remove(card)) discardPile.Remove(card);
        drawPile.Add(card);
        forced++;
    }
}
