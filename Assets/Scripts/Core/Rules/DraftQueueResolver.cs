using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// 新战斗循环核心解算器（预览与正式结算 100% 共用同一套分组、动态算费、合并、排列角色、特质与解读规则）：
/// - 单回合 1~4 张待发牌排布；
/// - 暖橙 / 青绿 / 靛紫同色相邻自动合并，【桥接】牌无视颜色焊连左右，灰雾杂讯在【杂讯吞噬】规则下可并入基础色；
/// - 动态从左到右算费（支持先回费/合并返费再接高费），任一槽位剩余 Token &lt; 0 即标红拦截发送；
/// - 同步结算对手性格特质（怕刷屏 / 拒小作文 / 敏锐边界）与我方上下文解读规则。
/// </summary>
public static class DraftQueueResolver
{
    public const int MaxDraftSlots = 4;

    private sealed class PacketGroup
    {
        public int PacketIndex;
        public CardColor PrimaryColor;
        public readonly List<int> QueueSlotIndices = new List<int>();
        public readonly List<int> HandIndices = new List<int>();
        public readonly List<MessageInstance> Cards = new List<MessageInstance>();
        public bool IsMerged => Cards.Count >= 2;
    }

    private struct CardResolvedEffects
    {
        public DistanceFitState FitState;
        public bool ShieldProtectedBacklash;
        public readonly List<SessionEffect> Effects;

        public CardResolvedEffects(DistanceFitState fitState, bool shieldProtectedBacklash)
        {
            FitState = fitState;
            ShieldProtectedBacklash = shieldProtectedBacklash;
            Effects = new List<SessionEffect>(6);
        }
    }

