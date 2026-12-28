# Changelog

所有版本改动按时间倒序排列。版本号与 `LethalMenuUI.csproj` 中的 `<Version>` 保持一致。

---

## 0.0.2

主题层与动效层的完整重写版本。外观层从"各处写死颜色"改为"统一令牌取色 + 统一曲线驱动"。

### 新增

- **主题令牌体系**（`ThemeUi.cs`）：新增语义化颜色角色与三组结构枚举 —— 圆角档位 `RoundRadius`、表面层级 `SurfaceLevel`、颜色角色 `ThemeColors`。所有面板改成从 `ThemeUi.Tokens` 取色，配置文件里不再散落裸色值。
- **分级圆角**：`Xs=4 / Sm=6 / Md=8 / Lg=12 / Xl=18`，按组件层级使用，不再全界面一个 6px。
- **表面分层梯度**：`Lowest → Low → Container → High → Highest` 五级，越靠近用户的层越亮，弹窗/卡片/输入框有明确的明度关系。
- **动效层**（`UiMotion.cs`）：与 Material 3 / miuix 的 easing 语汇对齐的曲线族（`Standard`、`StandardDecelerate`、`StandardAccelerate`、`Emphasized` 系列、`Spring`）与时长分档（`Short1-4`、`Medium1-4`、`Long1-4`）；提供 `StateTransition` 通用过渡器，颜色、透明度、缩放、位置统一走它。
- **动效只用 unscaledDeltaTime**：游戏暂停或慢动作时 UI 依然顺滑；动画只写外观不写交互，中途打断不会留下点不动的控件。

### 变更

- `Classic` 主题重新定义为 miuix 语汇：暖中性暗色表面分层 + 橙色强调点缀 + 中性描边阶梯 + 暖白文字层级。原先"统一暖炭黑面板 + 圆角 6px"的描述已过时。
- 主菜单、ESC 菜单、玩家卡片、设置页、提示弹窗、离开确认、载入提示、按键指引全部接入新令牌与新曲线，观感一致。
- 主菜单按钮与克隆按钮配色统一，不再出现两套底色。
- 离开确认改为节点引用缓存，不再每帧 `Transform.Find`。
- 玩家卡片音量框改为可直接输入数值，配合一键静音与滚动条。
- 设置页 Tab 顺序与标题可自定义，麦克风配置独立分区，字体缺失自动兜底。

### 修复

- 底部横排按钮打开后不生效的问题。
- 悬停态残留：面板关闭时未复位的悬停色会带到下一次打开。

### 保持不变

- `Vanilla` 主题依然是外观与布局 100% 原版，本模组一行外观都不写。
- 玩法模块 `Insomnia` / `Gamble` 默认关闭。

---

## 0.0.1

首个公开版本。

- 主菜单重排：按钮横排/纵向、折叠、公告置顶、创角页居中过渡、页面淡入淡出。
- ESC 菜单底部按钮成排、玩家列表常显/隐藏、离开确认行独立成排。
- 玩家卡片：圆角卡片、Steam 头像、麦克风状态、音量调节。
- 设置页重做与 `[SettingsUI]` 配置。
- 三套主题（`Vanilla` / `Classic` / `Minimal`）与 `RealTime` / `Fixed` 两种生效模式。
- 本地玩法模块：`Insomnia`、`Gamble`。
- 旧配置自动迁移：`AITeamDM.ModeUI.cfg`、`ModeUI.cfg` → `LethalMenuUI.cfg`。
