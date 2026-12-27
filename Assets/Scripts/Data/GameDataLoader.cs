using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>从 Resources/GameData JSON 组装完成的整套运行时战役数据</summary>
public sealed class LoadedCampaignData
{
    public StageConfigSO EntryStage;
    public readonly Dictionary<string, StageConfigSO> Stages = new Dictionary<string, StageConfigSO>();
    public readonly Dictionary<string, StoryDialogueSO> Stories = new Dictionary<string, StoryDialogueSO>();
    public readonly Dictionary<string, SessionCaseSO> Cases = new Dictionary<string, SessionCaseSO>();
    public readonly Dictionary<string, PartnerIntentSO> Intents = new Dictionary<string, PartnerIntentSO>();
    public readonly Dictionary<string, MessageSO> Messages = new Dictionary<string, MessageSO>();
}

/// <summary>
/// 轻量 JSON 配置加载器（基于 Unity Resources + JsonUtility）：
/// - 按 manifest.json 顺序读取各阶段目录（messages / intents / cases / stories / stage）；
/// - 支持人类可读的枚举字符串（如 "Approach"、"ModifyBarrier"、"OnStoryFlag"）；
/// - 支持独立阶段卡牌与可选 baseMessageId 继承覆盖，运行时零侵入组装为现成 SO 实例供 Core 与 UI 使用。
/// </summary>
public static class GameDataLoader
{
    #region JSON DTO Schemas

    [Serializable]
    private class ManifestDto
    {
        public string entryStageId;
        public string[] stageFolders;
    }

    [Serializable]
    private class DistanceRuleDto
    {
        public string kind;
        public int valueA;
        public int valueB;
    }

    [Serializable]
    private class EffectDto
    {
        public string type;
        public int amount;
        public string targetMessageId;
        public string targetCategory;
        public string targetColor;
        public int secondaryAmount;
        public int fallbackAmount;
    }

    [Serializable]
    private class MessageDto
    {
        public string id;
        public string baseMessageId;
        public string displayName;
        public string color;
        public string fusionRole;
        public string sequenceRole;
        public string category;
        public int tokenCost = -1;
        public string effectSummary;
        public DistanceRuleDto playableZone;
        public DistanceRuleDto sweetSpotZone;
        public DistanceRuleDto backlashZone;
        public EffectDto[] sweetSpotEffects;
        public EffectDto[] normalEffects;
        public EffectDto[] backlashEffects;
        public EffectDto[] mergeBonusEffects;
        public EffectDto[] sequenceBonusEffects;
        public bool requiresZeroBarrier;
        public bool exhaustOnSend;
        public bool autoRetrieveWhenReady;
        public string iconResourcePath;
        public string[] agentLines;
        public string partnerSweetReply;
        public string partnerNormalReply;
        public string partnerBacklashReply;
    }

    [Serializable]
    private class MessageFileDto
    {
        public MessageDto[] messages;
    }

    [Serializable]
    private class IntentDto
    {
        public string id;
        public string displayName;
        public string description;
        public DistanceRuleDto dangerZone;
        public EffectDto[] onHitEffects;
        public EffectDto[] onMissEffects;
        public string hitReplyLine;
        public string missReplyLine;
    }

    [Serializable]
    private class IntentFileDto
    {
        public IntentDto[] intents;
    }

    [Serializable]
    private class DeckEntryDto
    {
        public string messageId;
        public int count = 1;
    }

    [Serializable]
    private class PartnerTraitDto
    {
        public string type;
        public string displayName;
        public string description;
        public int value = 2;
        public int threshold = 3;
    }

    [Serializable]
    private class CardDialogueOverrideDto
    {
        public string messageId;
        public string[] agentLines;
        public string partnerSweetReply;
        public string partnerNormalReply;
        public string partnerBacklashReply;
    }

    [Serializable]
    private class BattleScriptRuleDto
    {
        public string scriptName;
        public string onceGroup;
        public string trigger;
        public int turnNumber;
        public string cardId;
        public bool triggerOnce = true;
        public bool lockDuringLines = true;
        public string[] lines;
    }