    /// <summary>无副作用模拟整条待发草稿队列的合并分组、动态费用、路径避雷与最终落点</summary>
    public static DraftQueuePreview SimulateQueue(SessionContext ctx, IReadOnlyList<int> handIndices)
    {
        if (ctx != null && ctx.UsesFusion) return FusionTurn.Preview(ctx, handIndices, null, null);
        DraftQueuePreview preview = new DraftQueuePreview();
        if (ctx == null || ctx.CaseConfig == null) return preview;

        preview.StartDistance = ctx.CurrentDistance;
        preview.PredictedDistance = ctx.CurrentDistance;
        preview.PredictedBarrierAfter = ctx.CurrentBarrier;
        preview.PredictedStabilityAfter = ctx.CurrentStability;
        preview.StartTokens = ctx.CurrentTokens;
        preview.MaxTokens = ctx.MaxTokens;
        preview.RemainingTokens = ctx.CurrentTokens;

        PartnerIntentSO currentIntent = ctx.CurrentIntent;
        preview.PredictedDistanceIsDanger = currentIntent != null && currentIntent.IsDanger(ctx.CurrentDistance, ctx.MaxDistance);

        if (handIndices == null || handIndices.Count == 0)
            return preview;

        List<PacketGroup> groups = BuildPacketGroups(ctx, handIndices, out List<int> validHandIndices, out List<MessageInstance> validCards);
        if (groups.Count == 0)
            return preview;

        // 建立模拟用未入队手牌快照，用于准确估算 ConsumeHandByCategory 转化张数
        HashSet<int> queuedInstanceIds = new HashSet<int>();
        for (int i = 0; i < validCards.Count; i++)
            queuedInstanceIds.Add(validCards[i].InstanceId);

        List<MessageInstance> simRemainingHand = new List<MessageInstance>();
        for (int i = 0; i < ctx.Hand.Count; i++)
        {
            MessageInstance inst = ctx.Hand[i];
            if (inst != null && !queuedInstanceIds.Contains(inst.InstanceId))
                simRemainingHand.Add(inst);
        }

        int simTokens = ctx.CurrentTokens;
        int simBarrier = ctx.CurrentBarrier;
        int simStability = ctx.CurrentStability;
        int simDistance = ctx.CurrentDistance;
        int maxDist = ctx.MaxDistance;
        int minLocked = ctx.MinLockedDistance;
        int maxBarrier = ctx.MaxBarrier;
        int maxStability = ctx.MaxStability;

        bool disableAutoMerge = ctx.HasClueRule(ClueBattleRuleType.DisableAutoMergeForPacketBonus);
        int bonusBarrierPerMerge = ctx.GetClueRuleTotalValue(ClueBattleRuleType.BonusBarrierPerMerge);
        int coolProtectHeal = ctx.GetClueRuleTotalValue(ClueBattleRuleType.CoolProtectsNext);
        int packetBonusWhenNoMerge = ctx.GetClueRuleTotalValue(ClueBattleRuleType.DisableAutoMergeForPacketBonus);
        int absorbGrayValue = ctx.GetClueRuleTotalValue(ClueBattleRuleType.AbsorbGrayNoise);
        int mergeTokenRefund = ctx.GetClueRuleTotalValue(ClueBattleRuleType.MergeTokenRefund);

        bool hasAntiSpam = ctx.TryGetPartnerTrait(PartnerTraitType.AntiSpam, out PartnerBattleTrait antiSpamTrait);
        bool hasAntiEssay = ctx.TryGetPartnerTrait(PartnerTraitType.AntiEssay, out PartnerBattleTrait antiEssayTrait);
        bool hasPathMine = ctx.TryGetPartnerTrait(PartnerTraitType.PathMine, out PartnerBattleTrait pathMineTrait);

        int totalAntiSpamAdded = 0;
        int totalAntiEssayDamage = 0;
        int totalPathMineDamage = 0;

        bool nextPacketShielded = false;
        CardColor? previousPacketColor = null;
        bool sessionEndedEarly = false;

        for (int p = 0; p < groups.Count; p++)
        {
            PacketGroup grp = groups[p];
            bool isFirstPacket = p == 0;
            bool isLastPacket = p == groups.Count - 1;

            DraftPacketPreview pktPreview = new DraftPacketPreview
            {
                PacketIndex = p,
                PrimaryColor = grp.PrimaryColor,
                BarrierBefore = simBarrier,
                DistanceBefore = simDistance
            };

            bool shielded = nextPacketShielded;
            nextPacketShielded = false;

            int packetBarrierDelta = 0;
            int packetStabilityDelta = 0;
            int packetDistanceDelta = 0;
            bool packetPushToMax = false;
            bool packetGrantsNextShield = false;
            bool packetTriggeredComplete = false;

            if (previousPacketColor == CardColor.Cool && coolProtectHeal > 0)
            {
                shielded = true;
                packetStabilityDelta += coolProtectHeal;
                pktPreview.Notices.Add($"顺毛留白 +{coolProtectHeal}稳");
            }

            pktPreview.ShieldApplied = shielded;

            int packetStartDistance = simDistance;
            int packetStartBarrier = simBarrier;

            for (int c = 0; c < grp.Cards.Count; c++)
            {
                MessageInstance inst = grp.Cards[c];
                MessageSO data = inst.Data;
                int slotIdx = grp.QueueSlotIndices[c];
                int handIdx = grp.HandIndices[c];

                int cost = Math.Max(0, data.tokenCost);
                simTokens -= cost;
                preview.TotalTokenSpent += cost;

                bool slotDeficit = simTokens < 0;
                int deficitAmt = slotDeficit ? -simTokens : 0;
                if (slotDeficit) preview.HasTokenDeficit = true;

                DistanceFitState rawFit = data.EvaluateFit(packetStartDistance, maxDist, packetStartBarrier);
                bool slotLocked = rawFit == DistanceFitState.Locked;
                if (slotLocked) preview.HasLockedCard = true;

                int cardTokenRefund = 0;
                if (!slotLocked && !sessionEndedEarly)
                {
                    CardResolvedEffects resolved = ResolveCardEffects(data, rawFit, grp.IsMerged, isFirstPacket, isLastPacket, shielded);
                    rawFit = resolved.FitState;
                    if (resolved.ShieldProtectedBacklash)
                        pktPreview.Notices.Add("免反噬");

                    for (int e = 0; e < resolved.Effects.Count; e++)
                    {
                        SessionEffect eff = resolved.Effects[e];
                        if (eff == null) continue;
                        switch (eff.type)
                        {
                            case SessionEffectType.ModifyTokens:
                                simTokens += eff.amount;
                                cardTokenRefund += eff.amount;
                                if (eff.amount > 0) preview.TotalTokenRefunded += eff.amount;
                                break;
                            case SessionEffectType.ModifyBarrier:
                                packetBarrierDelta += eff.amount;
                                break;
                            case SessionEffectType.ModifyStability:
                                packetStabilityDelta += eff.amount;
                                break;
                            case SessionEffectType.ModifyDistance:
                                packetDistanceDelta += eff.amount;
                                break;
                            case SessionEffectType.SetDistanceToMax:
                                packetPushToMax = true;
                                break;
                            case SessionEffectType.GrantNextPacketShield:
                                packetGrantsNextShield = true;
                                break;
                            case SessionEffectType.TriggerSessionComplete:
                                packetTriggeredComplete = true;
                                break;
                            case SessionEffectType.ConsumeHandByCategory:
                                int matched = SimulateConsumeHandByColor(simRemainingHand, eff.ResolvedTargetColor);
                                if (matched > 0)
                                {
                                    packetBarrierDelta += matched * eff.amount;
                                    packetDistanceDelta += matched * eff.secondaryAmount;
                                }
                                else if (eff.fallbackAmount != 0)
                                {
                                    packetBarrierDelta += eff.fallbackAmount;
                                }
                                break;
                        }
                    }
                }

                DraftSlotPreview slotPrev = new DraftSlotPreview
                {
                    QueueSlotIndex = slotIdx,
                    HandIndex = handIdx,
                    Message = inst,
                    PacketIndex = p,
                    FitState = rawFit,
                    TokenCost = cost,
                    TokenDeltaAfterCard = cardTokenRefund,
                    RemainingTokensAfter = simTokens,
                    HasTokenDeficit = slotDeficit,
                    DeficitAmount = deficitAmt,
                    IsLocked = slotLocked
                };
                preview.Slots.Add(slotPrev);
                pktPreview.Slots.Add(slotPrev);
            }

            if (!sessionEndedEarly)
            {
                // 局外多义解读规则
                if (grp.IsMerged)
                {
                    if (bonusBarrierPerMerge > 0)
                    {
                        packetBarrierDelta -= bonusBarrierPerMerge;
                        pktPreview.Notices.Add($"深度安抚 -{bonusBarrierPerMerge}");
                    }
                    if (mergeTokenRefund > 0)
                    {
                        simTokens += mergeTokenRefund;
                        preview.TotalTokenRefunded += mergeTokenRefund;
                        if (pktPreview.Slots.Count > 0)
                            pktPreview.Slots[pktPreview.Slots.Count - 1].RemainingTokensAfter = simTokens;
                        pktPreview.Notices.Add($"合并回费 +{mergeTokenRefund}T");
                    }
                    if (absorbGrayValue > 0)
                    {
                        int grayCount = CountColorInPacket(grp, CardColor.Gray);
                        if (grayCount > 0)
                        {
                            int bonus = grayCount * absorbGrayValue;
                            packetBarrierDelta -= bonus;
                            pktPreview.Notices.Add($"杂讯吞噬 -{bonus}");
                        }
                    }
                }

                if (disableAutoMerge && packetBonusWhenNoMerge > 0 && !packetTriggeredComplete)
                {
                    packetBarrierDelta -= packetBonusWhenNoMerge;
                    pktPreview.Notices.Add($"紧追 -{packetBonusWhenNoMerge}");
                }

                // 对手性格特质（核心真心终结包不触发阻挠特质）
                if (!packetTriggeredComplete)
                {
                    if (hasAntiSpam && antiSpamTrait.value > 0)
                    {
                        packetBarrierDelta += antiSpamTrait.value;
                        totalAntiSpamAdded += antiSpamTrait.value;
                        pktPreview.Notices.Add($"怕刷屏 +{antiSpamTrait.value}");
                    }

                    if (hasAntiEssay && grp.Cards.Count >= Math.Max(3, antiEssayTrait.threshold) && antiEssayTrait.value > 0)
                    {
                        if (!shielded)
                        {
                            packetStabilityDelta -= antiEssayTrait.value;
                            totalAntiEssayDamage += antiEssayTrait.value;
                            pktPreview.Notices.Add($"拒小作文 -{antiEssayTrait.value}稳");
                        }
                        else
                        {
                            pktPreview.Notices.Add("免拒小作文");
                        }
                    }
                }

                int barrierBefore = simBarrier;
                simBarrier = Math.Max(0, Math.Min(maxBarrier, simBarrier + packetBarrierDelta));

                int distBefore = simDistance;
                int minAllowed = simBarrier <= 0 ? 0 : minLocked;
                if (packetPushToMax)
                    simDistance = maxDist;
                else if (packetDistanceDelta != 0)
                    simDistance = Math.Max(minAllowed, Math.Min(maxDist, simDistance + packetDistanceDelta));

                // 检查单包跨格跳过危险格
                if (currentIntent != null)
                {
                    CollectSkippedDangerTiles(distBefore, simDistance, maxDist, currentIntent, pktPreview.SkippedDangerTiles);
                    for (int s = 0; s < pktPreview.SkippedDangerTiles.Count; s++)
                    {
                        if (!preview.SkippedDangerTiles.Contains(pktPreview.SkippedDangerTiles[s]))
                            preview.SkippedDangerTiles.Add(pktPreview.SkippedDangerTiles[s]);
                    }

                    // 敏锐边界：若非最后一个气泡停在危险格上（属于“经过”危险格），立即触发路径反噬
                    if (hasPathMine && !isLastPacket && !packetTriggeredComplete && currentIntent.IsDanger(simDistance, maxDist))
                    {
                        int mineDmg = Math.Max(1, pathMineTrait.value);
                        if (!shielded)
                        {
                            packetStabilityDelta -= mineDmg;
                            totalPathMineDamage += mineDmg;
                            pktPreview.Notices.Add($"踩中边界 -{mineDmg}稳");
                        }
                        else
                        {
                            pktPreview.Notices.Add("护盾过险");
                        }
                    }
                }

                int stabBefore = simStability;
                simStability = Math.Max(0, Math.Min(maxStability, simStability + packetStabilityDelta));

                pktPreview.BarrierDelta = simBarrier - barrierBefore;
                pktPreview.StabilityDelta = simStability - stabBefore;
                pktPreview.DistanceAfter = simDistance;
                pktPreview.RemainingTokensAfterPacket = simTokens;
                pktPreview.TriggeredComplete = packetTriggeredComplete;
                pktPreview.GrantsNextShield = packetGrantsNextShield;

                if (packetGrantsNextShield)
                    nextPacketShielded = true;
                previousPacketColor = grp.PrimaryColor;

                if (packetTriggeredComplete || simStability <= 0)
                {
                    sessionEndedEarly = true;
                    if (packetTriggeredComplete)
                        preview.WillTriggerComplete = true;
                }
            }
            else
            {
                pktPreview.DistanceAfter = simDistance;
                pktPreview.RemainingTokensAfterPacket = simTokens;
            }

            preview.Packets.Add(pktPreview);
        }

        preview.PredictedDistance = simDistance;
        preview.PredictedBarrierAfter = simBarrier;
        preview.PredictedBarrierDelta = simBarrier - ctx.CurrentBarrier;
        preview.PredictedStabilityAfter = simStability;
        preview.PredictedStabilityDelta = simStability - ctx.CurrentStability;
        preview.RemainingTokens = simTokens;
        preview.PredictedDistanceIsDanger = !preview.WillTriggerComplete && currentIntent != null && currentIntent.IsDanger(simDistance, maxDist);

        if (totalAntiSpamAdded > 0)
            preview.TriggeredTraitNotices.Add($"⚠ 怕刷屏+{totalAntiSpamAdded}");
        if (totalAntiEssayDamage > 0)
            preview.TriggeredTraitNotices.Add($"⚠ 拒小作文-{totalAntiEssayDamage}稳");
        if (totalPathMineDamage > 0)
            preview.TriggeredTraitNotices.Add($"⚠ 敏锐边界-{totalPathMineDamage}稳");

        return preview;
    }

