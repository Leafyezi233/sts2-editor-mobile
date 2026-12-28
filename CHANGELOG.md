# STS2 Editor Mobile — 变更记录

本文件只记录**已在本机实测验证**的事实与改动。未验证的推测不写入。

---

## 0. 环境与验证方式（全部实测）

| 项 | 事实 |
|---|---|
| 游戏 | `E:\SteamLibrary\steamapps\common\Slay the Spire 2`，release_info.json = v0.111.0 / commit 41cef1ea |
| 唯一可行启动方式 | `Start-Process 'steam://rungameid/2868840'`。直接启动 `SlayTheSpire2.exe` 会因 `Cannot initialize Steam Input because Steamworks is not initialized.` 退出，且**不扫描 mods** |
| 日志 | `C:\Users\91298\AppData\Roaming\SlayTheSpire2\logs\godot.log`（每次启动轮转） |
| 冷启动到 mod 初始化 | 约 20–25 秒；无热重载，改代码必须重启游戏 |
| 构建 | `cd E:\sts2-editor-port\src-mobile\STS2EditorMobile; dotnet build`（.NET SDK 9.0.305） |
| 部署 | 把 `bin\Debug\STS2EditorMobile.dll` 复制到 `<game>\mods\STS2EditorMobile\` |
| 自动化验收 | 写 `mods\STS2EditorMobile\autotest.flag` → 启动 → 日志出现 `AUTOTEST done`；截图落在 `mods\STS2EditorMobile\shots\` |

### mod 生效的前置条件（踩过的坑，2026-11-01 定位）

`settings.save`（`...\Roaming\SlayTheSpire2\steam\<steamid>\settings.save`，明文 JSON）里的 `mod_settings` **必须包含 `mod_list`**，每个 mod 形如
`{"id":"STS2EditorMobile","is_enabled":true,"source":"mods_directory"}`。
只有 `{"mods_enabled": true}` 时游戏会跳过所有 mod，日志为
`Skipping loading mod <X>, user has not yet seen the mods warning` + `Asset not cached: res://scenes/ui/confirm_mod_loading_popup.tscn`。
（当时根因是 Steam 账号 profile 换了：`76561198853703835` → `76561199061353075`，新 profile 缺 mod_list。）

---

## 1. v0.111 内容基线（实测）

mod 初始化时（`ModelDb.Init` postfix）：

```
cards=597 relics=299 potions=66 events=57 enchantments=24 afflictions=10
powers=286 characters=5 monsters=107 encounters=85 acts=4
```

主菜单阶段 `ModelDb.AllCards` 变为 **1111**，全部是 `CARD.` 前缀：其中约 514 条来自内容 mod 的 `CARD.CHAOS_*`（如 `CARD.CHAOS_CARD000`、`CARD.CHAOS_NECROBINDER_CARD086`）。**不是重复注册，是 mod 真内容**，编辑器如实列出。

其它实测事实：
- 卡牌 Id 形如 `CARD.STRIKE_IRONCLAD`（各角色独立，没有 `CARD.STRIKE`）；`Title` 是本地化中文。
- `CardModel.CanonicalEnergyCost` 是 protected 字段（`<CanonicalEnergyCost>k__BackingField`），必须反射读写，写后调 `InvokeEnergyCostChanged()`。
- 游戏逻辑视口**恒为 1920×1080**（stretch 保比例）。窗口 1200×540 时截图是 960×540 加左右黑边，UI 布局不变 → 手机端无法靠窗口宽度重排，只能整体放大 UI。
- 设备检测实测：`dpi=144 screen=2560x1600 diag=21.0in` → 判定桌面 → scale 1.00。

---

## 2. 改动记录

### 2026-11-01 · 首个可用版本（producer: workbuddy-ai/deepseek-v4.1-flash）

