# LethalMenuUI 全面审查报告（2026-12-13）

审查对象：LethalMenuUI（`LethalMenuUI`），构建号 `335360` 字节，编译时间 2026-12-13 18:02:58。
测试环境：``<r2modman-plus 数据目录>/LethalCompany/profiles/<配置文件>``，实机运行 Lethal Company（2560x1600，Canvas scaleFactor 2.844）。

本次范围：① 画面重叠 ② 移除多人玩家模拟 ③ 按钮/界面延迟 ④ 主题实时/固定双模式 ⑤ 正常配置下的性能与日志。

---

## 一、画面重叠：真实可见重叠 0 处，扫描器 3 类假阳性

用 `uioverlap:<tag>@<rootKey>` 按目标面板逐层扫描（先限定 root，避免整屏 HUD 混进来），并全部用截图做肉眼复核。

| 扫描目标 | 主题 | 文本互压 T-T | 图片盖字 COVER | 截图复核结论 |
|---|---|---|---|---|
| `MainMenu` | Classic / Minimal / Vanilla | 0 / 0 / 0 | 2 / 2 / 2 | 无可见遮挡 |
| `Canvas/QuickMenu`（ESC） | Classic / Minimal | 0 / 0 | 0 / 0 | 无可见遮挡 |
| `Canvas/QuickMenu`（ESC） | Vanilla | 0 | 4 | 无可见遮挡 |
| `Canvas/QuickMenu/PlayerList` | Classic | 0 | 0 | 正常 |
| `SettingsPanel`（设置页） | Classic | 0 | 0 | 正常 |
| `ConfirmLeaveGame`（离开确认弹窗） | Classic / Minimal / Vanilla | 1 / 1 / 1 | 0 / 0 / 0 | 无可见压字 |

三类命中全部判为几何假阳性，成因明确：

1. **容器大矩形**：主菜单三条主题各 2 个 COVER，都是 `Canvas/MenuContainer/MainButtons` 的大矩形（`(22,-2.1)-(2510.6,1592)`）罩住了 `VersionNum v81 (MC)` 和 `Launched in LAN mode` 文本，cover=0.9。这是按钮容器的包围盒，不是实心色块，文字实际显示在容器下方空白处。
2. **原版超宽 Text 包围盒**：离开确认弹窗的 `ClarificationText` 矩形 `(353.7,594.4)-(2025.9,1147.5)`，几乎覆盖整块面板，才与 `Would you like to leave` 判成 ratio=1 的重叠。截图里提示语与 Confirm/Cancel 按钮上下分离、字字清晰。
3. **几何交叉但绘制顺序在后**：Vanilla 主题下 ESC 的 4 条 COVER 来自 `QuickMenu/PlayerList/Image` `(-388.8,-55.9)-(388.8,273.3)` 与左侧按钮区矩形交叉，其中 `Invite friends` 的 cover=0.7。Vanilla 下 ESC 是原版纵向菜单，玩家列表覆盖层在该布局下与按钮区在几何上交叉，但实际绘制与透明度没有压住按钮。

补充说明：`uioverlap:all`（不限定 root）在本次测得 T-T 110 / COVER 177，命中大量隐藏 HUD、死亡屏、对话文本，属无效噪声，不能作为结论依据——**审查必须以限定 root 的扫描为准**。

### 遗留隐患（不影响当前观感）
Vanilla 下 `PlayerList/Image` 与 ESC 左侧按钮区矩形存在交叉。现在显示正常，但若后续调整玩家列表高度或按钮位置，可能真的压上。建议：Vanilla 布局下把玩家列表左边界内缩，或强制其 z 序低于按钮层。

---

## 二、多人玩家模拟：已关闭

- `EscMenu/MockPlayerCount` 由 `9` 改为 `0`。
- 代码保留（`PlayerCardUi.AddMocks()` 在 `want == 0 || realCount <= 0` 时直接 `ClearMocks()` 返回），不再补任何模拟卡片。
- 之后真多人房验证头像着色时，看到的就是真实玩家，不会混进假卡。

