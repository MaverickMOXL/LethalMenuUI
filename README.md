<div align="center">

# LethalMenuUI

**把《致命公司》的菜单界面重新画一遍。**

主菜单 · ESC 面板 · 玩家卡片 · 设置页 · 主题系统 · 两套本地玩法模块

[![Version](https://img.shields.io/badge/version-0.0.1-blue.svg)](https://github.com/MaverickMOXL/LethalMenuUI/releases/latest)
[![BepInEx](https://img.shields.io/badge/BepInEx-5.x-orange.svg)](#安装)
[![Game](https://img.shields.io/badge/game-Lethal%20Company-green.svg)](#兼容性)
[![License](https://img.shields.io/badge/license-MIT-lightgrey.svg)](LICENSE)

<img src="docs/images/main-menu.png" width="860" alt="LethalMenuUI 主菜单实机截图">

</div>

---

## 这是什么

`LethalMenuUI` 是一个《致命公司》(Lethal Company) 的 BepInEx 界面模组。

游戏原版菜单在功能上没毛病，但布局松散、信息密度低，主机玩家和长期开荒的人用久了会觉得别扭。这个模组做的事情很单纯：**在运行时把菜单 UI 重建一遍**，给你排布更紧凑、可自定义、带主题的主菜单与各种面板，同时塞进两个纯本地的玩法小玩具。

它不改游戏数值、不改怪物行为、不动联机同步逻辑。

---

## 功能一览

### 界面重制

| 模块 | 做了什么 |
| --- | --- |
| **主菜单** | 按钮改为紧凑横排 / 纵向堆叠两种排布，支持按钮折叠、公告置顶、创角页居中过渡、页面淡入淡出 |
| **ESC 菜单** | 底部按钮成排布局，玩家列表可常显、可隐藏分隔线，离开确认行独立成排 |
| **玩家卡片** | 每位队员一张卡片：Steam 头像、麦克风图标、**可直接输入数值的音量框**、一键静音、滚动条 |
| **设置页** | Tab 顺序与标题可自定义，麦克风相关配置独立分区，字体缺失时自动兜底不崩 UI |
| **提示与确认弹窗** | 统一风格与间距，离开游戏二次确认的节点引用做了缓存，不再每帧 `Transform.Find` |
| **载入 / 按键指引** | 载入界面与操作提示语言跟随配置，排版对齐游戏内其他面板 |

### 主题系统

三套主题、两种生效模式，全部走同一份 `ThemeUi` 参数源（主菜单 / ESC / 设置页共享取色与尺寸）：

| 主题 | 说明 |
| --- | --- |
| `Vanilla` | 尽量贴近原版观感，只做排布优化 |
| `Classic` | 默认主题，经典暗色面板 + 描边 |
| `Minimal` | 极简：去掉多余框线，只留文字与必要分隔 |

| 模式 | 行为 |
| --- | --- |
| `RealTime` | 默认。改配置后清缓存并通知各面板标脏，**下一帧即时生效**，无需重启 |
| `Fixed` | 启动时锁定主题，运行期改配置只提示"重开游戏后生效" |

### 本地玩法模块（默认关闭）

| 模块 | 说明 | 详情 |
| --- | --- | --- |
| **Insomnia 失眠** | 常驻隐藏物体驱动的本地视觉效果，纯客户端表现，不影响他人 | [说明](0.0.1/src/README_Insomnia.md) |
| **Gamble 实验玩法** | `killbind` / `selfkick` 两个极低概率随机事故，整活向，默认总开关关闭 | [说明](0.0.1/src/README_Gamble.md) |

> 这两个是"自己玩给自己看"的性质，联机时对方看不到异常，也不会被带节奏。

---

## 安装

1. 装好 **BepInEx 5.x**（含 HarmonyX）—— 用 r2modman-plus、Thunderstore Mod Manager 或手动解压都行。
2. 从 [**Releases**](https://github.com/MaverickMOXL/LethalMenuUI/releases/latest) 下载 `LethalMenuUI.dll`，放进：

   ```
   BepInEx/plugins/LethalMenuUI/LethalMenuUI.dll
   ```

3. 启动游戏，配置文件会自动生成在 `BepInEx/config/LethalMenuUI.cfg`。

### 从旧版本升级

插件的配置文件名等于 GUID。如果你之前装过更早的命名版本，首次启动时会自动把旧配置迁移过来，**且不会覆盖你已存在的新配置**：

```
BepInEx/config/AITeamDM.ModeUI.cfg   →   BepInEx/config/LethalMenuUI.cfg
BepInEx/config/ModeUI.cfg            →   BepInEx/config/LethalMenuUI.cfg
```

迁移失败只会记一条 warning，不会阻断启动。

---

## 配置

配置文件：`BepInEx/config/LethalMenuUI.cfg`
（推荐用 [BepInEx.ConfigurationManager](https://github.com/BepInEx/BepInEx.ConfigurationManager) 在游戏内直接改，改完即时生效）

### `[Theme]`

| 键 | 默认 | 可选值 | 说明 |
| --- | --- | --- | --- |
| `Current` | `Classic` | `Vanilla` / `Classic` / `Minimal` | 主题 |
| `Mode` | `RealTime` | `RealTime` / `Fixed` | 生效方式 |

### `[General]`

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `Language` | `English` | 界面语言；装了软依赖 `BaconTranslations` 时可切中文 |

### `[Layout]` 主菜单

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `MainMenuButtons` | `true` | 启用主菜单重排 |
| `CenterLaunchOptions` | `true` | 创角 / 启动选项居中 |
| `LaunchModeHorizontal` | `true` | 启动模式横排 |
| `LaunchModeGap` | `40` | 启动模式间距 |
| `FoldExtraButtons` | `true` | 折叠次要按钮 |
| `StripArrowPrefix` | `true` | 去掉按钮文案前的箭头前缀 |
| `AnnouncementOnTop` | `true` | 公告置顶 |
| `BottomOffset` | `46` | 整体下边距 |
| `RowSpacing` | `34` | 行距 |
| `ButtonWidth` | `240` | 按钮宽 |
| `ButtonHeight` | `28` | 按钮高 |
| `ButtonFontSize` | `0` | 字号，`0` 表示跟随原版 |
| `PageFadeDuration` | `0.12` | 页面淡入秒数 |
| `PageFadeOutDuration` | `0.05` | 页面淡出秒数 |

### `[EscMenu]`

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `BottomRowButtons` | `true` | 底部按钮成排 |
| `BottomRowGap` / `BottomRowOffset` | `36` / `26` | 底部行间距 / 偏移 |
| `CompactRowLabels` | `true` | 紧凑标签 |
| `ConfirmRowButtons` | `true` | 离开确认行独立成排 |
| `ConfirmRowGap` | `40` | 确认行间距 |
| `HidePlayerListFrameLines` | `true` | 隐藏玩家列表分隔线 |
| `CrewListAlwaysVisible` | `false` | 玩家列表常显 |

### `[SettingsUI]`

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `EnableSettingUi` | `true` | 启用设置页重排 |
| `TabTitles` | 空 | 自定义 Tab 标题，逗号分隔；留空用原版 |
| `MicSectionTitle` | 空 | 麦克风分区标题；留空用原版 |

### `[ButtonText]`

主菜单按钮文案自定义：`Host` / `JoinACrew` / `StartLAN` / `Settings` / `Credits` / `Quit`。留空 = 用游戏原文。

### `[Debug]`

`DumpUiTree`、`CommandFileHook`、`PerfLog`、`PerfInterval`、`ProbeAutoMenu`、`AutoShowNewsEvery5Seconds` 等诊断开关，**日常使用请保持默认关闭**。对 UI 层级有疑问时才开 `DumpUiTree`，它会把节点树导出到 BepInEx 日志。

---

## 兼容性

| 项目 | 情况 |
| --- | --- |
| 游戏 | Lethal Company（Steam 版） |
| 框架 | BepInEx 5.x + HarmonyX |
| 软依赖 | [`BaconTranslations`](https://thunderstore.io/c/lethal-company/p/Bacon/Translations/)（可选，装了才能切中文界面） |
| 联机 | UI 全客户端表现，不改同步逻辑；两个玩法模块也只在本地生效 |
| 冲突 | 其他改动主菜单 / ESC / 玩家列表布局的 UI 模组可能互相覆盖，建议只留一个 |

---

## 从源码构建

环境：.NET SDK 8+、能正常打开的《致命公司》安装目录、一个 r2modman-plus 配置文件（提供 BepInEx 与 Harmony 引用）。

```bash
git clone https://github.com/MaverickMOXL/LethalMenuUI.git
cd LethalMenuUI/0.0.1/src
dotnet build LethalMenuUI.csproj -c Release
```

输出：`0.0.1/src/bin/Release/LethalMenuUI.dll`

### 告诉编译器你的路径

仓库里不带任何本机绝对路径。三种方式任选其一：

**A. 本地 props 文件（推荐）** —— 在 `0.0.1/src/` 下新建 `Directory.Build.props`，此文件已被 `.gitignore` 排除：

```xml
<Project>
  <PropertyGroup>
    <GameManaged>C:\Program Files (x86)\Steam\steamapps\common\Lethal Company\Lethal Company_Data\Managed</GameManaged>
    <ProfileRoot>C:\Users\<you>\AppData\Roaming\r2modmanPlus-local\LethalCompany\profiles\Default</ProfileRoot>
  </PropertyGroup>
</Project>
```

**B. 命令行覆盖**

```bash
dotnet build LethalMenuUI.csproj -c Release ^
  -p:GameManaged="C:\...\Lethal Company_Data\Managed" ^
  -p:ProfileRoot="C:\...\r2modmanPlus-local\LethalCompany\profiles\Default"
```

**C. 改 csproj 里的默认值** —— 只有你把游戏装在非常规位置时才需要。

`ProfileRoot` 指向的配置文件夹里必须有 `BepInEx/core/BepInEx.dll` 与 `BepInEx/core/0Harmony.dll`。

---

## 项目结构

```
LethalMenuUI/
├─ README.md
├─ LICENSE
└─ 0.0.1/
   └─ src/
      ├─ LethalMenuUI.csproj
      ├─ LethalMenuUIPlugin.cs     插件入口：GUID、配置绑定、旧配置迁移、Harmony 初始化
      ├─ LethalMenuUIRunner.cs     常驻协程：面板巡检、幂等刷新
      ├─ ThemeUi.cs                主题参数唯一来源（主题枚举 + 尺寸取色）
      ├─ MenuUi.cs                 主菜单重排
      ├─ EscUi.cs                  ESC 面板
      ├─ PlayerCardUi.cs           玩家卡片（头像 / 音量 / 静音）
      ├─ SettingsUi.cs             设置页重排
      ├─ SettingsPatches.cs        设置页相关补丁
      ├─ NoticeUi.cs               提示弹窗
      ├─ LeaveConfirmUi.cs         离开游戏二次确认（节点引用缓存）
      ├─ LoadingUi.cs              载入界面
      ├─ ControlTipsUi.cs          按键指引
      ├─ NewsForce.cs              公告强制显示
      ├─ FontGuard.cs              字体兜底，缺字体不崩 UI
      ├─ ConfigLocale.cs           配置项本地化
      ├─ SteamAvatar.cs            Steam 头像拉取与缓存
      ├─ VoiceVolumePatch.cs       麦克风音量补丁
      ├─ InsomniaEffect.cs         失眠玩法主逻辑
      ├─ InsomniaPatches.cs        失眠玩法补丁
      ├─ Gamble.cs                 killbind / selfkick 实验玩法
      ├─ PerfProbe.cs              性能探针（分区计时）
      ├─ UiDump.cs                 UI 层级导出（诊断）
      ├─ UiOverlap.cs              节点重叠检测（诊断）
      └─ Patches.cs                通用 Harmony 补丁
```

三份内部设计文档也在 `0.0.1/src/` 下：[失眠模块](0.0.1/src/README_Insomnia.md) · [实验玩法](0.0.1/src/README_Gamble.md) · [UI 主题与性能审查](0.0.1/src/REVIEW_UI_Theme_Perf.md)

---

## 已知限制

- 主题 `Fixed` 模式下改配置必须重开游戏，这是设计而非 bug。
- 玩法模块全部默认关闭，需要自己在配置里开总开关，且**建议只在单人局或征得房主同意的房间里用**。
- UI 重排依赖对游戏现有节点的运行时定位，游戏大版本更新后可能失效，需要跟进适配。

---

## 免责声明

本项目为个人学习与自用性质的界面改造，与 Zeekerss 官方无任何关联。请自行承担使用风险；在联机房间使用任何模组前，先确认房主与队友的接受度。

## License

[MIT](LICENSE)