新增文件（`E:\sts2-editor-port\src-mobile\STS2EditorMobile\`）：

| 文件 | 作用 |
|---|---|
| `STS2EditorMobile.csproj` | net9.0，Reference `sts2`/`0Harmony`/`GodotSharp` 均 `Private=false`，`EnableDynamicLoading=true` |
| `ModEntry.cs` | `[ModInitializer(nameof(Init))]`；Harmony `PatchAll`；`ModelDb.Init` postfix 里应用补丁并统计内容数 |
| `EditorUi.cs` | 主菜单「编辑 / EDIT」按钮 + 全屏编辑面板 + 单项编辑页 + 描述文本页，全部程序化构建（无 .pck） |
| `Patches.cs` | `patches.json` 声明式数值补丁引擎；`Collect/Resolve/VarsOf/SetVar/DescOf/OverrideDescription/Save` 全走反射，兼容卡牌/遗物/药水/事件 |
| `SelfTest.cs` | `autotest.flag` 触发的无人值守 UI 自测（真实 `EmitSignal(Pressed)` + 截图） |

已验证行为：
- 主菜单出现按钮（日志 `main-menu button attached`），点击打开面板（`editor panel opened, ui scale=1.00`）。
- 四类 tab 切换正常，数量 `card 1111 / relic 299 / potion 66 / event 57`。
- 改数值 → 立即反映到描述预览（`GetDescriptionForPile(PileType.Hand, null)`）；保存写 `patches.json`（`PATCH saved N entries`）；重载后 `PATCH loaded` → `PATCH done, N/N entries touched`。
- 描述用 RichTextLabel + 自写 `ToBbcode` 渲染游戏自己的 `[gold]…[/gold]` 标记。

### 2026-11-01 · 修复与适配（producer: workbuddy-ai/deepseek-v4.1-flash）

1. **描述被 SmartFormat 破坏** → `DescOf` 不再优先调 `GetFormattedText()`（空变量字典会报 `No source extension could handle the selector named "Damage"` 并把占位符改写成 `(Damage:diff())`）；改为「原始模板 → 反射 `GetDescriptionForPile` → 自写正则替换（未知 token 原样保留）」。日志中 Localization formatting error 归零。
2. **列表去重** → `Patches.Collect` 用 `HashSet<string>(OrdinalIgnoreCase)` 按 Id 去重（对当前内容集无实际效果：1111 条确实都是唯一 Id）。
3. **窗口缩放无效** → 先 `Window.Mode = Window.ModeEnum.Windowed` 再 `DisplayServer.WindowSetSize`，用完恢复原 mode。
4. **DPI 自适应**（`EditorUi.Scale`）：`dpi>=220` 或物理对角线 `<9.0in` 判为手机 → 整体 ×1.8；所有尺寸经 `S(px)` 换算。可用 `mods\STS2EditorMobile\ui_scale.txt`（单个数字）强制覆盖。桌面实测 scale=1.00，强制 1.8 的布局已在 1200×540 下截图验证。
5. **描述编辑拆成独立全屏页**（`ShowTextEditor`，节点 `textedit_editor`/`textedit`/`textapply`/`textcancel`）：手机软键盘会吃掉半个屏幕，内联 TextEdit 不可用。描述预览移到步进器**上方**，改数值时始终可见。
6. 列表上限 600 → 1200，超限时状态栏提示「用搜索缩小范围」。

最近一次全量自测（2026-11-01）：`AUTOTEST done`，19 张截图，`patches.json` 落盘内容为
`CARD.ABRASIVE cost=5 vars={ThornsPower:4, DexterityPower:1} description="测试：获得{DexterityPower:diff()}点[gold]敏捷[/gold]，获得{ThornsPower:diff()}点[gold]荆棘[/gold]。"`

---

## 3. 未验证 / 待办

- **手机真机验收未做**：`adb devices` 为空。DPI 判定为启发式，未在真实 Android 设备上确认。
- 软键盘弹出时面板是否被遮挡、`TextEdit` 是否触发系统键盘：未验证。
- 保存后是否需要重启游戏才影响新开一局：当前实现直接改 canonical 模型，未做「局内即时生效」的端到端验证。
- 尚未实现：`.sts2pack` 导入导出、图形化行为（Graph）编辑、素材绑定、版本跟随。

### 2026-11-01 · Journal 载体雏形（producer: workbuddy/deepseek-v4.1-flash）

目的：解决「编辑器做的改动如何跟着存档走」。结论是 mod 无法在游戏模型注册表之外新建 CardModel 子类（标题/描述靠 ModelId 查本地化表），因此改为把 journal JSON 用 HTML 注释包裹后嵌进一张真实卡牌的描述文本作为可移植载体。

新增 `Journal.cs`（E:\sts2-editor-port\src-mobile\STS2EditorMobile\Journal.cs）：JournalCustomCard/SavedRun/JournalData 三个数据类；Journal 静态类（FilePath/ Load/ Save/ SyncFromPatches/ Payload/ RecordRun）；JournalDevice.OnCombatBegin(ICombatState) 目前只做日志探针 DEVICE combat begin: deck=N hand=N hand-cards=...

配套：Patches.cs 新增 public static string StrProp(object,string) 与 public static int GetCanonicalCost(CardModel)；ModEntry.cs 订阅 CombatManager.Instance.CombatBegan += JournalDevice.OnCombatBegin（C# 事件非可 patch 方法）并 using MegaCrit.Sts2.Core.Combat；EditorUi.cs header 新增 journal 按钮调 Journal.SyncFromPatches()。

编译：dotnet build 0 错误（15 个 CS8632/CS0414 警告）。尚未启动游戏验证 CombatBegan 探针（启动前需用户同意，m00974）。

**实测（2026-11-02 19:41 启动，用户手动开一局进入战斗）**：

- 日志：`[INFO] [STS2EM] DEVICE subscribed CombatManager.CombatBegan` → `[INFO] [STS2EM] DEVICE combat begin: deck=12 hand=0 hand-cards=`
- 结论：CombatManager.CombatBegan 订阅在真实战斗中确实触发，且 onCombatBegin 能拿到 player.PlayerCombatState（读到 DrawPile.Cards.Count=12）。
- 时序事实：CombatBegan 时刻 hand=0，起手牌是之后才抽的 → 载体卡注入不能依赖手牌，应挂 TurnStarted 或直接往 DrawPile 加。
- 同时实证：patches.json 在新开一局里被应用（PATCH loaded 1 entries 出现在战斗前）。
- 新增 mod 前置：这次启动前删了 autotest.flag（不做 UI 自测），只部署 dll 63488 字节到 mods\STS2EditorMobile\。



### 2026-11-04 · B0 失败复盘 + 学习开源做法重做（producer: workbuddy/deepseek-v4.1-flash）

背景：B0（注册自定义 CardModel → 进牌库 → 打出造成伤害）连续两轮失败，用户要求「学习开源方案，不要盲目单干」。

读开源参考（本机已解压的 `E:\sts2-editor-port\src\Scripts\Editor\Runtime\`，只借鉴做法不复制代码）后得出正确注册链：
1. `RuntimeDynamicTypeFactory`（RuntimeDynamicTypeFactory.cs:86-105）用 Reflection.Emit 在运行时生成 `sealed class : CardModel`，构造函数调用 CardModel 的 **非公开 5 参构造** `(int, CardType, CardRarity, TargetType, bool)`。
2. `RuntimeDynamicContentRegistry.EnsureRegistered`（RuntimeDynamicContentRegistry.cs:170-198）的顺序是：
   `ModelDb.GetId(type)` → `RuntimeModelIdSerializationCacheBridge.EnsureMapped(id)` → `ModelDb.Inject(type)` → `ModelDb.GetById(type)` → `model.InitId(model.Id)`。
3. **让新卡进游戏的正规做法不是往 deck 里 AddCard，而是 Harmony Postfix 卡池**：`CardPoolModel.get_AllCards` / `get_AllCardIds` 追加自定义卡（RuntimeDynamicContentPatches.cs:17-33）。事件同理打在 `ModelDb.get_AllEvents`。
4. `RuntimeModelIdSerializationCacheBridge.cs` 反射改 `ModelIdSerializationCache` 的 4 个私有静态 map + `CategoryIdBitSize/EntryIdBitSize/Hash`（FNV-1a）。**推断**：没有这一步，新增 ModelId 在 StartRun 序列化时会让索引/哈希失配 → 这很可能就是上一轮 `B0 A AddCard OK` 之后紧接的 `NullReferenceException @ NRunSubmenuStack.GetSubmenuType_Patch1`（未直接证实）。

本轮改动（E:\sts2-editor-port\src-mobile\STS2EditorMobile\）：
- `B0.cs` 重写：`Register()` = GetId → 自研 `EnsureModelIdMapped`（FNV-1a，与游戏算法一致）→ Inject → GetById → `InitId`；暴露 `B0.Card`。删除了原来错误的 `OnRunStarted`/AddCard 逻辑。
- 新增 `B0Patches.cs`：`CardPoolModel.get_AllCards`/`get_AllCardIds` Postfix 注入 `B0.Card`，但**默认关闭**，只有 mods 目录存在 `b0pool.flag` 才生效（避免卡池 Pool 未赋值导致奖励 UI NRE）。
- `Journal.cs` `JournalDevice` 新增 `MaybeInjectTestCard`：仅当 `mods\STS2EditorMobile\b0test.flag` 存在时，战斗开始用 `combat.CreateCard<TestCard>(player)` + `CardPileCmd.AddGeneratedCardToCombat(card, PileType.Draw, player, CardPilePosition.Top)` 把测试卡塞进抽牌堆顶（保证起手抽到、可打出）。
- `ModEntry.cs` 移除 `RunManager.RunStarted` 订阅。

编译：`dotnet build` 0 错误；dll 71680 字节已部署到 mods\STS2EditorMobile\；已写 `b0test.flag`，未写 `b0pool.flag`。**待用户启动游戏新建一局实证**（启动前需用户同意，m00974）。

### 2026-11-04 · B0 生死验证通过（producer: workbuddy/deepseek-v4.1-flash）

路线修正：上一轮给 mod 加 `dependencies:["BaseLib"]`，但本机 profile（steam\76561199061353075）的 `settings.save → mod_settings.mod_list` 里 BaseLib `is_enabled:false`，游戏直接 `Tried to load mod STS2EditorMobile, but it depends on mods which have not been loaded: BaseLib!` → 我们整个 mod 被跳过。已回退为**自包含、不依赖 BaseLib**：TestCard 直接继承 CardModel，manifest `dependencies:[]`，csproj 移除 BaseLib 引用。

**实测（用户 Steam 启动，新建一局进第一场战斗）日志闭环：**
- `B0 registered canonical: type=TestCard id=CARD.TEST_CARD title=测试卡`
- `B0 pool assigned: CARD_POOL.IRONCLAD_CARD_POOL -> CARD.TEST_CARD`
- `B0 draw inject ok success=True draw=12`
- `B0 TestCard playing on 缩小甲虫` → `B0 TestCard damage dealt`
→ **B0 判定通过**：新卡成功注册、进抽牌堆、起手抽到、打出 12 伤害、不再崩（此前的 `is not in any card pool` 已由 `_pool` 反射赋值 + CardPoolModel.AllCards/AllCardIds Postfix 解决）。

遗留 2 个缺口与修复（dll 76288 已部署，待启动复核）：
1. **卡面没有描述**：CardModel.Description 是 LocString，靠本地化表 key 取值。新增 `B0.EnsureLocalization()`：取一张真实卡的 `Description.LocTable/LocEntryKey` 反推 key 命名格式，用 `LocManager.Instance.GetTable(tbl).MergeWith({titleKey,descKey})` 注入 `CARD.TEST_CARD.description = "造成 12 点伤害。"`。注意 `GetDescriptionForPile` 不是 virtual（CS0506），无法 override，只能走本地化表。
2. **右上角牌库列表看不到**：之前只在战斗开始时注入到抽牌堆，未进玩家牌库。新增 `B0.OnRunStarted(RunState)`：`_card.ToMutable()` 得无 owner 克隆 → `state.AddCard(clone, player)` 进玩家牌库；ModEntry 重新订阅 `RunManager.Instance.RunStarted += B0.OnRunStarted`。Journal 战斗注入在 `B0.InDeck` 为真时跳过，避免重复。

### 生命周期防护与本地化键修正（producer: moyuugpt/gpt-6-astra）

- `src-mobile/STS2EditorMobile/B0.cs:24-64`：永久牌库测试需要显式 b0deck.flag 且为单人；按当前牌库检查重复，注册 owner 后确保 AddInternal 入永久牌堆。移除跨局静态 InDeck。描述与标题改取测试卡自身 LocString 的表与键，不再从其他卡字符串替换猜测。
- `src-mobile/STS2EditorMobile/Journal.cs`：战斗测试不再依赖数值补丁非空；只在单人且永久牌库和战斗卡集合均无测试卡时注入。
- `src-mobile/STS2EditorMobile/STS2EditorMobile.json:10`：affects_gameplay=true。
- 验证：项目目录执行 `dotnet build --no-restore -v quiet`，输出 19 个警告、0 个错误，耗时 0.86 秒。警告为 CS8632 与 CS0414。没有部署或启动游戏；描述显示、永久牌库及读档仍未实测，不能视为通过。

### 内容协议起步（producer: moyuugpt/gpt-6-astra）

- 新增 `src-mobile/STS2EditorMobile/ContentPackage.cs:1-72`：纯数据包/卡牌/效果定义，schema=1，package:card 组合身份；验证 ID、重复卡牌、费用及效果数值。当前定义 damage/block/draw/energy，仅协议层，尚未接入游戏执行或 UI。
- 验证：`dotnet build --no-restore -v quiet` 输出 19 个警告、0 个错误，0.84 秒。未做游戏测试。
- 从 NuGet 官方 flatcontainer 下载并解包 Mono.Cecil 0.11.6 到 tools；当前仅候选依赖，尚未接入导出或验证 Android 运行。


### 独立模板与双包结构校验（producer: moyuugpt/gpt-6-astra）

- 新增 src-mobile/ContentRuntime/ContentRuntime.csproj 与 DefinedCard.cs：协议源码链接编入模板，通过嵌入 content.json 读取定义；基础 damage/block/draw/energy 顺序执行，按 IsUpgraded 选择数值。只引用游戏程序集，不引用编辑器。尚未实现注册入口、本地化描述与手机接入，不能当成可安装成品。
- 新增 src-mobile/ContentExport/PackageExporter.cs：Mono.Cecil 改写真实程序集名 Sts2Content_<packageId>；由完整 package:card 的 SHA256 生成具体卡牌类型名及构造器，内容嵌入程序集，无固定槽位。依赖包元数据 Mono.Cecil.nuspec:10 声明 MIT；尚未准备分发许可证文件。
- 两个新项目 dotnet build -v quiet 均 0 警告、0 错误（2.27 秒、1.27 秒）。
- tools/ExportSmoke/Program.cs 最小结构检查，命令：在 tools/ExportSmoke 执行 dotnet run -- "E:/sts2-editor-port/src-mobile/ContentRuntime/bin/Debug/net9.0/Sts2ContentTemplate.dll"。退出 0，7 条 PASS：双包程序集身份不同、同局部 ID 类型不同、增卡/重排身份不变、有具体构造器、内容已嵌入、无 Editor/Mono.Cecil 运行依赖、重复 ID 拒绝。
- 以上仅 PE/元数据校验，未加载游戏或 Godot；未证实 ModelDb 生成 ID、存读档或 Android 兼容。未部署或启动游戏。

### 独立注册入口与 ZIP 封装（producer: moyuugpt/gpt-6-astra）

- src-mobile/ContentRuntime/RuntimeEntry.cs 新增 ModInitializer、独立 Harmony ID、ModelDb/序列化缓存初始化与 Preload 钩子；按具体类型注册卡牌并加入铁甲战士卡池，使用实际 LocString 键注入基础中文描述。SerializationBridge.cs 从本项目 B0 桥接整理，缓存映射失败改为抛出并阻止继续注册。私有接口及缓存算法仍需要游戏验证。
- src-mobile/ContentRuntime/DefinedCard.cs 新增基础/升级数值说明。描述暂为静态文字，不声称支持战斗增益动态数字或语言切换刷新。
- src-mobile/ContentExport/PackageExporter.cs 新增 BuildModZip，打包匹配的 DLL/manifest、内容 JSON 和安装提醒；运行包不附带编辑器或 Cecil。
- 验证：ContentRuntime 执行 dotnet build -v quiet 输出 0 警告、0 错误，1.12 秒。tools/ExportSmoke 执行上一条记录的 dotnet run 命令退出 0，共 9 条 PASS，新增检查 ZIP 的 DLL/manifest 匹配、导出保留 ModInitializer。仅结构检查，未加载游戏或 Godot。
- 未部署/启动游戏，尚未接入手机编辑 UI、用户数据目录及编辑器导出按钮。实际双包加载、存读档、Android 运行未验证。

### 新卡编辑入口与用户目录草稿（producer: moyuugpt/gpt-6-astra）

- src-mobile/STS2EditorMobile/ContentEditorUi.cs 新增滚动表单：包/卡 ID、标题、费用、有序伤害/格挡/抽牌/能量效果及升级值，多卡选择、草稿保存/读取、独立 ZIP 导出。草稿与导出使用 Godot user://sts2-content-editor，不写游戏安装目录；草稿临时文件替换，导出随机后缀避免覆盖旧包。Android 用户目录的外部分享/安装尚未接入。
- src-mobile/STS2EditorMobile/EditorUi.cs:200 附近新增新卡入口；STS2EditorMobile.csproj 链接导出器源码、复制 Cecil 依赖并构建/内嵌运行时模板，运行时模板不是编辑器的程序集引用。
- 验证：编辑器目录执行 dotnet build -v quiet，退出 0，19 个原有警告、0 错误，1.46 秒。未启动游戏、未部署；表单实际触控布局、草稿交互和 Android 路径权限未实测。依赖许可证随编辑器分发及打包仍待处理。

### 编辑器依赖分发与表单保存修正（producer: moyuugpt/gpt-6-astra）

- src-mobile/STS2EditorMobile/Mono.Cecil.LICENSE.txt 保存 Cecil 0.11.6 原版 MIT 版权及许可全文；来源 https://cdn.jsdelivr.net/gh/jbevain/cecil@0.11.6/LICENSE.txt （HTTP 200）。原始 raw.githubusercontent.com 获取失败，未以猜测版权文本替代。STS2EditorMobile.csproj:30-31 将许可证和 manifest 复制到输出目录。
- ContentEditorUi.cs Store 改为验证候选包后才更新内存包，避免校验失败先污染包 ID；拆开“保存当前卡”和“添加下一张”，避免保存当前卡后立即导出时隐式多出一张复制卡。
- 验证 dotnet build -v quiet -clp:ErrorsOnly：19 警告、0 错误，1.37 秒；输出目录确认 STS2EditorMobile.dll 117760 字节、Mono.Cecil.dll 361472 字节、manifest 314 字节、许可证 1098 字节。未部署/未启动游戏。
- Android 导出文件外部访问仍未实现：需确认用户启动器名称/版本、mods 导入方式及可访问路径，不能假定桌面 ShellOpen 或通用目录选择器支持 Android SAF。

### 内嵌模板导出检查与 ID 边界（producer: moyuugpt/gpt-6-astra）

- ContentPackage.cs:46 改用绝对起止锚点，拒绝尾部换行（旧 $ 可匹配末尾换行前）。首次编辑因脚本反斜杠转义丢失导致正常 ID 被拒，离线检查退出 1；读取源码定位后修正，未部署错误版本。
- tools/ExportSmoke/Program.cs:30 起新增非法 ID 五例、编辑器内嵌模板与当前模板字节一致、从编辑器提取模板直接导出检查。
- 编辑器目录运行 dotnet build -v quiet -clp:ErrorsOnly 后运行 dotnet run --project ../../tools/ExportSmoke -- "../ContentRuntime/bin/Debug/net9.0/Sts2ContentTemplate.dll" "bin/Debug/STS2EditorMobile.dll"，退出 0；编译 19 警告/0 错误，16 项 PASS。仅离线元数据检查，没有加载游戏/Godot。Android 启动器信息仍待用户答复。

### 工坊格式核对与新卡属性第一批（producer: moyuugpt/gpt-6-astra）

- 实际读取工坊 2868840/3747531952/RandomForeseer.json、3747557357/SpeedX.json、3747602295/mod_manifest.json；确认最低版本字段为 min_game_version。修正 ContentExport/PackageExporter.cs 和 STS2EditorMobile.json 原 minGameVersion 拼写。本次只核对文件结构，不宣称加载验收通过。
- ContentPackage.cs 新增 Type（Auto/Attack/Skill）、Rarity（Common/Uncommon/Rare）、UpgradedCost、Keywords（Exhaust/Ethereal/Innate/Retain），旧草稿缺省保持旧行为。DefinedCard.cs 接入 CanonicalKeywords、OnUpgrade/EnergyCost.UpgradeBy；ContentEditorUi.cs 接入选择框、升级费用及关键词复选框，支持保存读取。
- 首次运行时编译 CS0507：CanonicalKeywords 为 public，修正 protected override 为 public override 后，编辑器 dotnet build -v quiet -clp:ErrorsOnly 成功：19 警告、0 错误，2.16 秒。未启动游戏。卡池选择、更多效果和新字段离线回归仍待后续轮次完成。

### 逐卡角色卡池（producer: moyuugpt/gpt-6-astra）

- ContentPackage.cs 新增 Pool，缺省 IroncladCardPool，允许 Silent/Regent/Necrobinder/Defect/ColorlessCardPool；依据 apidump/all_megacrit.txt:30628-30810 的实际卡池类型名称。
- ContentRuntime/RuntimeEntry.cs 改用按 ModelId 的卡池映射，AllCards/AllCardIds 仅追加匹配该池的自定义卡；不再把整个包统一加入铁甲池。DefinedCard.cs 暴露 PoolName。ContentEditorUi.cs 接入六种卡池选择并保存/读取。
- 验证：编辑器 dotnet build -v quiet -clp:ErrorsOnly，19 警告、0 错误，1.93 秒。没有部署或启动游戏。卡池奖励实际抽取、更多状态效果、合并回归和 Markdown 更新仍待完成。

## [属性扩展与工坊核对] — 2026-11-04

producer: moyuugpt/gpt-6-astra。补充此前记录：用户已确认只需工坊同类文件结构，Android 启动器分享接口不再是前置阻塞。

- 本机三个工坊清单核对发现 min_game_version 字段；已修正导出器和编辑器清单。只核对本地实例，并非宣称所有工坊模组或游戏加载已通过。
- 新卡现可设置 Auto/Attack/Skill、Common/Uncommon/Rare、升级费用、消耗/虚无/固有/保留，以及五角色和无色共六卡池。旧草稿缺省保持原行为。
- 基础四效果之外增加自身力量、敌人虚弱、敌人易伤，合计七效果；描述及目标选择同步。状态执行采用游戏 PowerCmd.Apply，实际战斗尚未验证。
- 验证：dotnet build -v quiet -clp:ErrorsOnly（Windows，本日，编辑器目录）19 警告、0 错误，1.45 秒。沿用前述 ExportSmoke 命令，退出 0，25 项 PASS，包括新属性/状态导出再读取、工坊字段、旧定义缺省、六项非法属性拒绝。未加载游戏/Godot、未部署。
- 运行时卡池、升级、关键词与状态效果均待集中游戏验收。自定义图片、群体目标、复杂条件逻辑不在本批完成范围。

### PC 验收准备与首次启动（producer: moyuugpt/gpt-6-astra）

- 用户明确同意 PC 验收后，新增 tools/AcceptancePack 生成器；dotnet run --project tools/AcceptancePack -- "src-mobile/ContentRuntime/bin/Debug/net9.0/Sts2ContentTemplate.dll" "acceptance/pc-round1" 退出 0，生成 accept_alpha.zip 和 accept_beta.zip。两包局部卡 ID 同为 probe，包 ID 不同；A 为6伤害+1虚弱，B为7格挡+1力量，均固有、费用1升级0。
- 安装到游戏 mods/Sts2Content_accept_alpha 与 mods/Sts2Content_accept_beta，拒绝覆盖既有同名目录；未覆盖编辑器，未修改存档或模组启用设置。通过 steam://rungameid/2868840 启动，确认 SlayTheSpire2 进程存在。
- Roaming/SlayTheSpire2/logs/godot.log:23-28 确认两个新清单均被扫描，附加 content.json 被正确识别为非清单并跳过。清单被扫描不等于 DLL 已启用或卡牌验收通过；待用户界面确认。

### 图鉴不可见定位与修复（producer: moyuugpt/gpt-6-astra）

- 用户反馈两张卡不显示。通过 tools/RuntimeInspect 使用 Cecil 只读游戏 IL，确认 CardModel 构造器第五参数名 shouldShowInCardLibrary，直接写入同名后备字段；DefinedCard.cs 错误传 false。现改 true。此前 DLL 初始化成功不能证明卡牌图鉴显示成功。
- 编辑器构建 19 警告、0 错误；生成 acceptance/pc-round2 双包，尚未覆盖运行中游戏 DLL，等待用户退出后替换。
- 同次 IL 检查发现游戏序列化哈希使用 XxHash32，与历史桥接声称 FNV1a 一致不符；此为另一个待修正问题，不将存读档视为已通过。

### 合并图鉴与原生缓存注册修正（producer: moyuugpt/gpt-6-astra）

- RuntimeEntry.cs 移除等待缓存初始化和手工 SerializationBridge 调用；改在 ModelDb.Init 后及缓存 Init 前注册，交给游戏自身 ContentSorter/XxHash32 处理 ID。旧桥接源码保留但独立运行时不再调用；旧编辑器 B0 不在此次验收启用范围。
- 编辑器编译 19 警告、0 错误，25 项离线检查通过；生成 acceptance/pc-round3 两包。用户确认退出后，进程检查通过，原安装包备份到 acceptance/installed-before-round3，再覆盖两个验收包。未启动游戏、未修改存档；修正的实际图鉴与存读档效果待重启确认。

### PC 图鉴显示用户确认（producer: moyuugpt/gpt-6-astra）

- 用户在安装 round3 并重启后确认两张验收卡已出现于图鉴。此为用户目视确认，不等于战斗效果、升级或存读档通过。后续验收仍需直接获取测试卡，避免随机刷奖励。

## 开源参考运行时优化（producer: moyuugpt/gpt-6-astra）

- 参考 [MIT BaseLib CustomCardModel 固定提交](https://github.com/Alchyr/BaseLib-StS2/blob/c070755d11ec062f6c97c4dda1a205d975ed066a/Abstracts/CustomCardModel.cs) 中明确表达 GainsBlock 的设计，本项目按自身效果定义独立实现格挡语义标记，未引入 BaseLib 依赖或复制其实现。
- [DefinedCard.cs:28–31](<E:/sts2-editor-port/src-mobile/ContentRuntime/DefinedCard.cs#L28-L31>) 改为延迟建立只读接口字典，替代每次按卡 ID 扫描整个包；[DefinedCard.cs:53](<E:/sts2-editor-port/src-mobile/ContentRuntime/DefinedCard.cs#L53>) 新增 GainsBlock。
- [运行时项目](<E:/sts2-editor-port/src-mobile/ContentRuntime/ContentRuntime.csproj>) 排除废弃 SerializationBridge.cs 编译，避免继续将错误哈希桥接打入以后生成的模板；源码保留供追溯。[RuntimeEntry.cs:69](<E:/sts2-editor-port/src-mobile/ContentRuntime/RuntimeEntry.cs#L69>) 修正 Prefix 方法名称。
- 本次仅通过 read/grep 核对编辑落点，遵照用户暂停测试要求，未编译、未运行测试、未部署或启动游戏；不能将此前25项检查结果用于本次修改。动态描述、图片资源仍未在本批实现。













## [内容包编辑器：遗物与事件源码扩展] — 2026-11-05

producer: moyuugpt/gpt-6.1-sol。状态：源码已修改，未编译、未测试、未部署、未启动游戏；以下不是可用性验收。

- [ContentPackage.cs:11–178](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentPackage.cs#L11-L178>) 增加 schema 2、遗物规则、事件页面/选项、同包类型引用及校验；保留旧卡牌身份算法。旧包通过 UpgradeToCurrent 显式迁移。
- [DefinedRelic.cs:11–41](<E:/sts2-editor-port/src-mobile/ContentRuntime/DefinedRelic.cs#L11-L41>) 接入获得、战斗开始、自己回合开始和胜利触发，生命阈值、每战限制及克隆集合隔离；每战计数未声明存档属性，战斗中恢复状态未验证。
- [DefinedEvent.cs:11–82](<E:/sts2-editor-port/src-mobile/ContentRuntime/DefinedEvent.cs#L11-L82>) 增加页面状态、金币条件、过期回调/双击防护、失败后禁止重放奖励、本地化。页面状态未声明存档属性，不宣称支持事件中途恢复。命令并非事务，失败后结束事件，不回滚已发奖励。
- [ContentActions.cs:15–35](<E:/sts2-editor-port/src-mobile/ContentRuntime/ContentActions.cs#L15-L35>) 集中接入数值效果、付费、掉血、永久牌库卡奖励和遗物奖励。静态复核发现 PowerCmd.Apply 的来源参数是 CardModel 而非 AbstractModel，已改为 null；实际触发时机、抽牌选择上下文和奖励表现仍待验证。
- [RuntimeEntry.cs:43–65](<E:/sts2-editor-port/src-mobile/ContentRuntime/RuntimeEntry.cs#L43-L65>) 注册额外模型与本地化；[AdditionalContentPatches.cs](<E:/sts2-editor-port/src-mobile/ContentRuntime/AdditionalContentPatches.cs>) 追加共享遗物池和共享事件集合；[ContentAssetFallbacks.cs](<E:/sts2-editor-port/src-mobile/ContentRuntime/ContentAssetFallbacks.cs>) 暂时使用用户游戏内已有占位资源，不打包游戏图片，不包含自定义图片导入。
- [PackageExporter.cs:52–74](<E:/sts2-editor-port/src-mobile/ContentExport/PackageExporter.cs#L52-L74>) 为三类内容生成具体子类；新遗物/事件哈希加入 kind，旧卡哈希保持原样。尚未生成本次新模板，现有 bin/obj 不能当作此次实现产物。
- [AdditionalContentUi.cs](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/AdditionalContentUi.cs>) 新增竖向触控表单、遗物规则、事件页面/选项/奖励、纯遗物或纯事件包保存与导出入口；[ContentEditorUi.cs:89](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentEditorUi.cs#L89>) 保存卡时保留其他集合，读取允许无卡包。该入口不自动提交当前卡或未保存的子表单。
- 静态核对：read/grep 已确认上述落点；PowerShell + Mono.Cecil AssemblyDefinition.ReadAssembly 读取本机游戏元数据与相关 IL（Windows，2026-11-05），命令退出 0。输出确认 EventOption 完整构造器以 onChosen==null 设置 IsLocked，SetEventFinished 调用 SetEventState(empty) 并标记 IsFinished，ActModel.GenerateRooms 合并 AllSharedEvents，RelicPoolModel.AllRelicIds 返回 HashSet<ModelId>，PowerCmd.Apply 来源参数为 CardModel。没有执行游戏程序集逻辑，也没有编译或测试。
- 工具操作失败：一次无变化 edit 返回 old_string and new_string must differ；前两处有效修改已保留，后续重新继续。一次 grep 正则转义错误返回 error: unclosed group，改用无括号表达式后成功；以上不是编译/游戏失败。
- 后续未验证项：构建兼容性、三类双包共存、遗物触发时机与抽牌上下文、事件状态和异常退出、资源预载/占位显示、保存读档、Android 触控；自定义资源导入与更完整的内容删除/重排界面尚未实现。继续遵守用户不测试要求，游戏启动前另行联系用户。

## [手机测试包交付] — 2026-11-05

producer: moyuugpt/gpt-6.1-sol。用户要求先打包传手机测试；本次仅构建、打包和静态产物检查，未修改功能源码、未测试、未部署、未启动游戏。

- 执行 `dotnet build E:/sts2-editor-port/src-mobile/STS2EditorMobile/STS2EditorMobile.csproj -c Release --nologo`，退出 0，输出“22 个警告 / 0 个错误”。包含 DefinedEvent 两处 CS8602，未修复。
- [工程配置:34–37](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/STS2EditorMobile.csproj#L34-L37>) 重建并嵌入 Release 内容模板。Cecil 静态检查最终编辑器 DLL 内嵌资源输出 `Embedded template contains DefinedCard / DefinedRelic / DefinedEvent`、`Obsolete SerializationBridge absent`。
- [手机测试说明](<E:/sts2-editor-port/releases/mobile-test-20261105/STS2EditorMobile/手机测试说明.txt>) 列安装方式、入口、测试范围及尚未修复的注册时序、子面板状态、开战能量/选牌上下文、语言切换问题；不宣称独立导出 MOD 可运行或 Android 已验证。
- [最终手机测试 ZIP](<E:/sts2-editor-port/releases/STS2EditorMobile-mobile-test-20261105-standard.zip>) 共 237368 字节，5 个条目统一 `STS2EditorMobile/` 前缀，使用 `/` 分隔。包含编辑器 DLL、同名 JSON、Mono.Cecil.dll、MIT 许可证和说明，不含游戏 DLL、PDB、测试标志或源代码。SHA256：`F3749867AABCC9F1EE83070227AB2E4F34092052B0C87C9FFB002153BA8685A8`。
- 打包过程：初次 Compress-Archive 产生反斜线条目，未交付该初版；改用 ZipArchive 创建便携条目。首次新进程未加载压缩程序集出现 `找不到类型 [System.IO.Compression.ZipFile]`，未生成最终包；显式加载 System.IO.Compression/FileSystem 后退出 0，枚举条目和哈希成功。


## [手机字体与边距修正版 ui-fix1] — 2026-11-05

producer: moyuugpt/gpt-6.1-sol。按手机字体小、边距不足反馈调整新内容面板；未修改游戏运行逻辑，未启动游戏或做实机视觉验证。

- 新增 [ContentUiLayout.cs:8–39](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentUiLayout.cs#L8-L39>)：统一主题字体、下拉菜单、容器间距；Android 最低缩放1.8，字体24×scale、控件最低高60×scale、四边24×scale固定留白，滚动区额外右12/下24×scale。固定边距不是自动刘海安全区。
- [ContentEditorUi.cs](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentEditorUi.cs>) 与 [AdditionalContentUi.cs](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/AdditionalContentUi.cs>) 接入共享布局，去掉固定64高，卡牌效果改纵向、长操作按钮换行、摘要自动换行。旧数值编辑主面板未调整。
- 最终 `dotnet build .../STS2EditorMobile.csproj -c Release --nologo -v quiet` 退出0，输出20警告/0错误；增量构建未重新报告内容模板旧警告，不代表此前两处CS8602被修复。
- [交付 ZIP](<E:/sts2-editor-port/releases/STS2EditorMobile-mobile-ui-fix1-20261105.zip>)：238384字节，5条目，正斜线目录结构；SHA256 `76BAF854AC0C045D9DFA8C18359EDF4441C9614C2859B51B1D6DD3E688FB1507`。DLL SHA256 `E2AE2701952713F77A4A345AEF4EC4B7803D37DC0C460E2B30741A7721647AFD`。检查枚举条目及哈希命令退出0；未验证手机视觉结果。
- 操作失败记录：GodotSharp.xml不存在，改用Cecil读取GodotSharp.dll确认Button.AutowrapMode；一次无变化edit被拒绝（old_string and new_string must differ），未更改文件，随后读取记录并追加。

## [自建角色与卡牌归属候选版] — 2026-11-05

producer: moyuugpt/gpt-6.1-sol。状态：待验证；没有启动游戏、执行战斗/存档/手机验收或部署。

- [ContentPackage.cs:24–36](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentPackage.cs#L24-L36>) 升级 schema 3，保留旧卡身份；[角色定义:305](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentPackage.cs#L305>) 支持模板角色、初始生命/金币、本包初始卡牌数量与遗物。初始卡组/遗物可整体保留模板；没有逐项原版内容选择器。
- [DefinedCharacter.cs:11](<E:/sts2-editor-port/src-mobile/ContentRuntime/DefinedCharacter.cs#L11>) 接入角色模型、自己的卡池与名册；:73 起按自建角色实例路由21个原版资源路径，不分发原版素材。导出器增加角色与卡池具体类型；[主表单](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentEditorUi.cs>) 增加中文卡牌归属，[管理表单](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/AdditionalContentUi.cs>) 增加角色编辑。
- [RuntimeEntry.cs:20](<E:/sts2-editor-port/src-mobile/ContentRuntime/RuntimeEntry.cs#L20>) 改为先全部注入再配置池，移除提前 InitId；:53 独立本地化合并并接语言切换入口。修正子表单返回重复追加、包元数据不同步与纯非卡包自动提交默认卡的状态问题。均为源码修正，未作运行验证。
- 验证：`dotnet build E:/sts2-editor-port/src-mobile/STS2EditorMobile/STS2EditorMobile.csproj -c Release --nologo -v quiet`（Windows，2026-11-05）退出0，23警告/0错误；DefinedEvent.cs:36、43 的 CS8602 仍存在。Cecil 只读检查输出五种嵌入模型、21个原生字符串 getter、Release 模板字节一致，修正后的检查输出 `VERIFIED: No RuntimeEntry.InitId call` / `VERIFIED: Exporter contains character and pool emission`。未运行游戏逻辑或 ExportSmoke。
- [候选 ZIP](<E:/sts2-editor-port/releases/STS2EditorMobile-character-candidate-20261105.zip>) 247016字节、5个正斜线条目；SHA256 `ADD09248F111729A0206BD893CD294523E043BB1739A7FC5FBFADDD4FC08DA60`。DLL SHA256 `A0C7C5F41FA969EAFF2EF6C00F3C584B1610D12ACEB9D7FC6B7DDCC32773DFB7`。ZipArchive枚举与Get-FileHash最终退出0。内附安装和限制说明；旧导出 DLL 必须重新导出才获得新运行时。
- 未验证：角色选择/开局/奖励/存档与Android；模板特殊机制兼容、自建角色空卡池处理；遗物 combat_start 能量与交互抽牌问题仍未修复；自定义图片、删除/排序未在此批实现。
- 操作失败记录：首次静态检查正则因转义丢失报“正在分析‘::InitId(’－ ) 不足。”，不能采信其无调用结论；改 Contains 后检查退出0。首次ZIP检查的反斜线字面量丢失成空串，误报 `Nonportable ZIP path` 并退出1；保留已生成ZIP，用 `[char]92` 重新检查退出0，未重复打包。


## [手机触控 UI v2] — 2026-11-06

producer: moyuugpt/gpt-6.1-sol。仅修改新内容编辑UI；未启动游戏、未部署、未进行手机视觉或软键盘验收。

- [ContentUiLayout.cs](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentUiLayout.cs>) 统一68×scale按钮高度、64×scale输入高度、14×scale容器间距，保留Android最低1.8缩放；固定顶部返回/关闭和底部操作定位，数值添加68×scale加减目标，长文本多行编辑、深色分组与保存/删除操作配色。
- [ContentEditorUi.cs](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentEditorUi.cs>) 接入按钮与数值控件，效果独立分组和基础/升级标签，卡类型/稀有度中文显示。[AdditionalContentUi.cs](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/AdditionalContentUi.cs>) 接入规则/页面/选项分组、中文枚举展示及角色介绍/事件正文等多行输入；底层枚举值不变。删除嵌套行同时释放分组容器。旧数值编辑面板、协议和运行时未修改。
- 验证：`dotnet build E:/sts2-editor-port/src-mobile/STS2EditorMobile/STS2EditorMobile.csproj -c Release --nologo -v quiet -clp:ErrorsOnly`（Windows，2026-11-06）最终退出0，21警告/0错误，1.84秒。增量构建未重报的既有事件CS8602不代表已修复。源码复查发现刷新列表会清掉标题，已在Refresh重建标题后完成最终构建。
- [交付ZIP](<E:/sts2-editor-port/releases/STS2EditorMobile-mobile-ui-v2-20261106.zip>) 248590字节，5个正斜线条目；SHA256 `DB4BEABBD3F93E5AFC46EDDAF0E6B8F1F4977C7739A0203E10EA3FF9E6EF8424`。打包/ZipArchive枚举/Get-FileHash命令退出0。包含角色候选功能及已知风险说明，不是实机验证通过的正式版。

## [原生 AI 内容助手候选版] — 2026-11-06

producer: moyuugpt/gpt-6.1-sol。未启动游戏、未部署手机、未发送真实模型请求。

- [ContentAgent.cs:56](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentAgent.cs#L56>) 新增深复制候选、完整对象原子批量新增/修改和本地协议校验；仅卡牌/遗物/事件/角色，不支持删除、改包元数据或代码执行。未知属性拒绝。
- [ContentAgent.cs:79](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentAgent.cs#L79>) 使用原生C# HttpClient调用外部OpenAI兼容Chat Completions，HTTPS完整地址、禁重定向；最多6请求/24工具调用/2次错误修正、3分钟超时、响应1MiB上限。未引入Node/Python或Agent框架依赖。
- [ContentAgentUi.cs:11–103](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentAgentUi.cs#L11-L103>) 设置仅保存地址/模型，密钥会话内存；显式发送授权、快捷任务、停止/重试、本地字段差异、人工应用/单次撤销和基线指纹防覆盖。应用不自动保存/导出。关闭取消请求。手机键盘、网络/证书和服务商工具调用兼容性未验证。
- [ContentEditorUi.cs:135](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentEditorUi.cs#L135>) 接入入口，打开前保存当前卡到内存；运行时、内容协议与导出器未修改，AI实现不链接进独立内容运行时模板。
- 验证：`dotnet run --project E:/sts2-editor-port/tools/AgentSmoke/AgentSmoke.csproj -c Release --nologo`（Windows，2026-11-06）退出0，输出 `RESULT 16 PASS; no game or model network requests executed.` 覆盖候选隔离、同批引用、非法数值/未知字段/非法类型/断引用/重复修改拒绝、HTTPS地址与预取消；不验证真实API或Godot交互。
- 验证：`dotnet build E:/sts2-editor-port/src-mobile/STS2EditorMobile/STS2EditorMobile.csproj -c Release --nologo -v quiet -clp:ErrorsOnly` 最终退出0，21警告/0错误，1.91秒。既有运行时风险未修复。
- [候选ZIP](<E:/sts2-editor-port/releases/STS2EditorMobile-agent-candidate-20261106.zip>) 269312字节，5个正斜线条目；SHA256 `15B5D8C6D7BFC97F429386C55BC6B980656AA9EB2CB0EF5AF49155DC3EF7C254`。ZipArchive枚举及Get-FileHash退出0。包中附安装/联网/隐私和未验证说明，不是实机验收版本。
- 操作失败：一次无变化edit被工具以 `old_string and new_string must differ` 拒绝，未改变记录；重新读取后追加，保留旧条目。

## [检查后修复：持久化与开场上下文] — 2026-11-06

producer: moyuugpt/gpt-6.1-sol。未启动游戏、未部署手机、未调用真实模型服务；既有ZIP未更新。

- [SafeJsonFile.cs:8–43](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/SafeJsonFile.cs#L8-L43>) 新增共享读写：仅不存在时返回空数据，解析/权限/结构错误向上传递；保存前重读保护原文件，同目录唯一临时文件、Flush(true)、旧版 .bak 备份、完成后替换，失败清理临时文件。并发写入和Android文件系统原子性未验证。
- [Patches.cs:68–83](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/Patches.cs#L68-L83>) 与 [Journal.cs:54–65](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/Journal.cs#L54-L65>) 接入安全读写，不再吞掉读写错误；[Journal.cs:96](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/Journal.cs#L96>) 同步既有条目也保存，不再仅新增ID时保存。
- [EditorUi.cs:465–507](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/EditorUi.cs#L465-L507>) 重存保留既有描述覆写，按类型+ID替换/还原；读取、保存、还原和记录本同步失败显示错误而非假成功。
- [ContentAgentUi.cs:65](<E:/sts2-editor-port/src-mobile/STS2EditorMobile/ContentAgentUi.cs#L65>) 请求结束直接释放CTS，不再依赖关闭后会被跳过的Godot界面回调。
- [DefinedRelic.cs:22–36](<E:/sts2-editor-port/src-mobile/ContentRuntime/DefinedRelic.cs#L22-L36>) combat_start改为首个己方AfterPlayerTurnStartEarly执行，使用真实PlayerChoiceContext；pending在await前消费，普通turn_start保持独立。**时机变化**：HP条件和规则效果都延后到首次己方回合；重置能量与该Hook的精确调用顺序、实战效果尚未验证，不宣称能量问题已实测修复。obtained/victory协议仅允许非战斗效果，未增加新效果。
- 验证：`dotnet run --project E:/sts2-editor-port/tools/PersistenceSmoke/PersistenceSmoke.csproj -c Release --nologo` 退出0，`15 PASS`；覆盖描述保留、更新持久化、备份、损坏/null/不合法文件拒绝覆盖、临时文件清理；这是共享文件层离线检查，不运行Godot或实际Journal同步。
- 验证：`dotnet run --project E:/sts2-editor-port/tools/AgentSmoke/AgentSmoke.csproj -c Release --nologo` 退出0，`RESULT 16 PASS; no game or model network requests executed.`。
- 验证：`dotnet build E:/sts2-editor-port/src-mobile/STS2EditorMobile/STS2EditorMobile.csproj -c Release --nologo -v quiet -clp:ErrorsOnly` 修复及遗物改动后退出0，23警告/0错误，1.66秒；包含既有DefinedEvent可空警告。未进行手机交互、游戏存档/战斗验证。

## [修复版重新打包] — 2026-11-06

producer: moyuugpt/gpt-6.1-sol。

- [更新ZIP](<E:/sts2-editor-port/releases/STS2EditorMobile-agent-fix1-20261106.zip>) 270795字节，SHA256 `45A7DD8A895F2930C111F3E64434F3EE0B0594F8BC3450F026993DDE9C44752E`。包含上一节已编译修复及更新说明，5个正斜线条目；归档内DLL的SHA256与当前Release一致，验证命令退出0。未启动游戏/部署手机。
- 打包后首次哈希验证因当前PowerShell运行时缺少 `System.Convert.ToHexString` 退出1；ZIP已完成且保留，改用BitConverter后读取同一ZIP验证通过，未重复生成。
## [建立远端仓库] — 2026-12-10

producer: trae-cn/deepseek-v4.1-flash-max。仅版本控制与文档，未改任何功能源码、未编译、未部署、未启动游戏。

- 首次纳入版本控制：项目根此前**没有 .git**（`git remote -v` 报 `fatal: not a git repository`）；唯一的 .git 是参考仓库克隆 `src/`（origin `https://ghproxy.net/https://github.com/ForeverVirus/STS2_Editor.git`，HEAD `d68812e Add graph trigger editing for relics and potions`），与本项目代码无关。
- 远端：`git@github.com:Leafyezi233/sts2-editor-mobile.git`（SSH，默认分支 main）。`git init -b main` → 首次提交 `43ef00c` → `git push -u origin main` 退出 0，远端 `* [new branch] main -> main`；GitHub API 复核 `pushed_at=2026-12-10T03:41:53Z`、commit `43ef00c`、`files=67`、顶层为 `.gitattributes/.gitignore/CHANGELOG.md/README.md/src-mobile/tools`。
- 新增 [.gitignore](<E:/sts2-editor-port/.gitignore>)：忽略 `/src/`（参考克隆）、`/src.zip`（62MB 残留）、`/apidump/`（游戏程序集符号转储）、`/releases/`、`/acceptance/`、`bin/`、`obj/`、`/tools/mono.cecil.0.11.6.nupkg`（与已解包的 `tools/Mono.Cecil.0.11.6/` 重复）、`*.log/*.tmp/*.bak`。
- 新增 [.gitattributes](<E:/sts2-editor-port/.gitattributes>)：`* text=auto eol=lf`，dll/pdb/zip/png 标 binary，消除 CRLF 警告。
- 新增 [README.md](<E:/sts2-editor-port/README.md>)：项目定位、三个子项目与工具目录说明、构建命令（`dotnet build src-mobile/STS2EditorMobile/STS2EditorMobile.csproj -c Release`，`-p:GameDir=` 覆盖）、桌面安装方式（**必须走 `steam://rungameid/2868840`**，直接拉 exe 会因 Steamworks 未初始化而跳过全部 mod）、状态指向 CHANGELOG、许可说明（本项目暂无许可；Mono.Cecil 为第三方 MIT）。
- 入库内容：67 个文件、约 1.75 MB，仅 `src-mobile/`（30 文件）与 `tools/`（33 文件）+ 三个文档；已确认不含密钥（`sk-…`/`api_key=`/`Bearer` 扫描无命中）。
- 未做：未打 tag、未建 release、未设置 LICENSE、未把 `releases/` 下的 ZIP 作为附件上传。