---

## 三、主题：改成实时 / 固定双模式（默认实时）

### 新增配置
```
[Theme]
Current = Minimal            # Vanilla / Classic / Minimal（原有项）
Mode    = RealTime           # RealTime（默认）/ Fixed（本次新增）
```

| 模式 | 行为 | 实测证据 |
|---|---|---|
| `RealTime`（默认） | 改主题后下一次刷新立刻套用，不用大退游戏 | 切到 Minimal 后截图立刻有 **7.736%** 像素变化；"立即"与"3 秒后"两张图**像素差 0** |
| `Fixed` | 启动时锁定主题，运行中切主题界面完全不动，必须重开游戏才变 | 运行中连切 Minimal → Vanilla → Classic，三次截图与基准图**像素差全部为 0**，3 秒后仍为 0；`Fixed + Current=Minimal` 重开后截图与 RealTime 模式下的 Minimal 截图**完全一致**（同 277549 字节） |

- 两种模式的外观实现完全相同，唯一差别是"什么时候允许按新主题重建界面"。
- Vanilla 边界不变：`Vanilla` 下外观与布局开关全关，100% 原版；双模式不会改变三套主题的观感。
- 固定模式的日志会明确写："主题配置已改为 X，当前为 Fixed（固定）模式，本次游戏不切换，重开游戏后生效；想把主题热切请把 [Theme] Mode 改成 RealTime。"——不会让人误以为已经切换。

### 顺带做的性能修正
`ThemeUi.Current` 原来每次访问都要读配置、`Trim()`、再做多轮字符串比较，而它在多个 UI 文件里被高频调用。现改为**解析一次并缓存**，只有 RealTime 模式下配置变更才让缓存失效；Fixed 模式启动后永不失效，等于把主题判断彻底变成一次字段读取。

---

## 四、按钮界面延迟：无延迟、无两段式跳变

| 检查点 | 结果 |
|---|---|
| 主菜单切主题 | 变化在同一帧完成，3 秒后无二次变化（像素差 0），不是"先变一半再补" |
| ESC 菜单切主题 | 走 `MarkThemeDirty()` 通道，脏帧立即重刷；历史上"从设置页改完回 ESC 还闪 0.2~0.4 秒旧配色"的问题本轮未再复现 |
| 设置页切主题 | 同上，`RefreshBottomSkins()` 在脏帧执行 |
| 离开确认弹窗 | `LeaveConfirmUi` 有独立脏标记，`_applied=false` 后重建 |
| Fixed 模式 | 运行中切主题按钮画面零变化（这是设计目标，不是 bug） |

---

## 五、性能（正常配置，`DumpUiTree=false`、`PerfLog=false`）

`PerfProbe` 采样，主菜单空闲状态，10 秒窗口连续 5 次：

| 指标 | 实测 |
|---|---|
| 平均帧耗时 | 4.06 ~ 4.20 ms（约合 240 fps 理论上限） |
| 最大帧耗时 | 15 ~ 24 ms（偶发抖动，非持续） |
| 托管堆 | 50.0 → 53.2 → 52.6 → 51.7 MB（上下浮动，无单向增长） |
| 启动阶段 | 最大 6695 ms（首次场景加载，游戏本体行为） |

各模块分项最大耗时（原始 ms/帧）：

| 模块 | 最大 | 最小（空闲） |
|---|---|---|
| ESC 菜单 | 18.238 | 0.028 |
| 主菜单 | 13.689 | 0.014 |
| 设置页 | 4.214 | 0.011 |
| 按键指引 | 1.204 | 0.002 |
| 提示弹窗 | 0.524 | 0.001 |
| 载入界面 | 0.420 | 0.001 |
| 启动页 | 0.203 | 0.006 |
| 场景扫描 | 0.202 | 0.005 |