    /// <summary>正式执行整条草稿队列：严格复用 SimulateQueue 规则逐包结算并写回 SessionContext</summary>
    public static DraftQueueCommitResult ExecuteQueue(SessionContext ctx, IReadOnlyList<int> handIndices)
    {
        if (ctx != null && ctx.UsesFusion)
            return new DraftQueueCommitResult { FailureReason = "请通过状态机提交本轮计划" };
        DraftQueueCommitResult result = new DraftQueueCommitResult();
        if (ctx == null || ctx.CaseConfig == null)
        {
            result.Success = false;
            result.FailureReason = "会话尚未初始化";
            return result;
        }

        if (handIndices == null || handIndices.Count == 0)
        {
            result.Success = false;
            result.FailureReason = "请至少排入 1 张待发话术卡";
            return result;
        }

        DraftQueuePreview check = SimulateQueue(ctx, handIndices);
        if (check.HasLockedCard)
        {
            result.Success = false;
            result.FailureReason = "队列中存在当前距离或心防未满足的卡牌";
            return result;
        }
        if (check.HasTokenDeficit)
        {
            result.Success = false;
            result.FailureReason = "队列费用超支，请调整排布顺序或移除高费牌";
            return result;
        }
        if (!check.CanCommit)
        {
            result.Success = false;
            result.FailureReason = "当前草稿队列不可发送";
            return result;
        }

        List<PacketGroup> groups = BuildPacketGroups(ctx, handIndices, out _, out List<MessageInstance> validCards);
        if (groups.Count == 0)
        {
            result.Success = false;
            result.FailureReason = "待发队列无效";
            return result;
        }

        bool wasBarrierPositive = ctx.CurrentBarrier > 0;
        int startDistance = ctx.CurrentDistance;
        int startBarrier = ctx.CurrentBarrier;
        int startStability = ctx.CurrentStability;
        result.DistanceBefore = startDistance;

        // 一次性将队列中的牌从手牌中取出，避免索引偏移或被转化牌误消耗
        for (int i = 0; i < validCards.Count; i++)
            ctx.RemoveInstanceFromHand(validCards[i]);

        int runningTokens = ctx.CurrentTokens;
        int maxDist = ctx.MaxDistance;
        PartnerIntentSO currentIntent = ctx.CurrentIntent;

        bool disableAutoMerge = ctx.HasClueRule(ClueBattleRuleType.DisableAutoMergeForPacketBonus);
        int bonusBarrierPerMerge = ctx.GetClueRuleTotalValue(ClueBattleRuleType.BonusBarrierPerMerge);
        int coolProtectHeal = ctx.GetClueRuleTotalValue(ClueBattleRuleType.CoolProtectsNext);
        int packetBonusWhenNoMerge = ctx.GetClueRuleTotalValue(ClueBattleRuleType.DisableAutoMergeForPacketBonus);
        int absorbGrayValue = ctx.GetClueRuleTotalValue(ClueBattleRuleType.AbsorbGrayNoise);
        int mergeTokenRefund = ctx.GetClueRuleTotalValue(ClueBattleRuleType.MergeTokenRefund);
        int openerDrawBonus = ctx.GetClueRuleTotalValue(ClueBattleRuleType.OpenerDrawBonus);

        bool hasAntiSpam = ctx.TryGetPartnerTrait(PartnerTraitType.AntiSpam, out PartnerBattleTrait antiSpamTrait);
        bool hasAntiEssay = ctx.TryGetPartnerTrait(PartnerTraitType.AntiEssay, out PartnerBattleTrait antiEssayTrait);
        bool hasPathMine = ctx.TryGetPartnerTrait(PartnerTraitType.PathMine, out PartnerBattleTrait pathMineTrait);

        bool nextPacketShielded = false;
        CardColor? previousPacketColor = null;
        bool stopped = false;

        for (int p = 0; p < groups.Count; p++)
        {
            PacketGroup grp = groups[p];
            if (stopped)
            {
                // 提前胜负后，剩余已出队卡牌归入弃牌堆
                for (int c = 0; c < grp.Cards.Count; c++)
                    ctx.MoveToDiscard(grp.Cards[c]);
                continue;
            }

            bool isFirstPacket = p == 0;
            bool isLastPacket = p == groups.Count - 1;
            bool shielded = nextPacketShielded;
            nextPacketShielded = false;

            DraftPacketExecutionResult pktRes = new DraftPacketExecutionResult
            {
                PacketIndex = p,
                PrimaryColor = grp.PrimaryColor,
                DistanceBefore = ctx.CurrentDistance
            };
            pktRes.SentMessages.AddRange(grp.Cards);
            pktRes.CombinedAgentLine = CombineAgentLines(grp.Cards);

            int packetBarrierDelta = 0;
            int packetStabilityDelta = 0;
            int packetDistanceDelta = 0;
            bool packetPushToMax = false;
            int packetDraws = 0;
            int packetNextTurnDraws = 0;
            int packetConsumed = 0;
            bool packetGrantsNextShield = false;
            bool packetTriggeredComplete = false;

            if (previousPacketColor == CardColor.Cool && coolProtectHeal > 0)
            {
                shielded = true;
                packetStabilityDelta += coolProtectHeal;
                pktRes.Notices.Add($"顺毛留白 +{coolProtectHeal}稳");
            }

            int packetStartDistance = ctx.CurrentDistance;
            int packetStartBarrier = ctx.CurrentBarrier;
            DistanceFitState highlightFit = DistanceFitState.Normal;
            string resolvedPartnerReply = null;

            for (int c = 0; c < grp.Cards.Count; c++)
            {
                MessageInstance inst = grp.Cards[c];
                MessageSO data = inst.Data;

                runningTokens = Math.Max(0, runningTokens - Math.Max(0, data.tokenCost));

                DistanceFitState rawFit = data.EvaluateFit(packetStartDistance, maxDist, packetStartBarrier);
                CardResolvedEffects resolved = ResolveCardEffects(data, rawFit, grp.IsMerged, isFirstPacket, isLastPacket, shielded);
                DistanceFitState fit = resolved.FitState;

                if (fit == DistanceFitState.Backlash)
                    highlightFit = DistanceFitState.Backlash;
                else if (fit == DistanceFitState.SweetSpot && highlightFit != DistanceFitState.Backlash)
                    highlightFit = DistanceFitState.SweetSpot;

                if (resolved.ShieldProtectedBacklash)
                    pktRes.Notices.Add("免反噬");

                string candidateReply = ResolvePartnerReplyLine(ctx, data, fit);
                if (!string.IsNullOrWhiteSpace(candidateReply))
                    resolvedPartnerReply = candidateReply;

                for (int e = 0; e < resolved.Effects.Count; e++)
                {
                    SessionEffect eff = resolved.Effects[e];
                    if (eff == null) continue;
                    switch (eff.type)
                    {
                        case SessionEffectType.ModifyTokens:
                            runningTokens = Math.Max(0, runningTokens + eff.amount);
                            break;
                        case SessionEffectType.ModifyBarrier:
                            packetBarrierDelta += eff.amount;
                            break;
                        case SessionEffectType.ModifyStability:
                            packetStabilityDelta += eff.amount;
                            break;
                        case SessionEffectType.ModifyDistance:
                            packetDistanceDelta += eff.amount;
                            break;
                        case SessionEffectType.SetDistanceToMax:
                            packetPushToMax = true;
                            break;
                        case SessionEffectType.DrawMessages:
                            packetDraws += Math.Max(0, eff.amount);
                            break;
                        case SessionEffectType.ModifyNextTurnDraw:
                            packetNextTurnDraws += Math.Max(0, eff.amount);
                            break;
                        case SessionEffectType.GrantNextPacketShield:
                            packetGrantsNextShield = true;
                            break;
                        case SessionEffectType.InjectMessageToDiscard:
                            ctx.InjectExtraMessagesToDiscard(eff.targetMessageId, Math.Max(1, eff.amount));
                            break;
                        case SessionEffectType.ConsumeHandByCategory:
                            int consumed = ctx.ConsumeHandByColor(eff.ResolvedTargetColor);
                            packetConsumed += consumed;
                            if (consumed > 0)
                            {
                                packetBarrierDelta += consumed * eff.amount;
                                packetDistanceDelta += consumed * eff.secondaryAmount;
                            }
                            else if (eff.fallbackAmount != 0)
                            {
                                packetBarrierDelta += eff.fallbackAmount;
                            }
                            break;
                        case SessionEffectType.TriggerSessionComplete:
                            packetTriggeredComplete = true;
                            break;
                    }
                }
            }

            // 局外多义解读被动规则
            if (grp.IsMerged)
            {
                if (bonusBarrierPerMerge > 0)
                {
                    packetBarrierDelta -= bonusBarrierPerMerge;
                    pktRes.Notices.Add($"深度安抚 -{bonusBarrierPerMerge}");
                }
                if (mergeTokenRefund > 0)
                {
                    runningTokens += mergeTokenRefund;
                    pktRes.Notices.Add($"合并回费 +{mergeTokenRefund}T");
                }
                if (absorbGrayValue > 0)
                {
                    int grayCount = CountColorInPacket(grp, CardColor.Gray);
                    if (grayCount > 0)
                    {
                        int bonus = grayCount * absorbGrayValue;
                        packetBarrierDelta -= bonus;
                        pktRes.Notices.Add($"杂讯吞噬 -{bonus}");
                    }
                }
            }

            if (disableAutoMerge && packetBonusWhenNoMerge > 0 && !packetTriggeredComplete)
            {
                packetBarrierDelta -= packetBonusWhenNoMerge;
                pktRes.Notices.Add($"紧追 -{packetBonusWhenNoMerge}");
            }

            if (isFirstPacket && openerDrawBonus > 0)
            {
                packetNextTurnDraws += openerDrawBonus;
                pktRes.Notices.Add($"先声夺人 下轮抽+{openerDrawBonus}");
            }

            // 对手性格特质
            if (!packetTriggeredComplete)
            {
                if (hasAntiSpam && antiSpamTrait.value > 0)
                {
                    packetBarrierDelta += antiSpamTrait.value;
                    pktRes.Notices.Add($"怕刷屏 +{antiSpamTrait.value}");
                }

                if (hasAntiEssay && grp.Cards.Count >= Math.Max(3, antiEssayTrait.threshold) && antiEssayTrait.value > 0)
                {
                    if (!shielded)
                    {
                        packetStabilityDelta -= antiEssayTrait.value;
                        pktRes.Notices.Add($"拒小作文 -{antiEssayTrait.value}稳");
                    }
                    else
                    {
                        pktRes.Notices.Add("免拒小作文");
                    }
                }
            }

            int barrierBefore = ctx.CurrentBarrier;
            ctx.AdjustBarrierRaw(packetBarrierDelta);

            int distBefore = ctx.CurrentDistance;
            if (packetPushToMax)
                ctx.SetDistanceClamped(maxDist);
            else if (packetDistanceDelta != 0)
                ctx.SetDistanceClamped(ctx.CurrentDistance + packetDistanceDelta);

            if (currentIntent != null)
            {
                CollectSkippedDangerTiles(distBefore, ctx.CurrentDistance, maxDist, currentIntent, pktRes.SkippedDangerTiles);
                if (pktRes.SkippedDangerTiles.Count > 0)
                    pktRes.Notices.Add($"跨过危险格 {string.Join("/", pktRes.SkippedDangerTiles)}");

                if (hasPathMine && !isLastPacket && !packetTriggeredComplete && currentIntent.IsDanger(ctx.CurrentDistance, maxDist))
                {
                    int mineDmg = Math.Max(1, pathMineTrait.value);
                    if (!shielded)
                    {
                        packetStabilityDelta -= mineDmg;
                        pktRes.Notices.Add($"敏锐边界 -{mineDmg}稳");
                    }
                    else
                    {
                        pktRes.Notices.Add("护盾过险");
                    }
                }
            }

            int stabBefore = ctx.CurrentStability;
            ctx.AdjustStabilityRaw(packetStabilityDelta);

            if (packetDraws > 0)
                pktRes.MessagesDrawn = ctx.DrawMessages(packetDraws);
            if (packetNextTurnDraws > 0)
            {
                ctx.AddNextTurnBonusDraw(packetNextTurnDraws);
                pktRes.NextTurnBonusDraw = packetNextTurnDraws;
            }

            // 结算完把卡牌归入弃牌或消耗堆
            for (int c = 0; c < grp.Cards.Count; c++)
            {
                MessageInstance inst = grp.Cards[c];
                bool absorbedGray = grp.IsMerged && absorbGrayValue > 0 && inst.Data.color == CardColor.Gray;
                if (inst.Data.exhaustOnSend || ctx.ExhaustSentCards || absorbedGray)
                    ctx.MoveToExhaust(inst);
                else
                    ctx.MoveToDiscard(inst);
            }

            pktRes.HighlightFitState = highlightFit;
            pktRes.PartnerReplyLine = resolvedPartnerReply;
            pktRes.BarrierDelta = ctx.CurrentBarrier - barrierBefore;
            pktRes.StabilityDelta = ctx.CurrentStability - stabBefore;
            pktRes.DistanceAfter = ctx.CurrentDistance;
            pktRes.ConsumedCount = packetConsumed;
            pktRes.TriggeredComplete = packetTriggeredComplete;
            pktRes.Summary = BuildPacketSummary(pktRes);

            result.PacketResults.Add(pktRes);

            if (packetGrantsNextShield)
                nextPacketShielded = true;
            previousPacketColor = grp.PrimaryColor;

            if (packetTriggeredComplete)
            {
                result.TriggeredComplete = true;
                stopped = true;
            }
            else if (ctx.CurrentStability <= 0)
            {
                result.ConnectionBroken = true;
                stopped = true;
            }
        }

        ctx.SetTokens(runningTokens);
        result.RetrievedCoreDraftCount = ctx.TryRetrieveReadyCoreDrafts();
        result.ZeroBarrierJustUnlocked = wasBarrierPositive && ctx.ZeroDistanceUnlocked;
        result.DistanceAfter = ctx.CurrentDistance;
        result.TotalBarrierDelta = ctx.CurrentBarrier - startBarrier;
        result.TotalStabilityDelta = ctx.CurrentStability - startStability;
        result.Success = true;
        result.Summary = BuildCommitSummary(result);
        return result;
    }