    [Serializable]
    private class CaseDto
    {
        public string caseId;
        public string caseTitle;
        public bool isTrainingStage;
        public string discoveryKey;
        public string discoveryMessageId;
        public int discoveryTurn;
        public string noiseMessageId;
        public int[] noiseTurns;
        public string[] noiseReplies;
        public string briefingText;
        public string contactName;
        public string avatarResourcePath;
        public string openingPartnerMessage;
        public string[] openingPartnerMessages;
        public int maxDistance = 4;
        public int minLockedDistance = 1;
        public int initialDistance = 3;
        public int maxBarrier = 12;
        public int maxStability = 15;
        public int tokensPerTurn = 3;
        public int handLimit = 5;
        public int handDrawCount = 4;
        public string handDrawMode;
        public int discardTokenCost = 1;
        public int maxDiscardPerTurn = 0;
        public bool exhaustSentCards;
        public int maxContextTurns = 10;
        public DeckEntryDto[] starterHand;
        public DeckEntryDto[] starterMessages;
        public DeckEntryDto[] starterDiscard;
        public DeckEntryDto[] starterExhaust;
        public string[] extraMessageIds;
        public string[] intentLoopIds;
        public PartnerTraitDto[] battleTraits;
        public CardDialogueOverrideDto[] cardDialogueOverrides;
        public BattleScriptRuleDto[] battleScripts;
    }

    [Serializable]
    private class CaseFileDto
    {
        public CaseDto[] cases;
    }

    [Serializable]
    private class StoryReplyDto
    {
        public string replyText;
        public string nextNodeId;
        public string requiresKey;
        public string emitFlag;
        public string enterBattleCaseId;
        public string postReplyReadOnlyHint;
    }

    [Serializable]
    private class StoryNodeDto
    {
        public string nodeId;
        public string[] partnerLines;
        public StoryReplyDto[] replyOptions;
        public string onEnterFlag;
        public string onExitFlag;
        public string readOnlyHintWhenNoOptions;
    }

    [Serializable]
    private class StoryDto
    {
        public string storyId;
        public string agentName;
        public bool playInBackground;
        public string defaultContactName;
        public string avatarResourcePath;
        public string entryNodeId;
        public StoryNodeDto[] nodes;
    }

    [Serializable]
    private class StoryFileDto
    {
        public StoryDto[] stories;
    }

    [Serializable]
    private class StageConversationDto
    {
        public string conversationId;
        public string contactName;
        public string avatarResourcePath;
        public string initialMode;
        public string storyId;
        public string battleCaseId;
        public string readOnlyHint;
        public string openingMessageOverride;
        public bool markUnreadOnAppear = true;
    }

    [Serializable]
    private class StageActionDto
    {
        public string actionType;
        public StageConversationDto conversationEntry;
        public string targetConversationId;
        public string senderName;
        public string messageText;
        public string targetMode;
        public string targetStoryId;
        public string targetBattleCaseId;
        public string targetReadOnlyHint;
        public string overrideNextStageId;
    }

    [Serializable]
    private class StageRuleDto
    {
        public string ruleName;
        public string triggerType;
        public string triggerConversationId;
        public string triggerFlag;
        public string storyTime;
        public string unlockKey;
        public bool triggerOnce = true;
        public float delaySeconds;
        public StageActionDto[] actions;
    }

    [Serializable]
    private class StageDto
    {
        public string stageId;
        public string stageTitle;
        public string storyStartTime;
        public string storyDate;
        public StageConversationDto[] initialConversations;
        public StageRuleDto[] eventRules;
        public string nextStageId;
    }

    #endregion