## [v0.2.0 — Phase 1 + Phase 2A/2B/2C 收口发布（Schema 4 → 6）] — 2026-12-28

Targets **Windows v0.114.0**（`.NET 9.0` / `GodotSharp 4.5.1` / `0Harmony` / `Mono.Cecil 0.11.6`）。本次收口已完成云端 Godot 4.5.1 Mono 移动端 UI 冒烟与本地 Windows `sts2.dll` 全量编译 + 离线冒烟门禁；**真游戏内战斗/进池/读档与安卓真机交互尚未实测**，不宣称已完成实机玩法验收。

### 新增与改动

- **Phase 1（Schema 4：移动端 UI + 卡牌增强 + 自定义 PNG）**：
  - 移动端 1.8× 缩放与触控排版适配，卡牌支持目标类型、条件判定、动态描述 `{eff_i:diff()}` 与内嵌 PNG 资源校验。
- **Phase 2A（Schema 5：随机事件 2.0 + 增强遗物 2.0）**：
  - 随机事件新增多权重结果分支（`EventOutcomeDefinition`，运行时直连 `Core.Random.Rng.NextInt`）、血量与遗物持有条件（`MinHp` / `MaxHpPercent` / `RequiredRelicId`）、DAG 可达性与免费选项校验、`EventExample.CreateRandom` 与 `EventExample.SummarizeFlow`。
  - 遗物新增 `Flash()`、原生计数条（`ShowCounter` / `DisplayAmount` / `InvokeDisplayAmountChanged()`）、`TriggerEveryNTurns`、`HealthPercentAtLeast`、`MaxTriggersPerCombat`、5 种战斗动作（`dexterity` / `damage_all` / `weak_all` / `vulnerable_all` / `poison_all`）、非战斗动作（`lose_hp` / `grant_card` / `grant_relic`）与 4 种一键预设。