    private static List<PacketGroup> BuildPacketGroups(
        SessionContext ctx,
        IReadOnlyList<int> handIndices,
        out List<int> validHandIndices,
        out List<MessageInstance> validCards)
    {
        List<PacketGroup> groups = new List<PacketGroup>();
        validHandIndices = new List<int>();
        validCards = new List<MessageInstance>();

        if (ctx == null || handIndices == null) return groups;

        HashSet<int> seen = new HashSet<int>();
        for (int i = 0; i < handIndices.Count && validCards.Count < MaxDraftSlots; i++)
        {
            int hIdx = handIndices[i];
            if (hIdx < 0 || hIdx >= ctx.Hand.Count || !seen.Add(hIdx)) continue;
            MessageInstance inst = ctx.Hand[hIdx];
            if (inst == null || inst.Data == null) continue;
            validHandIndices.Add(hIdx);
            validCards.Add(inst);
        }

        if (validCards.Count == 0) return groups;

        bool disableAutoMerge = ctx.HasClueRule(ClueBattleRuleType.DisableAutoMergeForPacketBonus);
        bool absorbGray = ctx.HasClueRule(ClueBattleRuleType.AbsorbGrayNoise);

        PacketGroup current = new PacketGroup { PacketIndex = 0 };
        current.QueueSlotIndices.Add(0);
        current.HandIndices.Add(validHandIndices[0]);
        current.Cards.Add(validCards[0]);
        groups.Add(current);

        for (int i = 1; i < validCards.Count; i++)
        {
            MessageSO prev = validCards[i - 1].Data;
            MessageSO curr = validCards[i].Data;

            if (ShouldMergeAdjacent(prev, curr, disableAutoMerge, absorbGray))
            {
                current.QueueSlotIndices.Add(i);
                current.HandIndices.Add(validHandIndices[i]);
                current.Cards.Add(validCards[i]);
            }
            else
            {
                current = new PacketGroup { PacketIndex = groups.Count };
                current.QueueSlotIndices.Add(i);
                current.HandIndices.Add(validHandIndices[i]);
                current.Cards.Add(validCards[i]);
                groups.Add(current);
            }
        }

        for (int g = 0; g < groups.Count; g++)
            groups[g].PrimaryColor = ResolvePacketPrimaryColor(groups[g]);

        return groups;
    }

