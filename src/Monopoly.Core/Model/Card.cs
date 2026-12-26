namespace Monopoly.Core.Model;

public enum DeckType
{
    Chance,
    CommunityChest
}

public enum CardEffect
{
    MoveTo,
    MoveRelative,
    GoToJail,
    GetOutOfJailFree,
    Receive,
    Pay,
    ReceiveFromEachPlayer,
    PayEachPlayer,
    Repairs
}

public sealed record Card(
    string Id,
    string Text,
    CardEffect Effect,
    int? TargetPosition = null,
    int Amount = 0,
    int PerHouse = 0,
    int PerHotel = 0,
    DeckType Deck = DeckType.Chance);

public sealed class Deck
{
    private readonly Queue<Card> _cards;

    public Deck(DeckType type, IEnumerable<Card> cards, Random? random = null)
    {
        Type = type;
        var list = cards.Select(c => c with { Deck = type }).ToList();
        if (random is not null)
        {
            for (var i = list.Count - 1; i > 0; i--)
            {
                var j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
        _cards = new Queue<Card>(list);
    }

    public DeckType Type { get; }

    public int Count => _cards.Count;

    public Card Draw()
    {
        var card = _cards.Dequeue();
        if (card.Effect != CardEffect.GetOutOfJailFree)
        {
            _cards.Enqueue(card);
        }
        return card;
    }

    public void ReturnToBottom(Card card) => _cards.Enqueue(card);
}