- **Phase 2C（移动端编辑器效率工具）**：
  - 卡牌/遗物/事件/角色/药水全链路支持复制与带引用完整性校验的安全删除；新增 3 种卡牌一键预设、一键包体检（`validate_package_btn`）与 JSON 备份导出（`export_json_backup_btn`）。
- **Phase 2B（Schema 6：自定义药水 + 最大生命动作）**：
  - 新增 `DefinedPotion : PotionModel`、`PotionDefinition`、`PotionExample`（4 种预设）、`SharedPotionPool` Harmony 注入（`AllPotions` / `AllPotionIds`）、`PotionModel` 兜底资源（通过 `AccessTools.PropertyGetter` 反射访问 `PoisonPotion` 非 public 路径属性）与自定义 PNG 覆盖（`Image` / `LargeImage`）。
  - 动作引擎新增 `PotionCmd.TryToProcure`（`grant_potion`）、`CreatureCmd.GainMaxHp` / `LoseMaxHp`（`gain_max_hp` / `lose_max_hp`）以及单体目标 `damage` / `weak` / `vulnerable` / `poison`。
  - `PackageExporter` 导出独立 Mod DLL 时生成具体 `Sts2ContentRuntime.Potions.*` 子类；`STS2EditorMobile.json` 版本号升级至 `0.2.0`。

### 已验证证据

- 云端 Godot 4.5.1 Mono 无头 UI 验收：7/7 PASS（`phase2b_potions` @ 540px & 1080px、`phase2c_productivity`、`phase2_events_relics`、`phase1_mobile`、`seed`、`reopen`，0 warning / 0 error）。
- 本地 Windows `sts2.dll` v0.114.0 编译与离线冒烟（`VERIFY_REPORT_PHASE1_COMPLETE.md`、`VERIFY_REPORT_PHASE2.md`、`VERIFY_REPORT_PHASE2B.md`、`VERIFY_REPORT_PHASE2B_FIX.md`）：
  - `ContentRuntime` 编译 0 警告 0 错误，`STS2EditorMobile` 编译 0 错误（含既有旧文件 35 条 CS8632 可空注解警告），`ContentExport` 编译 0 错误。
  - `ExportSmoke (Schema 6)`、`DescriptionRoundtripSmoke`（17 PASS）、`DraftAuthoringSmoke`、`AgentSmoke`（16 PASS）、`EventAuthoringSmoke`、`CharacterAuthoringSmoke` 全部 EXIT 0。
