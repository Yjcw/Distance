/// <summary>
/// 局内单条待发消息的运行时实例：
/// 指向静态模板 MessageSO，同时拥有独立 InstanceId 与副本编号 VariantIndex
/// </summary>
public sealed class MessageInstance
{
    public int InstanceId { get; }
    public MessageSO Data { get; }
    public int VariantIndex { get; }

    public MessageInstance(int instanceId, MessageSO data, int variantIndex = 0)
    {
        InstanceId = instanceId;
        Data = data;
        VariantIndex = variantIndex;
    }

    public string DisplayName => Data != null ? Data.displayName : "未知消息";

    /// <summary>获取这条消息在聊天窗里对应的台词（若有配置多条变体则按副本号取）</summary>
    public string GetAgentLine()
    {
        if (Data == null) return string.Empty;
        if (Data.agentLines != null && Data.agentLines.Length > 0)
        {
            int idx = VariantIndex % Data.agentLines.Length;
            if (!string.IsNullOrEmpty(Data.agentLines[idx]))
                return Data.agentLines[idx];
        }
        return Data.displayName;
    }
}
