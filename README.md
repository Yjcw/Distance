# 心距（Distance）

> 一款以桌面即时通讯窗口为舞台的**心理距离策略卡牌 × 叙事交互**游戏（Unity 6 / 2D URP）。

在《心距》中，你将作为对话辅助代理（`心距 2.0`），接入一通通深夜未竟的聊天窗口。每一句话都会拉近或推远彼此的**心理距离**；你需要在合适的距离打出或融合卡牌、逐层融化对方的**心防**，从聊天与外链动态中提取关键**上下文线索**，最终在零距离送出那句真正的「真心」。

---

## 核心特色

- **心理距离轨道 & 心防机制**：实时追踪双方心理距离（`0 ~ 5`）与对方心防值，不同卡牌在甜蜜点、常规区间与越界区间会产生差异化数值与对话回应；心防归零后解锁「零距离」，方可送出核心真心卡。
- **融合卡牌系统**：基础牌（`表达` / `留白`）可两两自由融合为进阶牌（`倾诉` / `倾听` / `共情`），配合待抽池、手牌、弃置池、已消耗四牌堆与 `Token` 费用规划回合行动。
- **「渐隐雨窗」卡面与桌面聊天美学**：暖白纸质气泡卡面、五牌专属羽化雨窗雾影与悬停实时 15 柱声波律动；仿桌面通讯客户端体验，支持未读红点、逐条节奏化回复、消息撤回动效与雨夜封面主界面。
- **上下文线索与内置模拟浏览器**：可在聊天记录和动态卡片中点击外链，打开模拟朋友圈、论坛帖子（支持楼中楼嵌套回复与剧情进度动态解锁回复），提取并多角度解读上下文线索以激活对战加成或解锁专属发现卡。
- **三阶段完整叙事流程**（JSON 数据驱动）：
  1. **第一阶段 · 序章对齐**（`stage_01_prologue`）：系统自检、Administrator 引导、心距 1.0 模拟教学与「晨光 / 小林」雨夜委托。
  2. **第二阶段 · 电梯里的信号**（`stage_02_latenight`）：深夜家庭来信与「老妈」心防对话。
  3. **终章 · 旧站台与破晓**（`stage_03_dawn`）：001 号标红委托「高明 / 许静」，凌晨旧站台收束全剧伏笔。

---

## 开发环境

| 项目 | 版本 / 说明 |
| --- | --- |
| **Unity 引擎** | `6000.0.85f2`（Unity 6 LTS） |
| **渲染管线** | Universal Render Pipeline (2D URP) `17.0.4` |
| **UI 与输入** | Unity uGUI `2.0.0` + Input System `1.20.0` |
| **默认分辨率** | `1920 × 1080`（16:9 横屏） |

---

## 项目目录结构

```text
Assets/
├── Art/                 # 聊天界面、距离轨道、草稿栏、弹窗等 UI 美术贴图
├── Data/UI/             # 卡面与战斗 UI 样式配置资产（ScriptableObject）
├── Prefabs/UI/          # 聊天气泡、手牌卡面、弹窗、外链浏览器等预制体
├── Resources/
│   ├── Audio/           # 雨夜环境音与反馈音效
│   ├── Fonts/           # 思源黑体（UI）与思源宋体（叙事台词）
│   ├── GameData/        # JSON 驱动的关卡、剧情、卡牌、线索与外链配置
│   │   ├── manifest.json
│   │   ├── clues.json
│   │   ├── links.json
│   │   ├── stage_01_prologue/
│   │   ├── stage_02_latenight/
│   │   └── stage_03_dawn/
│   └── UI/              # 主菜单雨街封面、CardRain 2x 渐隐雨窗卡面素材、外链配图与头像
├── Scenes/
│   ├── BattleScene.unity   # 主入口场景（包含主菜单封面、自检启动与完整三章流程）
│   └── LinkTestScene.unity # 外链浏览器独立测试场景
└── Scripts/
    ├── Core/            # 战斗状态机、距离规则、融合回合与草稿队列解算
    ├── Data/            # JSON 加载器、数据校验器（GameDataValidator）、富文本标记解析
    ├── Feedback/        # 音效与视听反馈路由
    ├── Flow/            # 章节流程、多会话管理、线索与战斗控制器
    ├── Framework/       # 对象池、事件总线、故事时钟与字体辅助
    └── UI/              # 封面、启动页、聊天流、战斗手牌、外链浏览器与新手聚焦高亮
```

---

## 快速开始

1. 使用 **Unity Hub** 安装 Unity **`6000.0.85f2`**（勾选 *Windows Build Support* 模块）。
2. 克隆仓库并在 Unity Hub 中添加项目根目录：
   ```bash
   git clone https://github.com/Yjcw/Distance.git
   ```
3. 打开主入口场景 `Assets/Scenes/BattleScene.unity`，点击 **Play** 即可从主界面封面开始体验完整三章流程。

---

## Windows 打包发布步骤

1. **检查 Build Settings**：打开 `File -> Build Profiles`（Unity 6；旧菜单位置为 `Build Settings`），确认平台为 **Windows (x86_64)**，且 **Scene List** 已勾选 `Assets/Scenes/BattleScene.unity`（索引 `0`）。
2. **设置应用信息（Player Settings）**：点击左下角 `Player Settings...`，建议修改：
   - **Company Name**：团队或个人名称（避免默认 `DefaultCompany`）
   - **Product Name**：`心距` 或 `Distance`（避免默认 `My project (1)`）
   - **Resolution and Presentation**：推荐 `Fullscreen Mode = Fullscreen Window`（或 `Windowed` 并勾选 `Resizable Window` 方便多分辨率测试），默认分辨率 `1920 × 1080`。
   - **Other Settings -> Scripting Backend**：快速测试选 `Mono`，正式发布可选 `IL2CPP`（需安装 Visual Studio C++ 桌面开发工具）。
3. **执行构建**：回到 `Build Profiles`，点击 **Build**（或 **Build And Run**），选择一个**项目目录外的空文件夹**（如 `Builds/Distance_Win64`）输出即可。
4. **分发打包**：将输出目录内的 `.exe`、`_Data/`、`UnityPlayer.dll`、`MonoBleedingEdge/`（或 `GameAssembly.dll`）整体压缩为 `.zip` 分发，**不可只单独拷贝 `.exe`**。

---

## 数据校验与扩展

所有剧情对话、卡牌数值、外链帖子与线索均以 UTF-8 JSON 存放在 `Assets/Resources/GameData/` 下，启动时由 `GameDataLoader` 加载并经 `GameDataValidator` 校验引用完整性（关卡、会话、卡牌、线索、外链 ID）。修改 JSON 后无需重新绑定场景即可直接生效。
