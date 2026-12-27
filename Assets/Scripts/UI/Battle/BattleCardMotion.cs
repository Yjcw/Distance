using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Kind = CardTransfers.Kind;

/// <summary>仅回放已结算的手牌流转。真实牌面只平移及淡入淡出，缩放由无字的消息轮廓承担。</summary>
internal sealed class BattleCardMotion
{
    private readonly SessionHUDView hud;
    private readonly UIPool<MessageItemView> hand;
    private readonly RectTransform handRoot, draw, discard, exhaust;
    private readonly BattleUISkinSetSO skin;
    private readonly List<Slip> slips = new List<Slip>();
    private readonly HashSet<MessageInstance> departed = new HashSet<MessageInstance>();
    private readonly Dictionary<MessageInstance, Vector2> previous = new Dictionary<MessageInstance, Vector2>();
    private readonly List<Arrival> arrivals = new List<Arrival>();
    private RectTransform layer;
    private Coroutine opening;
    private CardTransfers moves;
    private int barrier, tokens;
    internal CardTransfers Display => moves;
    internal bool Editing => editing != null;
    internal static bool Reduced { get; private set; }

    internal static void SetReduced(bool enabled)
    {
        Reduced = enabled;
        PlayerPrefs.SetInt("Distance.ReducedMotion", enabled ? 1 : 0);
    }
    internal bool Busy { get; private set; }
    internal bool Dealing => opening != null;

    internal BattleCardMotion(SessionHUDView hud, UIPool<MessageItemView> hand, Transform handRoot,
        BattleUISkinSetSO skin, Button draw, Button discard, Button exhaust)
    {
        Reduced = PlayerPrefs.GetInt("Distance.ReducedMotion", 0) != 0;
        this.hud = hud;
        this.hand = hand;
        this.handRoot = (RectTransform)handRoot;
        this.skin = skin;
        this.draw = (RectTransform)draw.transform;
        this.discard = (RectTransform)discard.transform;
        this.exhaust = (RectTransform)exhaust.transform;
    }