    public static LoadedCampaignData LoadCampaign(string manifestResourcePath = "GameData/manifest")
    {
        TextAsset manifestAsset = Resources.Load<TextAsset>(manifestResourcePath);
        if (manifestAsset == null)
        {
            Debug.LogError($"[GameDataLoader] 未找到配置文件 Resources/{manifestResourcePath}.json");
            return null;
        }

        ManifestDto manifest = JsonUtility.FromJson<ManifestDto>(manifestAsset.text);
        if (manifest == null || manifest.stageFolders == null || manifest.stageFolders.Length == 0)
        {
            Debug.LogError("[GameDataLoader] manifest.json 为空或未配置 stageFolders。");
            return null;
        }

        string baseFolder = GetParentResourceFolder(manifestResourcePath);
        LoadedCampaignData data = new LoadedCampaignData();
        ExternalLinkRegistry.EnsureDefaultLoaded();
        ContextClueRegistry.EnsureDefaultLoaded();

        List<MessageDto> rawMessages = new List<MessageDto>();
        List<IntentDto> rawIntents = new List<IntentDto>();
        List<CaseDto> rawCases = new List<CaseDto>();
        List<StoryDto> rawStories = new List<StoryDto>();
        List<StageDto> rawStages = new List<StageDto>();

        // Pass 1: Read all stage JSON files
        for (int i = 0; i < manifest.stageFolders.Length; i++)
        {
            string folder = manifest.stageFolders[i];
            if (string.IsNullOrWhiteSpace(folder)) continue;
            string prefix = string.IsNullOrEmpty(baseFolder) ? folder : $"{baseFolder}/{folder}";

            MessageFileDto mf = TryLoadJson<MessageFileDto>($"{prefix}/messages");
            if (mf?.messages != null) rawMessages.AddRange(mf.messages);

            IntentFileDto inf = TryLoadJson<IntentFileDto>($"{prefix}/intents");
            if (inf?.intents != null) rawIntents.AddRange(inf.intents);

            CaseFileDto cf = TryLoadJson<CaseFileDto>($"{prefix}/cases");
            if (cf?.cases != null) rawCases.AddRange(cf.cases);

            StoryFileDto sf = TryLoadJson<StoryFileDto>($"{prefix}/stories");
            if (sf?.stories != null) rawStories.AddRange(sf.stories);

            StageDto st = TryLoadJson<StageDto>($"{prefix}/stage");
            if (st != null && !string.IsNullOrWhiteSpace(st.stageId)) rawStages.Add(st);

            ExternalLinkRegistry.RegisterFromResources($"{prefix}/links");
            ContextClueRegistry.RegisterFromResources($"{prefix}/clues");
        }

        // Pass 2: Build Messages (first standalone, then baseMessageId overrides)
        List<MessageDto> overrideMessages = new List<MessageDto>();
        for (int i = 0; i < rawMessages.Count; i++)
        {
            MessageDto dto = rawMessages[i];
            if (dto == null || string.IsNullOrWhiteSpace(dto.id)) continue;
            if (!string.IsNullOrWhiteSpace(dto.baseMessageId))
            {
                overrideMessages.Add(dto);
                continue;
            }
            data.Messages[dto.id] = BuildMessageSO(dto, null);
        }
        for (int i = 0; i < overrideMessages.Count; i++)
        {
            MessageDto dto = overrideMessages[i];
            data.Messages.TryGetValue(dto.baseMessageId, out MessageSO baseSo);
            data.Messages[dto.id] = BuildMessageSO(dto, baseSo);
        }

        // Pass 3: Build Intents
        for (int i = 0; i < rawIntents.Count; i++)
        {
            IntentDto dto = rawIntents[i];
            if (dto == null || string.IsNullOrWhiteSpace(dto.id)) continue;
            data.Intents[dto.id] = BuildIntentSO(dto);
        }

        // Pass 4: Build Cases
        for (int i = 0; i < rawCases.Count; i++)
        {
            CaseDto dto = rawCases[i];
            if (dto == null || string.IsNullOrWhiteSpace(dto.caseId)) continue;
            data.Cases[dto.caseId] = BuildCaseSO(dto, data);
        }

        // Pass 5: Build Stories (can reference Cases for in-place battle switch)
        for (int i = 0; i < rawStories.Count; i++)
        {
            StoryDto dto = rawStories[i];
            if (dto == null || string.IsNullOrWhiteSpace(dto.storyId)) continue;
            data.Stories[dto.storyId] = BuildStorySO(dto, data);
        }

        // Pass 6: Pre-create StageConfigSO shells so nextStageId can link across stages
        for (int i = 0; i < rawStages.Count; i++)
        {
            StageConfigSO stage = ScriptableObject.CreateInstance<StageConfigSO>();
            stage.name = rawStages[i].stageId;
            stage.stageId = rawStages[i].stageId;
            stage.stageTitle = rawStages[i].stageTitle;
            stage.storyStartTime = rawStages[i].storyStartTime;
            stage.storyDate = rawStages[i].storyDate;
            data.Stages[stage.stageId] = stage;
        }

        // Pass 7: Populate Stage entries, rules, and nextStage references
        for (int i = 0; i < rawStages.Count; i++)
        {
            StageDto dto = rawStages[i];
            StageConfigSO stage = data.Stages[dto.stageId];
            PopulateStageSO(stage, dto, data);
        }

        if (!string.IsNullOrWhiteSpace(manifest.entryStageId) && data.Stages.TryGetValue(manifest.entryStageId, out StageConfigSO entry))
            data.EntryStage = entry;
        else if (rawStages.Count > 0)
            data.EntryStage = data.Stages[rawStages[0].stageId];

        Debug.Log(
            $"[GameDataLoader] 已从 Resources/{manifestResourcePath} 加载 {data.Stages.Count} 个阶段、" +
            $"{data.Messages.Count} 张卡牌、{data.Intents.Count} 个意图、{data.Cases.Count} 个对战关、{data.Stories.Count} 段剧情。");

        GameDataValidator.Validate(data, logSummary: true);
        return data;
    }

