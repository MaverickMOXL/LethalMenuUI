# LethalMenuUI

**把《致命公司》的菜单界面重新画一遍。**

主菜单 · ESC 面板 · 玩家卡片 · 设置页 · 主题令牌系统 · 动效层 · 两套本地玩法模块

[![Version](https://img.shields.io/badge/version-0.0.2-blue.svg)](https://github.com/MaverickMOXL/LethalMenuUI/releases/latest)
[![BepInEx](https://img.shields.io/badge/BepInEx-5.x-orange.svg)](https://github.com/BepInEx/BepInEx)
[![Game](https://img.shields.io/badge/game-Lethal%20Company-green.svg)](https://thunderstore.io/c/lethal-company/)
[![License](https://img.shields.io/badge/license-MIT-lightgrey.svg)](LICENSE)

![主菜单](docs/images/main-menu.png)

---

> ## ⚠️ 维护状态：已停止更新
>
> 本模组自 **0.0.2** 起不再继续开发，仓库保留只读供查阅与自行编译。
> 游戏本体大版本更新后，界面节点一旦变动，本模组可能失效，**不会再出兼容修复**。
> 想要继续用的思路写在了 [停止更新说明](#停止更新说明) 一节。

---

## 这是什么

LethalMenuUI 不新增玩法、不改联机逻辑，只做一件事：把游戏原本那套菜单界面按现代桌面端的观感重画一遍。

原版界面是"功能能用、层级不清"。这个模组把主菜单、ESC 面板、玩家卡片、设置页、各类弹窗统一到一套**语义化令牌**上：颜色、圆角、表面层级、动效曲线全部从同一个源头取，改一处即全界面生效。

外观层与布局层是**两套独立开关**。你可以只要布局紧凑、颜色保持原版；也可以布局不动、只换配色。两件事互不干扰。

---

## 功能一览

### 界面重制

- **主菜单**：按钮紧凑横排或纵向，支持折叠次要按钮、公告置顶、创角页居中过渡、页面淡入淡出。0.0.2 起与克隆按钮统一主题，不再出现两套底色。
- **ESC 菜单**：底部按钮成排，玩家列表可常显或隐藏，离开确认行独立成排。
- **玩家卡片**：圆角暗色卡片，含 Steam 头像、麦克风图标、可直接输入数值的音量框、一键静音、滚动条。
- **设置页**：Tab 顺序与标题可自定义，麦克风配置独立分区，字体缺失自动兜底。
- **弹窗**：提示弹窗、离开确认弹窗统一为圆角暗色面板；离开确认改用节点引用缓存，不再每帧 `Transform.Find`。
- **载入提示 / 按键指引**：两套主题统一提示条，按键指引提亮为暖白并对齐面板。

![设置页](docs/images/settings-audio.png)

### 主题系统

三套主题是同一套「外观槽位」的三种填法：

| 主题 | 外观 | 适合谁 |
| --- | --- | --- |
| `Vanilla` | 外观与布局 **100% 原版**，本模组一行外观都不写 | 只要布局重排、不想动配色的人 |
| `Classic` | miuix 语汇：暖中性暗色表面分层 + 橙色强调点缀 + 中性描边阶梯 + 暖白文字层级 | 默认推荐 |
| `Minimal` | 纯黑底、裸橙红大字、无底色块、无边框，选中项下方一条同色粗横线 | 喜欢极简的人 |

0.0.2 的 `Classic` 具体做了什么：

- **五级表面分层** `Lowest → Low → Container → High → Highest`，越靠近用户的层越亮，弹窗、卡片、输入框之间有了明确的明度关系，不再"一坨一样的黑"。
- **分级圆角** `Xs=4 / Sm=6 / Md=8 / Lg=12 / Xl=18`，按组件层级选用，不整屏一个 6px。
- **语义化颜色令牌**：`primary` / `onPrimary` / `primaryContainer` / `surface` / `surfaceContainer` / `outline` / `dividerLine` / `errorContainer` 等角色，所有面板只允许从 `ThemeUi.Tokens` 取色。

![ESC 菜单](docs/images/esc-menu.png)

生效模式两种：

- `RealTime`：改配置清缓存后下一帧生效，调色时不用反复重开游戏。
- `Fixed`：启动时锁定，运行期改配置只提示"重开游戏后生效"。

### 动效层

`UiMotion.cs` 是一个不依赖第三方补间库、也不往场景里塞组件的轻量动效层，只做两件事：按时长把进度 0→1 推给回调；用 `StateTransition` 把颜色、透明度、缩放、位置平滑推过去。

曲线语汇与 Material 3 / miuix 对齐：

| 曲线 | 用途 |
| --- | --- |
| `Standard` | 常规状态切换 |
| `StandardDecelerate` | 出现 |
| `StandardAccelerate` | 消失 |
| `Emphasized` 系列 | 需要被注意到的进场 |
| `Spring` | 弹性回落 |

时长收敛成 `Short1-4` / `Medium1-4` / `Long1-4` 固定档位，同类交互在全模组内节奏一致。全部使用 `unscaledDeltaTime`，游戏暂停或慢动作时 UI 照样顺滑；动画只写外观不写交互，中途被打断不会留下点不动的控件。

### 本地玩法模块（默认关闭）

- **Insomnia 失眠**：常驻隐藏物体驱动的本地视觉效果，纯客户端表现，不影响他人。
- **Gamble 实验玩法**：`killbind` / `selfkick` 随机事故，总开关默认关闭。

两个模块都只在本地生效，**不会同步给其他玩家**。建议只在单人局，或征得房主同意的房间里打开。

![载入提示](docs/images/loading-preview.png)

---

## 安装

### 方式一：r2modman / Thunderstore Mod Manager

在 Lethal Company 社区里搜索 `LethalMenuUI`，一键安装即可，前置会自动带上。

### 方式二：手动安装

1. 安装 **BepInEx 5.x**（含 HarmonyX）。用 r2modman 的话选 `BepInEx-BepInExPack` 就够；手动装就解压到游戏根目录。
2. 把 `LethalMenuUI.dll` 放到 `BepInEx/plugins/LethalMenuUI/LethalMenuUI.dll`。
3. 启动游戏，配置文件自动生成在 `BepInEx/config/LethalMenuUI.cfg`。

> 前置只需要 BepInEx 5.x。没有硬性依赖其他模组。

### 从旧版本升级

配置文件名等于 GUID，所以改名会导致配置"丢失"。本模组已内置迁移，首次启动时按顺序查找：

```
BepInEx/config/AITeamDM.ModeUI.cfg  ─┐
BepInEx/config/ModeUI.cfg           ─┼─→ LethalMenuUI.cfg
```

迁移失败只在日志里记一条警告，不影响启动。想自己搬就把旧文件重命名成 `LethalMenuUI.cfg`。

---

## 配置

配置文件：`BepInEx/config/LethalMenuUI.cfg`

推荐装 **BepInEx.ConfigurationManager**（`F1` 呼出），在游戏里直接改，`RealTime` 模式下改完即时生效。

### `[Theme]`

| 项 | 默认 | 说明 |
| --- | --- | --- |
| `Current` | `Classic` | `Classic` / `Vanilla` / `Minimal` |
| `Mode` | `RealTime` | `RealTime` 即时生效 / `Fixed` 启动锁定 |

### `[General]`

| 项 | 默认 | 说明 |
| --- | --- | --- |
| `Language` | `English` | 装 `BaconTranslations` 后可切中文 |

### `[Layout]` 主菜单

| 项 | 默认 | 说明 |
| --- | --- | --- |
| `MainMenuButtons` | `true` | 主菜单按钮重排总开关 |
| `CenterLaunchOptions` | `true` | 创角页居中过渡 |
| `LaunchModeHorizontal` | `true` | 按钮横排（关掉为纵向） |
| `LaunchModeGap` | `40` | 横排按钮间距 |
| `FoldExtraButtons` | `true` | 折叠次要按钮 |
| `StripArrowPrefix` | `true` | 去掉按钮文案前缀箭头 |
| `AnnouncementOnTop` | `true` | 公告置顶 |
| `BottomOffset` | `46` | 底部整体偏移 |
| `RowSpacing` | `34` | 行间距 |
| `ButtonWidth` | `240` | 按钮宽 |
| `ButtonHeight` | `28` | 按钮高 |
| `ButtonFontSize` | `0` | 字号，`0` 表示跟随原版 |
| `PageFadeDuration` | `0.12` | 页面淡入时长 |
| `PageFadeOutDuration` | `0.05` | 页面淡出时长 |

### `[EscMenu]`

| 项 | 默认 | 说明 |
| --- | --- | --- |
| `BottomRowButtons` | `true` | 底部按钮成排 |
| `BottomRowGap` | `36` | 底部按钮间距 |
| `BottomRowOffset` | `26` | 底部按钮偏移 |
| `CompactRowLabels` | `true` | 紧凑行标签 |
| `ConfirmRowButtons` | `true` | 离开确认行成排 |
| `ConfirmRowGap` | `40` | 离开确认行间距 |
| `HidePlayerListFrameLines` | `true` | 隐藏玩家列表框线 |
| `CrewListAlwaysVisible` | `false` | 船员列表常显 |

### `[SettingsUI]`

| 项 | 默认 | 说明 |
| --- | --- | --- |
| `EnableSettingUi` | `true` | 设置页重做总开关 |
| `TabTitles` | 空 | 自定义 Tab 标题，逗号分隔 |
| `MicSectionTitle` | 空 | 麦克风分区标题 |

### `[ButtonText]`

主菜单按钮文案可自定义：`Host` / `JoinACrew` / `StartLAN` / `Settings` / `Credits` / `Quit`。

### `[Debug]`

诊断开关，日常不用动：`DumpUiTree`、`CommandFileHook`、`PerfLog`、`PerfInterval`、`ProbeAutoMenu`、`AutoShowNewsEvery5Seconds`。

---

## 兼容性

| 项目 | 说明 |
| --- | --- |
| 游戏 | Lethal Company（Steam 版） |
| 框架 | BepInEx 5.x + HarmonyX |
| 软依赖 | `Bacon-BaconTranslations`（可选，装了才能切中文） |
| 联机 | UI 全客户端，不改同步逻辑，别人看不到你的界面改动 |
| 冲突 | 同样改主菜单 / ESC / 玩家列表布局的 UI 模组可能互相覆盖，建议只留一个 |

---

## 从源码构建

环境要求：.NET SDK 8 或更高、已安装的致命公司目录、r2modman-plus 配置（用于自动部署时）。

```bash
git clone https://github.com/MaverickMOXL/LethalMenuUI.git
cd LethalMenuUI/0.0.2/src
dotnet build LethalMenuUI.csproj -c Release
```

产物在 `0.0.2/src/bin/Release/LethalMenuUI.dll`（1.x 的 SDK 会省略 TFV 目录，因为 csproj 里 `AppendTargetFrameworkToOutputPath` 设为 `false`）。

游戏本体与 BepInEx 的引用路径由 `0.0.2/src/Directory.Build.props` 提供，该文件被 `.gitignore` 排除，不进版本库。首次构建时自行新建一份：

```xml
<Project>
  <PropertyGroup>
    <GameManaged>你的游戏路径\Lethal Company_Data\Managed</GameManaged>
    <ProfileRoot>你的 r2modman profile 路径</ProfileRoot>
  </PropertyGroup>
</Project>
```

也可以不改文件，直接在命令行传：

```bash
dotnet build LethalMenuUI.csproj -c Release /p:GameManaged="D:\Steam\steamapps\common\Lethal Company\Lethal Company_Data\Managed" /p:ProfileRoot="D:\...\profiles\你的profile"
```

改版本号只需要改 `LethalMenuUI.csproj` 里的 `<Version>`，`manifest.json` 同步即可。

---

## 项目结构

当前版本的源码在 `0.0.2/src`，版本号由 csproj 的 `<Version>` 控制。更早的 0.0.1 源码不再放在主分支，需要的话从 tag `v0.0.1` 取：

```bash
git checkout v0.0.1 -- 0.0.1
```

```
LethalMenuUI/
├─ icon.png                 # Thunderstore 图标 256×256
├─ manifest.json            # Thunderstore 包清单
├─ CHANGELOG.md             # 版本改动
├─ README.md
├─ LICENSE
├─ .gitignore               # 排除 bin/obj、*.dll、*.zip、Directory.Build.props
├─ docs/
│  └─ images/               # README 截图
└─ 0.0.2/
   └─ src/
      ├─ LethalMenuUI.csproj
      ├─ LethalMenuUIPlugin.cs      # 入口，读配置
      ├─ LethalMenuUIRunner.cs      # 每帧驱动，Tick 动效
      ├─ ThemeUi.cs                 # 主题令牌（颜色角色 / 圆角档位 / 表面层级）
      ├─ UiMotion.cs                # 动效层（曲线族 / 时长分档 / StateTransition）
      ├─ MenuUi.cs                  # 主菜单
      ├─ EscUi.cs                   # ESC 面板
      ├─ PlayerCardUi.cs            # 玩家卡片
      ├─ SettingsUi.cs              # 设置页
      ├─ SettingsPatches.cs         # 设置页补丁
      ├─ NoticeUi.cs                # 提示弹窗
      ├─ LeaveConfirmUi.cs          # 离开确认
      ├─ LoadingUi.cs               # 载入提示
      ├─ ControlTipsUi.cs           # 按键指引
      ├─ NewsForce.cs               # 公告置顶
      ├─ FontGuard.cs               # 字体兜底
      ├─ ConfigLocale.cs            # 配置本地化
      ├─ SteamAvatar.cs             # Steam 头像
      ├─ VoiceVolumePatch.cs        # 音量
      ├─ InsomniaEffect.cs / InsomniaPatches.cs
      ├─ Gamble.cs
      ├─ PerfProbe.cs               # 性能探针
      ├─ UiDump.cs                  # UI 树导出
      ├─ UiOverlap.cs               # 重叠检测
      └─ Patches.cs
```

内部设计文档：`0.0.2/src/README_Insomnia.md`、`0.0.2/src/README_Gamble.md`、`0.0.2/src/REVIEW_UI_Theme_Perf.md`、`0.0.2/src/REVIEW_UI_Theme_Perf_0.0.2.md`。

---

## 依赖与引用

### 运行时依赖

| 组件 | 用途 | 项目地址 |
| --- | --- | --- |
| BepInEx 5.x | 插件加载、配置、日志 | https://github.com/BepInEx/BepInEx |
| HarmonyX | 运行期方法补丁（随 BepInEx 提供） | https://github.com/BepInEx/HarmonyX |
| Unity UI / IMGUI | 界面本体 | https://unity.com/ |

Thunderstore 依赖串：`BepInEx-BepInExPack-5.4.2100`。

> 注：早期社区里常见的 `BepInEx-BepInExPack_LethalCompany` 已不在 Thunderstore 上（返回 404），现行包名就是 `BepInEx-BepInExPack`，这里按现行写法填。

### 可选依赖

| 组件 | 用途 | 说明 |
| --- | --- | --- |
| `BepInEx-BepInEx.ConfigurationManager` | 游戏内改配置 | https://github.com/BepInEx/BepInEx.ConfigurationManager |
| `Bacon-BaconTranslations` | 中文翻译 | 在 r2modman 里搜包名；没装则 `[General] Language` 只能英文 |

### 设计与参考

| 来源 | 用在哪 |
| --- | --- |
| Material Design 3（https://m3.material.io/） | 动效曲线语汇（standard / emphasized / decelerate / accelerate）、时长分档 |
| miuix 设计语言 | `Classic` 主题的表面分层、描边阶梯、强调色点缀思路 |
| Lethal Company 原版 UI | `Vanilla` 主题的还原基线，节点定位依据 |

### 相关链接

| 项目 | 地址 |
| --- | --- |
| 源码仓库 | https://github.com/MaverickMOXL/LethalMenuUI |
| 版本发布 | https://github.com/MaverickMOXL/LethalMenuUI/releases |
| 问题反馈 | https://github.com/MaverickMOXL/LethalMenuUI/issues |
| 游戏页面 | https://store.steampowered.com/app/1966720/ |
| Thunderstore 社区 | https://thunderstore.io/c/lethal-company/ |

---

## 已知限制

- `Fixed` 模式下改配置必须重开游戏，`RealTime` 才能即时看到效果。
- 布局重排依赖游戏节点定位，游戏大版本更新后可能失效——这正是本项目停止更新的直接原因。
- 玩法模块默认关闭，只在本地生效，不要在有陌生人的房间里开 `Gamble`。
- 主题只覆盖本模组接管的那部分界面，其他模组自己画的 UI 不会被套上令牌。

---

## 停止更新说明

本项目在 `0.0.2` 之后**停止更新**，不再接受功能请求，也不再跟进游戏版本做兼容修复。

原因很直接：整套界面重排依赖游戏内部的 `Transform` 节点路径与字段名，游戏每次大更新都可能把这些名字改掉。维护这类模组需要跟着游戏同步逆向、逐节点校准，投入产出比不适合长期做下去。

如果你还想继续用：

1. **锁版本玩**：把游戏留在当前能跑通的版本，Steam 里关掉自动更新。
2. **自己改**：代码是 MIT 的，源码结构与各文件职责都写在上面，照着改节点路径即可。`UiDump.cs` 里的 `DumpUiTree` 开关可以把当前 UI 树导出来，方便定位新版本里节点叫什么。
3. **换布局、留原色**：直接把主题切成 `Vanilla`，只保留布局重排，这样受节点变动影响的范围会小很多。

---

## 免责声明

本项目为个人学习与自用，与 Zeekerss 官方无任何关联，不包含任何游戏本体资源。

「本地玩法模块」只改变本机表现，不上报、不同步；在公共房间使用前请先征得房主同意。因使用本模组产生的存档、联机或账号问题，由使用者自行承担。

---

## License

[MIT](LICENSE)