    public static bool ShouldMergeAdjacent(MessageSO left, MessageSO right, bool disableAutoMerge, bool absorbGray)
    {
        if (left == null || right == null || left.fusionRole != FusionRole.None || right.fusionRole != FusionRole.None || disableAutoMerge) return false;

        // 桥接卡无视颜色强连左右
        if (left.sequenceRole == CardSequenceRole.Bridge || right.sequenceRole == CardSequenceRole.Bridge)
            return true;

        // 三种基础语调色（暖橙 / 青绿 / 靛紫）同色相邻自动合并
        if (CardColorHelper.IsBaseMergeableColor(left.color) && left.color == right.color)
            return true;

        // 局外【杂讯吞噬】解读规则：允许灰雾杂讯与相邻基础色自动合并
        if (absorbGray)
        {
            bool leftGrayRightBase = left.color == CardColor.Gray && CardColorHelper.IsBaseMergeableColor(right.color);
            bool rightGrayLeftBase = right.color == CardColor.Gray && CardColorHelper.IsBaseMergeableColor(left.color);
            if (leftGrayRightBase || rightGrayLeftBase)
                return true;
        }

        return false;
    }

    private static CardColor ResolvePacketPrimaryColor(PacketGroup group)
    {
        if (group == null || group.Cards.Count == 0) return CardColor.Warm;
        for (int i = 0; i < group.Cards.Count; i++)
        {
            MessageSO d = group.Cards[i].Data;
            if (d.sequenceRole != CardSequenceRole.Bridge && d.color != CardColor.Gray)
                return d.color;
        }
        return group.Cards[0].Data.color;
    }