    private static MessageSO BuildMessageSO(MessageDto dto, MessageSO baseSo)
    {
        MessageSO so = ScriptableObject.CreateInstance<MessageSO>();
        so.name = dto.id;
        so.id = dto.id;
        so.fusionRole = ParseEnum(dto.fusionRole, baseSo != null ? baseSo.fusionRole : FusionRole.None);

        if (baseSo != null)
        {
            so.displayName = baseSo.displayName;
            so.color = baseSo.color;
            so.sequenceRole = baseSo.sequenceRole;
            so.category = baseSo.category;
            so.tokenCost = baseSo.tokenCost;
            so.effectSummary = baseSo.effectSummary;
            so.playableZone = baseSo.playableZone;
            so.sweetSpotZone = baseSo.sweetSpotZone;
            so.backlashZone = baseSo.backlashZone;
            so.sweetSpotEffects = new List<SessionEffect>(baseSo.sweetSpotEffects);
            so.normalEffects = new List<SessionEffect>(baseSo.normalEffects);
            so.backlashEffects = new List<SessionEffect>(baseSo.backlashEffects);
            so.mergeBonusEffects = new List<SessionEffect>(baseSo.mergeBonusEffects);
            so.sequenceBonusEffects = new List<SessionEffect>(baseSo.sequenceBonusEffects);
            so.requiresZeroBarrier = baseSo.requiresZeroBarrier;
            so.exhaustOnSend = baseSo.exhaustOnSend;
            so.autoRetrieveWhenReady = baseSo.autoRetrieveWhenReady;
            so.icon = baseSo.icon;
            so.agentLines = baseSo.agentLines != null ? (string[])baseSo.agentLines.Clone() : null;
            so.partnerSweetReply = baseSo.partnerSweetReply;
            so.partnerNormalReply = baseSo.partnerNormalReply;
            so.partnerBacklashReply = baseSo.partnerBacklashReply;
        }
        else
        {
            so.color = CardColor.Warm;
            so.sequenceRole = CardSequenceRole.None;
            so.tokenCost = 1;
            so.playableZone = DistanceRule.Any();
            so.sweetSpotZone = DistanceRule.None();
            so.backlashZone = DistanceRule.None();
        }

        if (!string.IsNullOrEmpty(dto.displayName)) so.displayName = dto.displayName;

        // 优先使用新颜色体系 color；未填时自动从旧 category 兼容映射，保障 stage_02 零报错
        if (!string.IsNullOrEmpty(dto.color))
        {
            so.color = ParseEnum(dto.color, so.color);
            so.category = !string.IsNullOrEmpty(dto.category)
                ? ParseEnum(dto.category, CardColorHelper.ToLegacyCategory(so.color))
                : CardColorHelper.ToLegacyCategory(so.color);
        }
        else if (!string.IsNullOrEmpty(dto.category))
        {
            so.category = ParseEnum(dto.category, so.category);
            so.color = CardColorHelper.FromLegacyCategory(so.category);
        }

        if (!string.IsNullOrEmpty(dto.sequenceRole))
            so.sequenceRole = ParseEnum(dto.sequenceRole, so.sequenceRole);

        if (dto.tokenCost >= 0) so.tokenCost = dto.tokenCost;
        if (!string.IsNullOrEmpty(dto.effectSummary)) so.effectSummary = dto.effectSummary;

        if (dto.playableZone != null && !string.IsNullOrEmpty(dto.playableZone.kind))
            so.playableZone = ParseRule(dto.playableZone);
        if (dto.sweetSpotZone != null && !string.IsNullOrEmpty(dto.sweetSpotZone.kind))
            so.sweetSpotZone = ParseRule(dto.sweetSpotZone);
        if (dto.backlashZone != null && !string.IsNullOrEmpty(dto.backlashZone.kind))
            so.backlashZone = ParseRule(dto.backlashZone);

        if (dto.sweetSpotEffects != null && dto.sweetSpotEffects.Length > 0)
            so.sweetSpotEffects = ParseEffects(dto.sweetSpotEffects);
        if (dto.normalEffects != null && dto.normalEffects.Length > 0)
            so.normalEffects = ParseEffects(dto.normalEffects);
        if (dto.backlashEffects != null && dto.backlashEffects.Length > 0)
            so.backlashEffects = ParseEffects(dto.backlashEffects);
        if (dto.mergeBonusEffects != null && dto.mergeBonusEffects.Length > 0)
            so.mergeBonusEffects = ParseEffects(dto.mergeBonusEffects);
        if (dto.sequenceBonusEffects != null && dto.sequenceBonusEffects.Length > 0)
            so.sequenceBonusEffects = ParseEffects(dto.sequenceBonusEffects);

        if (baseSo == null || dto.requiresZeroBarrier) so.requiresZeroBarrier = dto.requiresZeroBarrier;
        if (baseSo == null || dto.exhaustOnSend) so.exhaustOnSend = dto.exhaustOnSend;
        if (baseSo == null || dto.autoRetrieveWhenReady) so.autoRetrieveWhenReady = dto.autoRetrieveWhenReady;

        if (!string.IsNullOrWhiteSpace(dto.iconResourcePath))
            so.icon = Resources.Load<Sprite>(dto.iconResourcePath);

        if (dto.agentLines != null && dto.agentLines.Length > 0) so.agentLines = dto.agentLines;
        if (!string.IsNullOrEmpty(dto.partnerSweetReply)) so.partnerSweetReply = dto.partnerSweetReply;
        if (!string.IsNullOrEmpty(dto.partnerNormalReply)) so.partnerNormalReply = dto.partnerNormalReply;
        if (!string.IsNullOrEmpty(dto.partnerBacklashReply)) so.partnerBacklashReply = dto.partnerBacklashReply;

        return so;
    }