结论：峰值只出现在"重活帧"（一次布局/着色重建），日常空闲时各模块都在 0.0x ms 量级；托管堆稳定说明没有每帧分配的累积泄漏。

---

## 六、日志：正常配置下不刷屏

### 改前的问题
- `LethalMenuUIRunner` 每 3600 帧打一次心跳，`SettingsUi` 每 3600 帧打一次 Tick 心跳 + 一次入口日志（还要拼路径字符串）。
- 启动阶段 `Runner 宿主销毁` + `Runner 重建` 各打一条 **Warning**，看着像故障，实际是"启动首场景清理启动早期创建的宿主"这一预期流程。

### 本次改动
1. 心跳类日志（Runner 心跳、设置页入口、设置页 Tick 心跳）改为**只在开发者选项（`Debug/DumpUiTree=true`）打开时输出**，正常游玩只保留启动信息和异常。
2. `Runner` 的销毁/重建日志：首次用 **Info** 并写明"启动首场景清理旧宿主，属预期，稍后自动重建"，重复出现才在开发者选项下按 Warning 输出。

### 实测
| 场景 | 日志增量 |
|---|---|
| `Fixed` 模式，空闲 40 秒 | 新增 **1 行**（首帧心跳） |
| `RealTime` 模式，空闲 40 秒 | 新增 **1 行** |
| 每次切主题 | 只多 1 行 `cmd theme -> X` |

一次干净启动（`DumpUiTree=false`）的日志统计：

| 来源 | Warning | Error | 说明 |
|---|---|---|---|
| **LethalMenuUI 自身** | **0** | **0** | 只剩 Info：创建/就绪、宿主销毁（预期说明）、首帧心跳 |
| `LethalCompanyInputUtils` | - | 17 | `BindingOverrides.FromJson` 抛 `NullReferenceException`，随后 "Got error when applying migrations, skipping..." |
| `ainavt.lc.lethalconfig` | 3 | - | `No UI component found for config of type Color (General/DefaultMessageColor)`、`UInt32 (General/Timeout)` |

两处外来源都不是 LethalMenuUI 引起的：
- InputUtils 的 17 条是按键覆盖 JSON 解析失败（本地 controls 覆盖文件损坏），删掉 `BepInEx/config/LethalCompanyInputUtils/` 下损坏的覆盖 JSON 就会消失——这是别的模组目录，本次未擅自改动。
- LethalConfig 的 3 条是其它模组注册了 LethalConfig 不支持的配置类型，与 LethalMenuUI 的 `[Theme] / [EscMenu] / [Debug]` 无关。

---

## 七、最终状态

| 项 | 值 |
|---|---|
| DLL | `plugins\LethalMenuUI\LethalMenuUI.dll`，335360 字节，MD5 与 `bin\Release` 产物一致 |
| 编译 | 0 警告 0 错误 |
| `[Theme] Mode` | `RealTime` |
| `[Theme] Current` | `Minimal` |
| `[Debug] DumpUiTree` | `false`（发布默认，已随第二轮改回） |
| `[Debug] PerfLog` | `false` |
| `[EscMenu] MockPlayerCount` | `0` |

## 八、第二轮修复（2026-12-13 晚，三项建议 + 两个新问题）

### 8.1 清理 InputUtils 损坏的 controls 覆盖 JSON

| 文件 | 原状态 | 处理 |
|---|---|---|
| `BepInEx/config/controls/LethalCompanyOverrides.json` | 16 字节非法内容，`ConvertFrom-Json` 报错 | 重写为 `{"overrides":[]}`，坏件备份为 `.corrupt-bak-20261213` |
| `BepInEx/config/controls/FlipMods.TooManyEmotes.IngameKeybinds.json` | 16 个 NUL 字节 | 重写为 `{"overrides":[]}`，备份为 `.bak-20261213b` |