    public static bool TriggersSequence(MessageSO data, bool first, bool last) =>
        (data.sequenceRole == CardSequenceRole.Opener && first) ||
        (data.sequenceRole == CardSequenceRole.Finisher && last);

    private static CardResolvedEffects ResolveCardEffects(
        MessageSO data,
        DistanceFitState rawFit,
        bool isMerged,
        bool isFirstPacket,
        bool isLastPacket,
        bool shielded)
    {
        bool shieldProtected = false;
        DistanceFitState effectiveFit = rawFit;
        if (rawFit == DistanceFitState.Backlash && shielded)
        {
            effectiveFit = DistanceFitState.Normal;
            shieldProtected = true;
        }

        CardResolvedEffects resolved = new CardResolvedEffects(effectiveFit, shieldProtected);
        List<SessionEffect> baseEffects = data.GetEffectsFor(effectiveFit);
        if ((baseEffects == null || baseEffects.Count == 0) && effectiveFit == DistanceFitState.Normal)
            baseEffects = data.sweetSpotEffects;
        if (baseEffects != null)
            resolved.Effects.AddRange(baseEffects);

        if (isMerged && data.mergeBonusEffects != null && data.mergeBonusEffects.Count > 0)
            resolved.Effects.AddRange(data.mergeBonusEffects);

        if (TriggersSequence(data, isFirstPacket, isLastPacket) && data.sequenceBonusEffects != null)
            resolved.Effects.AddRange(data.sequenceBonusEffects);

        return resolved;
    }