    private static PartnerIntentSO BuildIntentSO(IntentDto dto)
    {
        PartnerIntentSO so = ScriptableObject.CreateInstance<PartnerIntentSO>();
        so.name = dto.id;
        so.id = dto.id;
        so.displayName = dto.displayName;
        so.description = dto.description;
        so.dangerZone = dto.dangerZone != null ? ParseRule(dto.dangerZone) : DistanceRule.None();
        so.onHitEffects = ParseEffects(dto.onHitEffects);
        so.onMissEffects = ParseEffects(dto.onMissEffects);
        so.hitReplyLine = dto.hitReplyLine;
        so.missReplyLine = dto.missReplyLine;
        return so;
    }

    private static SessionCaseSO BuildCaseSO(CaseDto dto, LoadedCampaignData data)
    {
        SessionCaseSO so = ScriptableObject.CreateInstance<SessionCaseSO>();
        so.name = dto.caseId;
        so.caseId = dto.caseId;
        so.caseTitle = dto.caseTitle;
        so.isTrainingStage = dto.isTrainingStage;
        so.discoveryKey = dto.discoveryKey;
        so.discoveryMessageId = dto.discoveryMessageId;
        so.discoveryTurn = dto.discoveryTurn;
        so.noiseMessageId = dto.noiseMessageId;
        so.noiseTurns = dto.noiseTurns;
        so.noiseReplies = dto.noiseReplies;
        so.briefingText = dto.briefingText;
        so.contactName = dto.contactName;
        so.openingPartnerMessage = dto.openingPartnerMessage;
        so.openingPartnerMessages = new List<string>();
        if (dto.openingPartnerMessages != null && dto.openingPartnerMessages.Length > 0)
        {
            for (int i = 0; i < dto.openingPartnerMessages.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(dto.openingPartnerMessages[i]))
                    so.openingPartnerMessages.Add(dto.openingPartnerMessages[i]);
            }
            if (string.IsNullOrWhiteSpace(so.openingPartnerMessage) && so.openingPartnerMessages.Count > 0)
                so.openingPartnerMessage = so.openingPartnerMessages[0];
        }
        if (!string.IsNullOrWhiteSpace(dto.avatarResourcePath))
            so.contactAvatar = Resources.Load<Sprite>(dto.avatarResourcePath);

        so.maxDistance = Mathf.Max(2, dto.maxDistance);
        so.minLockedDistance = Mathf.Max(1, dto.minLockedDistance);
        so.initialDistance = Mathf.Max(1, dto.initialDistance);
        so.maxBarrier = Mathf.Max(1, dto.maxBarrier);
        so.maxStability = Mathf.Max(1, dto.maxStability);
        so.tokensPerTurn = Mathf.Max(1, dto.tokensPerTurn);
        so.handLimit = Mathf.Max(0, dto.handLimit);
        so.handDrawCount = Mathf.Max(1, dto.handDrawCount);
        so.handDrawMode = ParseEnum(dto.handDrawMode, HandDrawMode.Auto);
        so.discardTokenCost = Mathf.Max(0, dto.discardTokenCost);
        so.maxDiscardPerTurn = Mathf.Max(0, dto.maxDiscardPerTurn);
        so.exhaustSentCards = dto.exhaustSentCards;
        so.maxContextTurns = Mathf.Max(0, dto.maxContextTurns);

        so.starterHand = BuildDeckEntries(dto.starterHand, data, dto.caseId, "starterHand");
        so.starterMessages = BuildDeckEntries(dto.starterMessages, data, dto.caseId, "starterMessages");
        so.starterDiscard = BuildDeckEntries(dto.starterDiscard, data, dto.caseId, "starterDiscard");
        so.starterExhaust = BuildDeckEntries(dto.starterExhaust, data, dto.caseId, "starterExhaust");

