using System.Collections.Generic;

/// <summary>一次结算内按发生先后记录移牌。弃置后立即洗回并重抽，仍然是同一个实例。</summary>
internal sealed class CardTransfers
{
    internal enum Kind { Starter, Fuse, Discard, Exhaust, Recycle, Draw, Discover, Inject }

    internal readonly struct Step
    {
        public readonly Kind Action;
        public readonly MessageInstance Card;
        public readonly int Count;
        public Step(Kind action, MessageInstance card, int count)
        {
            Action = action;
            Card = card;
            Count = count;
        }
    }

    // Context 区分会话，重开时即使复用 Context 和实例编号也会更换批次。
    private readonly SessionContext context;
    private readonly int generation;
    internal bool Matches(SessionContext ctx) => ctx == context && ctx.BattleGeneration == generation;
    internal readonly List<MessageInstance> Draw, Discard, Exhaust;
    internal readonly int Barrier, Distance, Tokens, MaxDistance;
    internal readonly PartnerIntentSO Intent;
    internal int DropCost;
    internal readonly List<Step> Steps = new List<Step>();

    internal CardTransfers(SessionContext ctx)
    {
        context = ctx;
        generation = ctx.BattleGeneration;
        Barrier = ctx.CurrentBarrier;
        Distance = ctx.CurrentDistance;
        MaxDistance = ctx.MaxDistance;
        Tokens = ctx.CurrentTokens;
        Intent = ctx.CurrentIntent;
        Draw = new List<MessageInstance>(ctx.DrawPile);
        Discard = new List<MessageInstance>(ctx.DiscardPile);
        Exhaust = new List<MessageInstance>(ctx.ExhaustPile);
    }

    internal void Add(Kind action, MessageInstance card, int count = 1)
    {
        Steps.Add(new Step(action, card, count));
    }
}
