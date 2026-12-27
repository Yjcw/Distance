/// <summary>
/// 局内单条待发消息的运行时实例：
/// 指向静态模板 MessageSO，同时拥有独立 InstanceId 与副本编号 VariantIndex
/// </summary>
public sealed class MessageInstance
{
    public int InstanceId { get; }
    public MessageSO Data { get; }
    public int VariantIndex { get; }
    public string[] OverrideAgentLines { get; }

    public MessageInstance(int instanceId, MessageSO data, int variantIndex = 0, string[] overrideAgentLines = null)
    {
        InstanceId = instanceId;
        Data = data;
        VariantIndex = variantIndex;
        OverrideAgentLines = overrideAgentLines;
    }

    public string DisplayName => Data != null ? Data.displayName : "未知消息";

    /// <summary>获取这条消息在聊天窗里对应的台词（优先使用关卡专属台词覆写，若有配置多条变体则按副本号取）</summary>
    public string GetAgentLine()
    {
        if (Data == null) return string.Empty;
        string[] lines = (OverrideAgentLines != null && OverrideAgentLines.Length > 0)
            ? OverrideAgentLines
            : Data.agentLines;
        if (lines != null && lines.Length > 0)
        {
            int idx = VariantIndex % lines.Length;
            if (!string.IsNullOrEmpty(lines[idx]))
                return lines[idx];
            for (int i = 0; i < lines.Length; i++)
                if (!string.IsNullOrEmpty(lines[i])) return lines[i];
        }
        return Data.displayName;
    }
}