        so.extraMessagePool = new List<MessageSO>();
        if (dto.extraMessageIds != null)
        {
            for (int i = 0; i < dto.extraMessageIds.Length; i++)
            {
                string id = dto.extraMessageIds[i];
                if (!string.IsNullOrWhiteSpace(id) && data.Messages.TryGetValue(id, out MessageSO msg))
                    so.extraMessagePool.Add(msg);
            }
        }

        so.intentLoop = new List<PartnerIntentSO>();
        if (dto.intentLoopIds != null)
        {
            for (int i = 0; i < dto.intentLoopIds.Length; i++)
            {
                string id = dto.intentLoopIds[i];
                if (!string.IsNullOrWhiteSpace(id) && data.Intents.TryGetValue(id, out PartnerIntentSO intent))
                    so.intentLoop.Add(intent);
                else if (!string.IsNullOrWhiteSpace(id))
                    Debug.LogWarning($"[GameDataLoader] Case '{dto.caseId}' 引用了未找到的 intentId: '{id}'");
            }
        }

        so.battleTraits = new List<PartnerBattleTrait>();
        if (dto.battleTraits != null)
        {
            for (int i = 0; i < dto.battleTraits.Length; i++)
            {
                PartnerTraitDto td = dto.battleTraits[i];
                if (td == null || string.IsNullOrWhiteSpace(td.type)) continue;
                so.battleTraits.Add(new PartnerBattleTrait
                {
                    type = ParseEnum(td.type, PartnerTraitType.None),
                    displayName = td.displayName ?? string.Empty,
                    description = td.description ?? string.Empty,
                    value = td.value,
                    threshold = td.threshold > 0 ? td.threshold : 3
                });
            }
        }

        so.cardDialogueOverrides = new List<CaseCardDialogueOverride>();
        if (dto.cardDialogueOverrides != null)
        {
            for (int i = 0; i < dto.cardDialogueOverrides.Length; i++)
            {
                CardDialogueOverrideDto od = dto.cardDialogueOverrides[i];
                if (od == null || string.IsNullOrWhiteSpace(od.messageId)) continue;
                List<string> cleanedLines = null;
                if (od.agentLines != null && od.agentLines.Length > 0)
                {
                    cleanedLines = new List<string>(od.agentLines.Length);
                    for (int k = 0; k < od.agentLines.Length; k++)
                        if (!string.IsNullOrWhiteSpace(od.agentLines[k])) cleanedLines.Add(od.agentLines[k]);
                }
                so.cardDialogueOverrides.Add(new CaseCardDialogueOverride
                {
                    messageId = od.messageId,
                    agentLines = cleanedLines != null && cleanedLines.Count > 0 ? cleanedLines.ToArray() : null,
                    partnerSweetReply = od.partnerSweetReply ?? string.Empty,
                    partnerNormalReply = od.partnerNormalReply ?? string.Empty,
                    partnerBacklashReply = od.partnerBacklashReply ?? string.Empty
                });
            }
        }

        so.battleScripts = new List<BattleScriptRule>();
        if (dto.battleScripts != null)
        {
            for (int i = 0; i < dto.battleScripts.Length; i++)
            {
                BattleScriptRuleDto bd = dto.battleScripts[i];
                if (bd == null || bd.lines == null || bd.lines.Length == 0) continue;
                List<string> cleaned = new List<string>(bd.lines.Length);
                for (int k = 0; k < bd.lines.Length; k++)
                    if (!string.IsNullOrWhiteSpace(bd.lines[k])) cleaned.Add(bd.lines[k]);
                if (cleaned.Count == 0) continue;
                so.battleScripts.Add(new BattleScriptRule
                {
                    scriptName = bd.scriptName ?? string.Empty,
                    onceGroup = bd.onceGroup,
                    trigger = ParseEnum(bd.trigger, BattleScriptTrigger.OnTurnStart),
                    turnNumber = Mathf.Max(0, bd.turnNumber),
                    cardId = bd.cardId ?? string.Empty,
                    triggerOnce = bd.triggerOnce,
                    lockDuringLines = bd.lockDuringLines,
                    lines = cleaned.ToArray()
                });
            }
        }