    private static RectTransform Node(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private sealed class Slip
    {
        internal readonly RectTransform Rect;
        private readonly CanvasGroup group;
        private readonly Image edge, paper, first, second;

        internal Slip(RectTransform parent, Sprite sprite)
        {
            Rect = Node("MessageSlip", parent);
            group = Rect.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            Image Shape(string name, Vector2 min, Vector2 max, int inset = 0)
            {
                var rt = Node(name, Rect);
                rt.anchorMin = min;
                rt.anchorMax = max;
                rt.offsetMin = Vector2.one * inset;
                rt.offsetMax = -Vector2.one * inset;
                var image = rt.gameObject.AddComponent<Image>();
                image.sprite = sprite;
                image.type = Image.Type.Sliced;
                image.raycastTarget = false;
                return image;
            }
            edge = Shape("Stroke", Vector2.zero, Vector2.one);
            paper = Shape("Paper", Vector2.zero, Vector2.one, 2);
            first = Shape("Line", new Vector2(.20f, .57f), new Vector2(.80f, .65f));
            second = Shape("Line", new Vector2(.20f, .34f), new Vector2(.60f, .42f));
        }

        internal void Style(Color ink)
        {
            edge.color = first.color = second.color = ink;
            paper.color = Color.Lerp(new Color32(255, 253, 243, 255), ink, .11f);
            Rect.gameObject.SetActive(true);
            group.alpha = 0f;
        }

        internal void Place(Vector2 position, float width, float alpha, float tilt = 0)
        {
            if (Reduced) { group.alpha = 0; return; }
            Rect.anchoredPosition = position;
            Rect.sizeDelta = new Vector2(width, width * .59f);
            Rect.localRotation = Quaternion.Euler(0, 0, tilt);
            group.alpha = Mathf.Clamp01(alpha);
        }
    }

    private static readonly Color Sage = new Color32(72, 114, 102, 255);
    private static readonly Color Ash = new Color32(104, 113, 120, 255);
    private static Color Ink(MessageInstance card)
    {
        switch (card.Data.color)
        {
            case CardColor.Warm: return new Color32(187, 107, 60, 255);
            case CardColor.Cool: return new Color32(42, 123, 108, 255);
            case CardColor.Insight: return new Color32(105, 94, 141, 255);
            default: return Sage;
        }
    }

    private Slip UseSlip(int index, Color ink)
    {
        while (slips.Count <= index)
            slips.Add(new Slip(layer, skin != null ? skin.capsuleWhiteSprite : null));
        var slip = slips[index];
        slip.Style(ink);
        return slip;
    }

    private void HideSlips()
    {
        foreach (var slip in slips)
            if (slip.Rect != null) slip.Rect.gameObject.SetActive(false);
    }

    private Vector2 Center(RectTransform rect) => layer.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
    private Vector2 Center(MessageItemView item) => Center((RectTransform)item.transform);
    private static float Ease(float t) => Mathf.SmoothStep(0, 1, t);
    private static float Arc(float t) => 4 * t * (1 - t);
    private static float Phase(float time, float start, float duration) => Mathf.Clamp01((time - start) / duration);

    private void Begin(CardTransfers changes)
    {
        Cancel();
        if (layer == null)
        {
            layer = Node("CardFlights", handRoot.parent);
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = Vector2.one;
            layer.offsetMin = layer.offsetMax = Vector2.zero;
        }
        layer.SetAsLastSibling();
        Busy = true;
        moves = changes;
        if (changes != null)
        {
            barrier = changes.Barrier;
            tokens = changes.Tokens;
            Counts();
        }
    }

    private void Counts()
    {
        hud.RefreshPileCounts(moves.Draw.Count, moves.Discard.Count, moves.Exhaust.Count);
        if (hud.IsPilePopupVisible) hud.RefreshOpenPile(moves);
    }

    internal void Read(SessionContext ctx, DraftPacketExecutionResult packet)
    {
        if (moves == null || !moves.Matches(ctx)) return;
        bool locked = barrier > 0;
        barrier = Math.Max(0, barrier + packet.BarrierDelta);
        foreach (var card in packet.SentMessages) tokens -= card.Data.tokenCost;
        hud.ShowReceipt(ctx, barrier, packet.DistanceAfter, tokens, moves.Intent,
            packet.HighlightFitState == DistanceFitState.SweetSpot ? packet.DistanceBefore : -1,
            locked && barrier == 0);
    }

    internal void Cancel()
    {
        StopDraft();
        if (opening != null) hud.StopCoroutine(opening);
        opening = null;
        if (!Busy) return;
        Busy = false;
        HideSlips();
        for (int i = 0; i < hand.ActiveCount; i++)
            if (hand.Items[i] != null) hand.Items[i].FinishTravel();
        arrivals.Clear();
        departed.Clear();
        previous.Clear();
        moves = null;
    }

    internal void Deal(CardTransfers changes)
    {
        Begin(changes);
        for (int i = 0; i < hand.ActiveCount; i++) hand.Items[i].Travel(Vector2.zero, 0);
        opening = hud.StartCoroutine(Opening());
    }

    private IEnumerator Opening()
    {
        // 等到布局组清掉编辑器占位手牌之后再取目标位置。
        yield return null;
        yield return Arrive();
        opening = null;
        Cancel();
    }

    internal void BeginTurn(CardTransfers changes)
    {
        Begin(changes);
        hud.BeginDraftSend(changes);
        Canvas.ForceUpdateCanvases();
    }

    private MessageItemView Find(MessageInstance card)
    {
        for (int i = 0; i < hand.ActiveCount; ++i)
            if (hand.Items[i].BoundMessage == card) return hand.Items[i];
        return null;
    }

    private void Remember()
    {
        previous.Clear();
        for (int i = 0; i < hand.ActiveCount; i++)
        {
            var item = hand.Items[i];
            if (!departed.Contains(item.BoundMessage))
                previous[item.BoundMessage] = Center(item);
            item.FinishTravel();
        }
    }

    // 编辑草稿时不锁输入。下一次点击先把前一次的标记归位，再按牌实例匹配新位置。
    private readonly List<DraftMove> draftMoves = new List<DraftMove>();
    private Coroutine editing;

    private struct DraftMove
    {
        internal CanvasGroup Slot;
        internal Vector2 From, To;
        internal Slip Marker;
        internal bool Withdrawing;

        internal void Tick(float t)
        {
            float u = Ease(t);
            if (Marker != null)
            {
                float alpha = Ease(t*5) * (1-Ease(Phase(t,.55f,.45f)));
                Marker.Place(Vector2.Lerp(From, To, u) + Vector2.up*(Arc(u)*16), 66, alpha);
                if (!Withdrawing && Slot != null) Slot.alpha = Ease(Phase(t,.36f,.64f));
            }
            else if (Slot != null)
            {
                Vector2 offset = Vector2.Lerp(From, To, u);
                offset.y += Mathf.Sign(From.x-To.x)*Arc(u)*7;
                ((RectTransform)Slot.transform).anchoredPosition = t >= 1 ? To : (Vector2)Vector2Int.RoundToInt(offset);
                Slot.alpha = 1f - .32f*Arc(u);
            }
        }
    }

    private void StopDraft()
    {
        if (editing == null) return;
        hud.StopCoroutine(editing);
        editing = null;
        foreach (var move in draftMoves) move.Tick(1);
        draftMoves.Clear();
        HideSlips();
    }

    internal void RefreshDraft(DraftQueueBarView bar, DraftQueuePreview preview, bool interactive)
    {
        var old = bar.Current;
        int n = old?.Slots.Count ?? 0;
        int m = preview?.Slots.Count ?? 0;
        bool changed = n != m;
        for (int i = 0; i < m && !changed; ++i)
            changed = old.Slots[i].Message != preview.Slots[i].Message;
        if (changed) StopDraft();
        if (changed && interactive && !Busy) hud.PlayCardSound(0);
        if (Reduced || !changed || Busy || !interactive || !bar.isActiveAndEnabled || layer == null)
        {
            bar.Refresh(preview, interactive);
            return;
        }

        var positions = new Dictionary<MessageInstance, Vector2>();
        for (int i = 0; i < n; ++i)
        {
            var slot = bar.SlotGroup(i);
            if (slot != null) positions[old.Slots[i].Message] = Center((RectTransform)slot.transform);
        }
        bar.Refresh(preview, interactive);
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)bar.transform);
        int used = 0;
        for (int i = 0; i < m; ++i)
        {
            var card = preview.Slots[i].Message;
            var group = bar.SlotGroup(i);
            if (group == null) continue;
            var rect = (RectTransform)group.transform;
            Vector2 target = Center(rect);
            if (positions.TryGetValue(card, out var source))
            {
                positions.Remove(card);
                if ((source-target).sqrMagnitude < 1) continue;
                Vector2 delta = rect.parent.InverseTransformVector(layer.TransformVector(source-target));
                draftMoves.Add(new DraftMove { Slot = group, From = rect.anchoredPosition+delta, To = rect.anchoredPosition });
            }
            else if (Find(card) is MessageItemView item)
                draftMoves.Add(new DraftMove { Slot = group, From = Center(item), To = target, Marker = UseSlip(used++,Ink(card)) });
        }
        foreach (var pair in positions)
        {
            var item = Find(pair.Key);
            if (item == null) continue;
            draftMoves.Add(new DraftMove { Withdrawing = true, From = pair.Value, To = Center(item), Marker = UseSlip(used++,Ink(pair.Key)) });
        }
        if (draftMoves.Count != 0) editing = hud.StartCoroutine(EditDraft());
    }

    private IEnumerator EditDraft()
    {
        for (float t = 0; t < .15f; t += Time.unscaledDeltaTime)
        {
            foreach (var move in draftMoves) move.Tick(t/.15f);
            yield return null;
        }
        foreach (var move in draftMoves) move.Tick(1);
        draftMoves.Clear();
        HideSlips();
        editing = null;
    }

    internal IEnumerator Fuse(SessionContext ctx, CardTransfers fusion, DraftQueuePreview preview)
    {
        Begin(fusion);
        Canvas.ForceUpdateCanvases();
        var a = Find(fusion.Steps[0].Card);
        var b = Find(fusion.Steps[1].Card);
        if (a == null || b == null || !fusion.Matches(ctx)) { Cancel(); yield break; }
        hud.PlayCardSound(0);
        Vector2 pa = Center(a), pb = Center(b);
        var one = UseSlip(0, Ink(a.BoundMessage));
        var two = UseSlip(1, Ink(b.BoundMessage));
        // 在保留槽合拢，再让新的消息与其他手牌一起回到最终布局位置。
        for (float t = 0; t < (Reduced ? .05f : .15f); t += Time.unscaledDeltaTime)
        {
            float u = Ease(t / (Reduced ? .05f : .15f));
            a.Travel(Vector2.up * (12*u), 1-Ease(u*1.65f));
            b.Travel(new Vector2(-18*u, 12*u), 1-Ease(u*1.65f));
            float alpha = Ease(u*3);
            one.Place(pa + Vector2.up*(16*Arc(u)), 116-26*u, alpha, 4*Arc(u));
            two.Place(Vector2.Lerp(pb, pa, u) + Vector2.up*(36*Arc(u)), 106-16*u, alpha, -5*Arc(u));
            yield return null;
        }
        HideSlips();
        Remember();
        hud.RefreshHand(ctx, preview);
        yield return Arrive(pa);
        Cancel();
    }

    // 发送与原有回执共用 0.32 秒，不在每句话前后再加等待。
    internal IEnumerator Send(int index, MessageInstance card, Action delivered)
    {
        if (moves == null) yield break;
        hud.PlayCardSound(1);
        var slot = hud.DraftBar != null ? hud.DraftBar.SlotGroup(index) : null;
        var step = moves.Steps.Find(s => s.Card == card && (s.Action == Kind.Discard || s.Action == Kind.Exhaust));
        if (step.Card != null) departed.Add(card);
        var flight = Leave(step, 0, true);
        for (float t = 0; t < .32f; t += Time.unscaledDeltaTime)
        {
            if (slot != null) slot.alpha = 1 - Ease(Phase(t, .055f, .13f));
            if (t >= .16f && delivered != null)
            {
                delivered();
                delivered = null;
            }
            flight?.Tick(t);
            yield return null;
        }
        if (slot != null) slot.alpha = 0;
        delivered?.Invoke();
        flight?.Tick(1);
        HideSlips();
    }

    private sealed class Departure
    {
        internal BattleCardMotion Owner;
        internal MessageItemView Item;
        internal Slip Slip;
        internal Vector2 Start, End;
        internal bool Sent, Exhaust, Landed;
        internal MessageInstance Card;
        internal float Delay;

        internal void Tick(float time)
        {
            if (Landed || time < Delay || Owner.moves == null) return;
            float t = Phase(time, Delay, Sent ? .32f : .245f);
            float lift = Ease(t/.43f);
            float v = Ease(Phase(t,.12f,.88f));
            var off = new Vector2(Exhaust ? 0 : lift*9, lift*(Sent ? 33 : 12));
            if (Item != null) Item.Travel(off, 1-lift);
            var point = Vector2.Lerp(Start, End, v);
            point.y += (Sent ? 55 : 28)*Arc(v);
            float opacity = Ease(t*5)*(1-Ease(Phase(t,Exhaust ? .51f : .78f,Exhaust ? .49f : .22f)));
            Slip.Place(point, Mathf.Lerp(105, Exhaust ? 12 : 38, v), opacity, -4*Arc(v));
            if (t < 1) return;
            Landed = true;
            (Exhaust ? Owner.moves.Exhaust : Owner.moves.Discard).Add(Card);
            Owner.Counts();
        }
    }

    private Departure Leave(CardTransfers.Step step, int index, bool sent)
    {
        if (step.Card == null) return null;
        bool spent = step.Action == Kind.Exhaust;
        var item = Find(step.Card);
        return new Departure {
            Owner = this, Item = item, Card = step.Card, Sent = sent, Exhaust = spent,
            Slip = UseSlip(index, spent ? Ash : Ink(step.Card)),
            Start = item != null ? Center(item) : Center(handRoot),
            End = Center(spent ? exhaust : discard), Delay = Mathf.Min(.055f, index*.026f)
        };
    }

    internal IEnumerator FinishTurn(SessionContext ctx)
    {
        // 提交后才移动手动弃置、倾听消耗及回合末自动弃置，绝不从当前手牌索引反推。
        if (moves == null || !moves.Matches(ctx)) yield break;
        var rest = new List<Departure>();
        foreach (var step in moves.Steps)
        {
            if (step.Action != Kind.Discard && step.Action != Kind.Exhaust) continue;
            if (departed.Add(step.Card)) rest.Add(Leave(step, rest.Count, false));
        }
        if (rest.Count != 0)
        {
            hud.PlayCardSound(2);
            tokens -= moves.DropCost;
            hud.ShowRemainingCost(tokens, ctx.MaxTokens);
            float duration = rest[rest.Count - 1].Delay + .245f;
            for (float t=0; t<duration; t+=Time.unscaledDeltaTime)
            {
                foreach (var flight in rest) flight.Tick(t);
                yield return null;
            }
            foreach (var flight in rest) flight.Tick(1);
            HideSlips();
        }
        if (moves == null || !moves.Matches(ctx)) { Cancel(); yield break; }
        Remember();
        hud.RefreshHand(ctx, null);
        yield return Arrive();
        Cancel();
    }

    private sealed class Arrival
    {
        internal MessageItemView Item;
        internal Vector2 Offset;
        internal float Start;
        internal bool Retained, FromPile, Counted, Discover;
        internal Slip Slip;
        internal Vector2 Origin, Target;

        internal void Tick(BattleCardMotion owner, float time)
        {
            float t = Phase(time, Start, Retained ? .16f : FromPile ? .215f : Discover ? .28f : .19f);
            if (Retained)
            {
                Item.Travel(Offset*(1-Ease(t)), 1);
                return;
            }
            if (FromPile)
            {
                float v = Ease(t/.84f);
                float a = Ease(t*5) * (1-Ease(Phase(t,.54f,.3f)));
                var center = Vector2.Lerp(Origin, Target, v) + Vector2.up*(34*Arc(v));
                Slip.Place(center, Mathf.Lerp(39, 111, v), a, -3*Arc(v));
                if (t >= 1 && !Counted)
                {
                    Counted = true;
                    owner.moves.Draw.Remove(Item.BoundMessage);
                    owner.Counts();
                }
            }
            if (Discover) Slip.Place(Target, 90+40*t, Arc(t)*.92f);
            float fade = Discover ? Ease(Phase(t,.38f,.62f)) : FromPile ? Ease(Phase(t,.52f,.48f)) : Ease(t);
            Item.Travel(Offset*(1-fade), fade);
        }
    }

    private IEnumerator Arrive(Vector2? fusionFrom = null)
    {
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(handRoot);
        var refill = new Dictionary<MessageInstance, float>();
        float next = 0, washAt = -1;
        MessageInstance discovered = null;
        int recycled = 0;
        if (moves != null)
        {
            foreach (var step in moves.Steps)
            {
                if (step.Action == Kind.Inject)
                {
                    moves.Draw.Add(step.Card);
                    Counts();
                }
                else if (step.Action == Kind.Discover)
                {
                    discovered = step.Card;
                    next += .045f;
                }
                else if (step.Action == Kind.Recycle)
                {
                    // 如果只差一张且待抽池还有一张，根本不会收到 Recycle。
                    washAt = next > 0 ? next + .17f : 0;
                    recycled = step.Count;
                    next = washAt + .24f;
                }
                else if (step.Action == Kind.Draw)
                {
                    refill[step.Card] = next;
                    next += .045f;
                }
            }
        }

        float duration = 0;
        int used = 0;
        Vector2 origin = Center(draw);
        for (int i=0; i<hand.ActiveCount; i++)
        {
            var view = hand.Items[i];
            var card = view.BoundMessage;
            Vector2 goal = Center(view);
            var arrival = new Arrival { Item = view, Target = goal };
            if (previous.TryGetValue(card, out var start))
            {
                arrival.Retained = true;
                arrival.Offset = start-goal;
                if (arrival.Offset.sqrMagnitude < .5f) continue;
                duration = Mathf.Max(duration, .18f);
            }
            else if (refill.TryGetValue(card, out var delay))
            {
                arrival.FromPile = true;
                arrival.Start = delay;
                arrival.Slip = UseSlip(used++, Ink(card));
                arrival.Origin = origin;
                arrival.Offset = new Vector2(-11,-9);
                duration = Mathf.Max(duration, delay+.215f);
            }
            else
            {
                // 固定起手、融合产物、探索获得的消息没有从待抽池扣牌。
                arrival.Discover = card == discovered;
                if (arrival.Discover) arrival.Slip = UseSlip(used++,new Color32(255,178,65,255));
                arrival.Start = opening != null ? .047f*i : 0;
                arrival.Offset = fusionFrom.HasValue ? fusionFrom.Value-goal : Vector2.down*19;
                duration = Mathf.Max(duration, arrival.Start+(arrival.Discover ? .28f : .19f));
            }
            arrivals.Add(arrival);
        }

        int copies = Mathf.Min(3, recycled);
        for (int k=0; k<copies; ++k) UseSlip(used+k, Sage);
        var from = Center(discard);
        bool washed = false;
        for (float t=0; Busy; t+=Time.unscaledDeltaTime)
        {
            // 低帧率跨过回洗边界时，先把前一批到位的牌从显示池移除。
            if (copies>0 && !washed && t>=washAt)
                foreach (var arrival in arrivals)
                    if (arrival.FromPile && !arrival.Counted && arrival.Start < washAt) arrival.Tick(this, washAt+.001f);
            if (copies>0 && t>=washAt)
            {
                float elapsed = t-washAt;
                for (int k=0; k<copies; ++k)
                {
                    float u = Phase(elapsed, .02f*k, .215f);
                    float v = Ease(u);
                    // 沿输入区上缘掠过，不能让牌影遮住正在阅读的聊天正文。
                    Vector2 p = Vector2.Lerp(from, origin, v) + Vector2.down*((90+8*k)*Arc(v));
                    slips[used+k].Place(p, 55, .94f*Ease(u*6)*Ease((1-u)*6), 6*Arc(u));
                }
                if (!washed && elapsed>=.235f)
                {
                    moves.Draw.AddRange(moves.Discard);
                    moves.Discard.Clear();
                    hud.PlayCardSound(2);
                    washed = true;
                    Counts();
                }
            }
            foreach (var arrival in arrivals) arrival.Tick(this,t);
            if (t >= duration) break;
            yield return null;
        }
    }
}