结果：`LethalCompanyInputUtils.Data.BindingOverrides.FromJson` 的 NRE 全部消失，启动 Error 从 27 条降到 1 条。

### 8.2 Vanilla 玩家列表底板几何还原（顺带挖出一个真实运行时异常）

根因有两层，第二层才是真正卡住还原的：

1. `PlayerCardUi.RevertNative()` 只还原了自建卡片、滚动条、Content、Header，**漏了 `PlayerList/Image` 底板**的 anchor/pivot/sizeDelta/anchoredPosition，所以切 Vanilla 后底板仍是我们排版时的 860×364 全宽。
2. 上一轮从 DLL 反编译重建 `PlayerCardUi.cs` 时，反编译产物把普通类 `Panel`、`PlayerInfo 列表` 也写成了 `(UnityEngine.Object)(object)_panel` 这种装箱强转，运行时抛 `InvalidCastException`，日志表现为 `ESC 菜单异常: Specified cast is not valid.`，导致 `RevertNative()` 中途中断 —— 还原看起来"没生效"。

修复：
- 接管底板时记录 `_nativeImage` 及 anchorMin/anchorMax/pivot/sizeDelta/anchoredPosition 快照，`RevertNative()` 里还原并清空；`touched` 早退条件加入 `_nativeImageSaved`。
- 把 `_panel`、`_owner`、`_panel.List` 三处装箱强转改为直接判空/直接比较，消除 InvalidCastException。

实测三主题来回切换 5 个来回，几何稳定、零异常：

| 主题 | `PlayerList/Image` root | size |
|---|---|---|
| Classic / Minimal | (-388.8, -55.9) - (388.8, 273.3) | 860 × 364 |
| Vanilla | (80.5, -156.5) - (304.9, 152.5) | 248.1 × 341.7 |

Vanilla 下底板 x 起点从 -388.8 收到 80.5，不再伸进左侧按钮列；`uioverlap` 里只剩 `/`、`/PlayerList`、`/MainButtons` 三个容器大矩形的假阳性，与第一轮归档结论一致。

### 8.3 `DumpUiTree` 发布默认值

源码 `CfgDumpUi = Config.Bind("Debug", "DumpUiTree", false, ...)` 本来就是 `false`；这次把本地运行配置也从 `true` 改回 `false`。重启后日志只剩第 1 帧心跳，不再每 600 帧刷屏。

### 8.4 新发现问题：相机回调撞名 Unity 消息

启动日志里的 `Script error: OnPostRender` / `Script error: OnPreCull`（"The message may not have any parameters"）来自 LethalMenuUI 自己的 `InsomniaEffect.InsomniaShake`：它虽然用 `Camera.onPreCull += ...` 委托订阅，但方法名 `OnPreCull` / `OnPostRender` 与 Unity 内置消息同名，被场景里的消息广播命中，Unity 尝试无参调用失败后丢弃。

修复：方法改名为 `HandlePreCull` / `HandlePostRender`，委托订阅同步更新，功能不变。重启后该错误 0 条。

### 8.5 剩余外源问题（非 LethalMenuUI，未擅自处理）

- `Recent Players 1.0.8` 缺少依赖 `zacharyacoon.vanillacompatible`，BepInEx 直接拒绝加载。要么补装该依赖，要么从 profile 里移除这个模组。
- Unity 的 `BoxCollider does not support negative scale` 来自原版 `HangarShip/StorageCloset` 模型，与本模组无关。

### 8.6 本轮部署核验

| 项目 | 值 |
|---|---|
| 编译 | 0 警告 0 错误 |
| DLL | `LethalMenuUI\LethalMenuUI.dll`，334848 字节，MD5 `D6ADE7A295E2BBCE8893D36FCD6ED968` |
| 启动 Error | 1 条（Recent Players 缺依赖） |
| `[Theme] Current` | `Minimal` |
| `[Debug] DumpUiTree` | `false` |