        return so;
    }

    private static List<MessageDeckEntry> BuildDeckEntries(DeckEntryDto[] entries, LoadedCampaignData data, string caseId, string fieldName)
    {
        List<MessageDeckEntry> list = new List<MessageDeckEntry>();
        if (entries == null) return list;
        for (int i = 0; i < entries.Length; i++)
        {
            DeckEntryDto entry = entries[i];
            if (entry == null || string.IsNullOrWhiteSpace(entry.messageId)) continue;
            if (data.Messages.TryGetValue(entry.messageId, out MessageSO msg))
                list.Add(new MessageDeckEntry { message = msg, count = Mathf.Max(1, entry.count) });
            else
                Debug.LogWarning($"[GameDataLoader] Case '{caseId}' 的 {fieldName} 引用了未找到的 messageId: '{entry.messageId}'");
        }
        return list;
    }

    private static StoryDialogueSO BuildStorySO(StoryDto dto, LoadedCampaignData data)
    {
        StoryDialogueSO so = ScriptableObject.CreateInstance<StoryDialogueSO>();
        so.name = dto.storyId;
        so.storyId = dto.storyId;
        so.agentName = dto.agentName;
        so.playInBackground = dto.playInBackground;
        so.defaultContactName = dto.defaultContactName;
        so.entryNodeId = string.IsNullOrWhiteSpace(dto.entryNodeId) ? "start" : dto.entryNodeId;
        if (!string.IsNullOrWhiteSpace(dto.avatarResourcePath))
            so.defaultContactAvatar = Resources.Load<Sprite>(dto.avatarResourcePath);

        so.nodes = new List<StoryDialogueNode>();
        if (dto.nodes != null)
        {
            for (int i = 0; i < dto.nodes.Length; i++)
            {
                StoryNodeDto nd = dto.nodes[i];
                if (nd == null) continue;
                StoryDialogueNode node = new StoryDialogueNode
                {
                    nodeId = nd.nodeId,
                    partnerLines = nd.partnerLines,
                    onEnterFlag = nd.onEnterFlag,
                    onExitFlag = nd.onExitFlag,
                    readOnlyHintWhenNoOptions = nd.readOnlyHintWhenNoOptions,
                    replyOptions = new List<StoryReplyOption>()
                };

                if (nd.replyOptions != null)
                {
                    for (int r = 0; r < nd.replyOptions.Length; r++)
                    {
                        StoryReplyDto rd = nd.replyOptions[r];
                        if (rd == null) continue;
                        SessionCaseSO enterBattle = null;
                        if (!string.IsNullOrWhiteSpace(rd.enterBattleCaseId))
                            data.Cases.TryGetValue(rd.enterBattleCaseId, out enterBattle);

                        node.replyOptions.Add(new StoryReplyOption
                        {
                            replyText = rd.replyText,
                            requiresKey = rd.requiresKey,
                            nextNodeId = rd.nextNodeId,
                            emitFlag = rd.emitFlag,
                            enterBattleCase = enterBattle,
                            postReplyReadOnlyHint = rd.postReplyReadOnlyHint
                        });
                    }
                }

                so.nodes.Add(node);
            }
        }

        return so;
    }

    private static void PopulateStageSO(StageConfigSO stage, StageDto dto, LoadedCampaignData data)
    {
        stage.initialConversations = new List<StageConversationEntry>();
        if (dto.initialConversations != null)
        {
            for (int i = 0; i < dto.initialConversations.Length; i++)
            {
                StageConversationEntry e = ConvertConversationEntry(dto.initialConversations[i], data);
                if (e != null) stage.initialConversations.Add(e);
            }
        }

        stage.eventRules = new List<StageEventRule>();
        if (dto.eventRules != null)
        {
            for (int i = 0; i < dto.eventRules.Length; i++)
            {
                StageRuleDto rd = dto.eventRules[i];
                if (rd == null) continue;
                StageEventRule rule = new StageEventRule
                {
                    ruleName = rd.ruleName,
                    triggerType = ParseEnum(rd.triggerType, StageTriggerType.OnStoryFlag),
                    triggerConversationId = rd.triggerConversationId,
                    triggerFlag = rd.triggerFlag,
                    storyTime = rd.storyTime,
                    unlockKey = rd.unlockKey,
                    triggerOnce = rd.triggerOnce,
                    delaySeconds = Mathf.Max(0f, rd.delaySeconds),
                    actions = new List<StageRuleAction>()
                };

                if (rd.actions != null)
                {
                    for (int a = 0; a < rd.actions.Length; a++)
                    {
                        StageActionDto ad = rd.actions[a];
                        if (ad == null) continue;

                        StoryDialogueSO targetStory = null;
                        if (!string.IsNullOrWhiteSpace(ad.targetStoryId))
                            data.Stories.TryGetValue(ad.targetStoryId, out targetStory);

                        SessionCaseSO targetCase = null;
                        if (!string.IsNullOrWhiteSpace(ad.targetBattleCaseId))
                            data.Cases.TryGetValue(ad.targetBattleCaseId, out targetCase);

                        StageConfigSO overrideNext = null;
                        if (!string.IsNullOrWhiteSpace(ad.overrideNextStageId))
                            data.Stages.TryGetValue(ad.overrideNextStageId, out overrideNext);

                        rule.actions.Add(new StageRuleAction
                        {
                            actionType = ParseEnum(ad.actionType, StageActionType.PopConversation),
                            conversationEntry = ConvertConversationEntry(ad.conversationEntry, data),
                            targetConversationId = ad.targetConversationId,
                            senderName = ad.senderName,
                            messageText = ad.messageText,
                            targetMode = ParseEnum(ad.targetMode, ConversationMode.ReadOnly),
                            targetStoryDialogue = targetStory,
                            targetBattleCase = targetCase,
                            targetReadOnlyHint = ad.targetReadOnlyHint,
                            overrideNextStage = overrideNext
                        });
                    }
                }

                stage.eventRules.Add(rule);
            }
        }

        if (!string.IsNullOrWhiteSpace(dto.nextStageId) && data.Stages.TryGetValue(dto.nextStageId, out StageConfigSO next))
            stage.nextStage = next;
    }

    private static StageConversationEntry ConvertConversationEntry(StageConversationDto dto, LoadedCampaignData data)
    {
        if (dto == null || string.IsNullOrWhiteSpace(dto.conversationId)) return null;

        StoryDialogueSO story = null;
        if (!string.IsNullOrWhiteSpace(dto.storyId))
            data.Stories.TryGetValue(dto.storyId, out story);

        SessionCaseSO battleCase = null;
        if (!string.IsNullOrWhiteSpace(dto.battleCaseId))
            data.Cases.TryGetValue(dto.battleCaseId, out battleCase);

        Sprite avatar = !string.IsNullOrWhiteSpace(dto.avatarResourcePath)
            ? Resources.Load<Sprite>(dto.avatarResourcePath)
            : null;

        return new StageConversationEntry
        {
            conversationId = dto.conversationId,
            contactName = dto.contactName,
            contactAvatar = avatar,
            initialMode = ParseEnum(dto.initialMode, ConversationMode.StoryChat),
            storyDialogue = story,
            battleCase = battleCase,
            readOnlyHint = dto.readOnlyHint,
            openingMessageOverride = dto.openingMessageOverride,
            markUnreadOnAppear = dto.markUnreadOnAppear
        };
    }

    private static DistanceRule ParseRule(DistanceRuleDto dto)
    {
        if (dto == null || string.IsNullOrEmpty(dto.kind)) return DistanceRule.None();
        DistanceRuleKind kind = ParseEnum(dto.kind, DistanceRuleKind.None);
        return new DistanceRule(kind, dto.valueA, dto.valueB);
    }

    private static List<SessionEffect> ParseEffects(EffectDto[] dtos)
    {
        List<SessionEffect> list = new List<SessionEffect>();
        if (dtos == null) return list;
        for (int i = 0; i < dtos.Length; i++)
        {
            EffectDto d = dtos[i];
            if (d == null || string.IsNullOrEmpty(d.type)) continue;

            MessageCategory legacyCat = ParseEnum(d.targetCategory, MessageCategory.Noise);
            bool hasExplicitColor = !string.IsNullOrWhiteSpace(d.targetColor);
            CardColor resolvedColor = hasExplicitColor
                ? ParseEnum(d.targetColor, CardColor.Gray)
                : CardColorHelper.FromLegacyCategory(legacyCat);

            list.Add(new SessionEffect
            {
                type = ParseEnum(d.type, SessionEffectType.ModifyBarrier),
                amount = d.amount,
                targetMessageId = d.targetMessageId ?? string.Empty,
                targetCategory = hasExplicitColor ? CardColorHelper.ToLegacyCategory(resolvedColor) : legacyCat,
                targetColor = resolvedColor,
                hasExplicitTargetColor = hasExplicitColor,
                secondaryAmount = d.secondaryAmount,
                fallbackAmount = d.fallbackAmount
            });
        }
        return list;
    }

    private static T ParseEnum<T>(string raw, T fallback) where T : struct
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        if (Enum.TryParse(raw.Trim(), true, out T parsed))
            return parsed;
        Debug.LogWarning($"[GameDataLoader] 无法解析枚举 {typeof(T).Name}: '{raw}'，已回退为 {fallback}");
        return fallback;
    }

    private static T TryLoadJson<T>(string resourcePath) where T : class
    {
        TextAsset asset = Resources.Load<TextAsset>(resourcePath);
        if (asset == null || string.IsNullOrWhiteSpace(asset.text)) return null;
        return JsonUtility.FromJson<T>(asset.text);
    }

    private static string GetParentResourceFolder(string resourcePath)
    {
        if (string.IsNullOrEmpty(resourcePath)) return string.Empty;
        int idx = resourcePath.LastIndexOf('/');
        return idx > 0 ? resourcePath.Substring(0, idx) : string.Empty;
    }
}