    private static int SimulateConsumeHandByColor(List<MessageInstance> simHand, CardColor color)
    {
        int count = 0;
        for (int i = simHand.Count - 1; i >= 0; i--)
        {
            if (simHand[i]?.Data != null && simHand[i].Data.color == color)
            {
                simHand.RemoveAt(i);
                count++;
            }
        }
        return count;
    }

    private static int CountColorInPacket(PacketGroup grp, CardColor color)
    {
        int count = 0;
        for (int i = 0; i < grp.Cards.Count; i++)
        {
            if (grp.Cards[i]?.Data != null && grp.Cards[i].Data.color == color)
                count++;
        }
        return count;
    }

    private static void CollectSkippedDangerTiles(
        int distBefore,
        int distAfter,
        int maxDistance,
        PartnerIntentSO intent,
        List<int> output)
    {
        if (intent == null || output == null) return;
        int diff = Math.Abs(distAfter - distBefore);
        if (diff < 2) return;

        int step = distAfter > distBefore ? 1 : -1;
        for (int d = distBefore + step; d != distAfter; d += step)
        {
            if (intent.IsDanger(d, maxDistance) && !output.Contains(d))
                output.Add(d);
        }
    }

    private static string CombineAgentLines(List<MessageInstance> cards)
    {
        if (cards == null || cards.Count == 0) return string.Empty;
        if (cards.Count == 1) return cards[0].GetAgentLine();

        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < cards.Count; i++)
        {
            string line = cards[i].GetAgentLine();
            if (string.IsNullOrWhiteSpace(line)) continue;
            line = line.Trim();
            if (sb.Length > 0)
            {
                char prevLast = sb[sb.Length - 1];
                bool hasPunc = prevLast == '。' || prevLast == '！' || prevLast == '？' || prevLast == '…' || prevLast == '」' || prevLast == '”';
                if (!hasPunc) sb.Append("，");
            }
            sb.Append(line);
        }
        return sb.ToString();
    }

    private static string ResolvePartnerReplyLine(SessionContext ctx, MessageSO data, DistanceFitState fit)
    {
        if (ctx != null) return ctx.ResolvePartnerReply(data, fit);
        if (data == null) return null;
        switch (fit)
        {
            case DistanceFitState.SweetSpot:
                return !string.IsNullOrWhiteSpace(data.partnerSweetReply) ? data.partnerSweetReply : data.partnerNormalReply;
            case DistanceFitState.Backlash:
                return !string.IsNullOrWhiteSpace(data.partnerBacklashReply) ? data.partnerBacklashReply : data.partnerNormalReply;
            default:
                return data.partnerNormalReply;
        }
    }

    private static string BuildPacketSummary(DraftPacketExecutionResult pkt)
    {
        List<string> names = new List<string>(pkt.SentMessages.Count);
        for (int i = 0; i < pkt.SentMessages.Count; i++)
            names.Add(pkt.SentMessages[i].DisplayName);

        string header = pkt.IsMerged
            ? $"[合并×{pkt.SentMessages.Count} · {string.Join(" + ", names)}]"
            : $"[{string.Join(" + ", names)}]";

        List<string> parts = new List<string>();
        if (pkt.HighlightFitState == DistanceFitState.SweetSpot) parts.Add("最佳契合");
        else if (pkt.HighlightFitState == DistanceFitState.Backlash) parts.Add("越界反噬");
        if (pkt.BarrierDelta != 0) parts.Add($"心防 {(pkt.BarrierDelta > 0 ? "+" : "")}{pkt.BarrierDelta}");
        if (pkt.StabilityDelta != 0) parts.Add($"稳定度 {(pkt.StabilityDelta > 0 ? "+" : "")}{pkt.StabilityDelta}");
        if (pkt.DistanceAfter != pkt.DistanceBefore) parts.Add($"距离 {pkt.DistanceBefore}→{pkt.DistanceAfter}");
        if (pkt.MessagesDrawn > 0) parts.Add($"抽 {pkt.MessagesDrawn} 条");
        if (pkt.NextTurnBonusDraw > 0) parts.Add($"下轮抽 +{pkt.NextTurnBonusDraw}");
        if (pkt.ConsumedCount > 0) parts.Add($"转化 {pkt.ConsumedCount} 条杂讯");
        for (int i = 0; i < pkt.Notices.Count; i++)
            parts.Add(pkt.Notices[i]);
        if (pkt.TriggeredComplete) parts.Add("核心真心已送达");

        string detail = parts.Count > 0 ? string.Join("，", parts) : "无数值变化";
        return $"{header} {detail}";
    }

    private static string BuildCommitSummary(DraftQueueCommitResult res)
    {
        List<string> parts = new List<string> { $"共发出 {res.PacketResults.Count} 条消息" };
        if (res.DistanceAfter != res.DistanceBefore) parts.Add($"距离 {res.DistanceBefore}→{res.DistanceAfter}");
        if (res.TotalBarrierDelta != 0) parts.Add($"心防 {(res.TotalBarrierDelta > 0 ? "+" : "")}{res.TotalBarrierDelta}");
        if (res.TotalStabilityDelta != 0) parts.Add($"稳定度 {(res.TotalStabilityDelta > 0 ? "+" : "")}{res.TotalStabilityDelta}");
        if (res.RetrievedCoreDraftCount > 0) parts.Add("已自动检索核心真心上手");
        return string.Join(" · ", parts);
    }
}
