# LethalMenuUI 0.0.2：主题统一 / 外观美化 / 性能优化

日期：2026-12-28
测试环境：Lethal Company（Steam，2560×1600，全屏）、BepInEx 5.4.23.5、profile `New`（含 LethalConfig、MoreCompany、Aueser.LCChineseProject 等 24 个模组）
验证方式：实机启动 + 内置 `selftest` / `cmd.txt` 通道 + `ScreenCapture` 截图逐张核对。

---

## 一、主题统一：从「各写各的颜色」到一份设计令牌

0.0.1 的取色分散在 9 个文件里（`ThemeUi` 只覆盖了主菜单/ESC/设置页的一部分，其它面板各写各的），
结果是同一屏能同时出现：深红底橙框（主菜单/ESC/设置页）、原生深红（提示弹窗、公告面板）、暗蓝/暗红按钮（玩家卡片）、
米白文字（卡片按钮），Classic 下克隆按钮（「模组配置」）还是原版外观。0.0.2 把取色收敛到 `ThemeUi` 一份令牌：

| 令牌 | Classic 值 | 用途 |
| --- | --- | --- |
| `Accent` | `#FE6516` | 所有边线 / 下划线 / 图标 / 滑条进度 |
| `AccentText` | `(1.00, 0.56, 0.24)` | 所有可交互文字（与 `Accent` 形成「字更亮、线更沉」） |
| `BorderIdle` / `BorderFor(hot)` | Accent 62% / 100% | 静息边线 / 悬停与选中边线 |
| `BorderSoft` | Accent 26% | 分隔线、折叠标题下划线 |
| `ClassicBlockIdle` / `ClassicBlockHover` | 暖炭黑 `(0.121, 0.086, 0.070)` / `(0.210, 0.145, 0.112)` | 所有按钮、标签、底部按钮的底色块 |
| `PanelSurface` | `(0.058, 0.046, 0.040, 0.97)` | 提示弹窗、离开确认弹窗底板 |
| `CardSurface` / `CardBorder` | 深色卡片 90% / 淡橙细线 30% | ESC 船员卡片 |
| `TextPrimary` / `TextSecondary` | 暖白 / 暖灰 | 卡片按钮字、状态说明文字 |
| `DangerSurface` / `ActionSurface` / `Success` | 暗红 / 暖暗 / 柔绿 | 踢出·静音（危险）、Profile·应用（中性）、正向语义 |
| `EscBackdrop` / `EscFrame` / `ListPanel` / `ListSlot` / `ListTrack` | 暖黑半透一族 | ESC 遮罩、装饰框、船员列表底板/条目/轨道 |

### 覆盖到的面板（全部走同一套令牌）

| 面板 | 0.0.1 | 0.0.2 |
| --- | --- | --- |
| 主菜单按钮 | 深红块 + 橙边 + 橙字（直角） | 统一暖炭圆角块 + 静息 62% / 悬停满亮橙边 + 高亮橙字 |
| 主菜单「模组配置」克隆按钮 | Classic 还原原版，和旁边不统一 | 与原生按钮完全同款（圆角块 + 橙边 + 橙字 + 悬停提亮） |
| ESC 主面板按钮 | Classic 深红块（底部横排因 bug 未生效，见下） | 圆角 / 热态边线统一；底部横排修复并生效 |
| ESC 船员卡片 | 无底板（透明度 0）+ 原生蓝/红按钮 | 深色圆角卡片 + 主题橙头像环 + 分隔线 + 中性/危险语义按钮 + 暖白按钮字；按钮、滑条、静音状态全部按主题刷新 |
| 设置页标签 / 底栏 | 抄原版深红 + 橙边（直角），下划线用旧 Accent | 统一圆角块（选中提亮）+ 状态边线 + 满亮 Accent 下划线；底栏按钮圆角 + 悬停边线切换 |
| 提示弹窗（MenuNotification） | **完全不主题化**（原版深红底 + 红框 + 黄橙字） | 圆角暗色底板 + 1px 主题橙细边 + 高亮橙字（Minimal：纯黑圆角底 + 裸橙字、无边框） |
| 离开确认弹窗 | 暗红底板 + 混搭字色 | 统一 `Panel` 圆角底板 + `AccentText` 标题 + `TextSecondary` 说明 + 主题块按钮 |
| 载入提示 | 仅 Minimal 走自建提示条，Classic 仍是原版叠字 | 两套主题统一自建提示条：Classic 暖白字 + 淡橙细线，Minimal 压暗橙字 + 更淡细线 |
| 按键指引 | 仅 Minimal 提亮 | 两套主题统一提亮到暖白（alpha 沿用原版），Vanilla 正确还原原字色 |
| 公告面板（NewsPanel） | 黑名单排除，保持原版 | 保持黑名单不变（有意保留，见下） |

### 圆角统一

新增 `ThemeUi.RoundSprite()`：一张 32×32、圆角 6px、九宫格边 6 的运行时贴图（`HideAndDontSave`）。
主菜单按钮、ESC 按钮、设置页标签与底栏按钮、提示弹窗、离开确认、载入条、船员卡片、头像环全部改用这一张 ——
0.0.1 只有卡片/离开确认有圆角（半径 10），其它全是直角。

---

## 二、本轮顺手修掉的真实 bug

1. **ESC 底部横排在真正打开后不生效**（实机复现：一整列竖排在左侧）。
   根因：ESC 关闭时根节点就已被定位，`ApplyMainButtonRow` 因按钮全部 inactive 提前返回；而 `DressKey` 不含「根是否激活」，
   之后指纹一直不变，`Dress` 整轮跳过。修复：指纹纳入 `activeInHierarchy`（值类型 `DressStamp`），
   `ApplyOnOpen` 强制清指纹重刷。实机日志：`ESC 主面板按钮已改为底部横排，共 6 个`。
2. **主菜单按钮文字被原版 CanvasRenderer 乘色压暗**：0.0.2 把文字统一到 `AccentText` 后只有 Host 亮、其余四项发暗。
   `PaintLabels` 每帧把 `canvasRenderer` 乘色归白（判等后才写），五项亮度一致。
3. **BeforeRender 每帧把圆角 sprite 抹回直角**：`SuppressOriginalDecor` 为压原版 `UISprite` 一律 `image.sprite = null`，
   连主题圆角也一起清掉。改为 Classic 下发现非主题 sprite 就重新套圆角。
4. **Unity `Outline` 作用在九宫格圆角卡片底板上会把整张卡片刷成描边色块（棕橙色）**：
   改为卡片底板不挂 Outline，只在每拍刷新底板底色（同时修了「主题热切后卡片底板/分隔线/头像环不刷新」）。
5. **提示弹窗原版自带 Outline 带大偏移**：主题模式会把外圈粗框显出来；改为记录原参数，主题模式收回 1px 细边，Vanilla 逐项写回。
6. **ControlTipsUi 在 Minimal → Vanilla 时字色残留**：以前只在 Styled 时调用 Dress。
7. **ESC 横排长文案换行**（「复制房间 ID」被折成两行）：`SnapLabelFont` 关自动换行 + Overflow，交给 TMP 自适应缩字。
8. **调试命令通道在游戏内失效**：`PollCmd` 原来挂在 `MenuUi.Tick`（现已按场景门控），移到 Runner 每帧统一轮询（仍只在 `Debug/CommandFileHook=true` 时生效）。

---

## 三、性能优化

### 3.1 热点轮询按场景/可见性门控

| 位置 | 0.0.1 的问题 | 0.0.2 |
| --- | --- | --- |
| `Runner.Update` 场景检测 | 每帧 `SceneManager.GetActiveScene().name`（每次分配字符串） | 用 `Scene.handle`（int）判变化，切场景时才取 `name` |
| `MenuUi.Tick` | 进图后每 1 秒 `FindObjectsOfType<MenuManager>()` 全场景空找 | 只在 `MainMenu` 场景跑 |
| `LaunchUi.Tick` | 主菜单/进图后每 0.25 秒 `FindObjectOfType<PreInitSceneScript>()` | 只在 `InitSceneLaunchOptions` 跑 |
| `EscUi.Tick` | 主菜单里每 0.05 秒 `FindObjectOfType<QuickMenuManager>` + 扫 Canvas（Root 为空时） | 只在非菜单场景跑（主菜单零开销） |
| `EscUi` 每帧 `PlayerCardUi.Frame()` | 游戏内 ESC 关着也每帧跑输入轮询/头像同步 | 只在 ESC 根激活时驱动 |
| `SettingsUi` 重活（VerifyFolds/RefreshTabs/BottomSkins） | 设置面板关着时每 2 秒仍会跑（含 TMP `preferredWidth` 布局重算） | 只在设置面板可见时跑；脏标记保留到下次可见 |
| `ControlTipsUi.Scan` | 每 1 秒把所有 Canvas（含未激活）下全部 Transform 扫两遍 | 缓存有效时不再扫；仅缓存失效/10 秒兜底时单趟收集，只遍历激活 Canvas |
| `LoadingUi.Scan` | 空闲时每 0.5 秒 `GameObject.Find` + Canvas 遍历 | 空闲且缓存有效时只读一次 `activeInHierarchy` |
| `MenuUi.BeforeRender` | 每帧 7 个按钮 × `GetComponentsInChildren<Image/Label>`（每帧分配数组）+ `PrepareNative` 重复快照 | 缓存子 Image/标签数组、装饰层快照只做一次 |
| `EscUi` 指针反射 | 每 0.1 秒 `Type.GetType` + 4 次属性查找 + `ReadValue` | 反射成员缓存一次 |
| `EscUi.DressKey` | 每 0.1 秒 `string.Concat` 拼指纹 | 值类型 `DressStamp` 逐字段比较（零 GC） |

### 3.2 实测数据（Debug/PerfLog=true，5s 窗口）

| 状态 | 平均帧耗时 | LethalMenuUI 自身平均 | 自身最大 | 托管分配 |
| --- | --- | --- | --- | --- |
| 游戏内，ESC 展开且船员列表显示（最重状态） | 11.4 ~ 12.2 ms | **0.054 ~ 0.094 ms/帧** | 1.2 ~ 3.4 ms（偶发 14 ms 重活） | **0.8 ~ 1.6 KB/帧**，窗口内 GC0=0 |
| 启动 / 场景加载阶段（对比 0.0.1 文档基线 4~13 ms 峰值） | — | 0.07 ~ 0.28 ms/帧（不含首帧） | 4.3 / 31.5 ms（首场景构建） | 见日志 |

0.0.1 的审查文档里，主菜单空闲 0.014 ms、ESC 峰值 18.2 ms、平均帧耗时 4.06~4.20 ms（当时没有任何模组/设置页常驻）；
本轮环境更重（MoreCompany + 中文补丁 + LethalConfig 等 24 个模组、2560×1600 全屏、设置页与公告均启用），
空闲/展开态自身耗时仍稳定在 0.1 ms/帧以内。

---

## 四、实机验证记录（0.0.2）

| 场景 | 结果 |
| --- | --- |
| 主菜单（Classic） | 圆角暖炭块 + 静息 62% 橙边，选中项提亮 + 满亮橙边；五项文字同亮度（附 `docs/images/main-menu.png`） |
| 主菜单（Minimal，热切） | 底板/边框全透明、裸橙字、选中项橙色下划线；热切回 Classic 圆角与底块恢复 |
| 设置页四页（selftest） | 截图 4 张；标签/底栏圆角、选中下划线仅当前页（宽度贴合文字）、分隔线/折叠标题走令牌 |
| 提示弹窗（Classic） | 圆角暗底 + 1px 橙边 + 橙字，原版三层边框全部隐去（`dumpnotice` 校验底色 (0,0,0,0)） |
| 载入提示（Classic 预览） | 「正在载入……」暖白 + 淡橙细线，位置在主菜单列上方（附 `docs/images/loading-preview.png`） |
| ESC（Classic） | 底部横排 6 项生效、标签单行居中、圆角块 + 悬停边线；船员卡片深色圆角 + 头像环 + 分隔线 + 语义按钮（附 `docs/images/esc-menu.png`） |
| ESC（Minimal，热切） | 无底板/无边框、裸橙字 + 选中下划线、列表压黑 |
| 离开确认弹窗 | 左右双按钮；底/边/字统一令牌（截图采样：确认块 (52,38,28)、取消块 (29,21,21)） |
| 启动 / 返回主菜单 | 日志无 LethalMenuUI 异常；`[Perf]` 窗口内 GC0=0 |

---

## 五、已知限制 / 未改动项

- **公告面板（NewsPanel）** 仍在 `ThemeBlacklist` 里：它内部是多层游戏自带贴图/插图，主题化收益低、回归风险高，保持原版（视觉上与原版深红/橙框同源）。
- **设置页内容行**（滑条/下拉/勾选框）保持游戏原生白字与控件：布局与本地化由原版行承担，本轮只统一其外框（标签、底栏、分隔线、折叠标题）。
- 4 号标签「辅助功能」被 MoreCompany 的右上角语言图标压住一角，是第三方模组顶层图标，与本模组无关（0.0.1 即存在）。
- Vanilla 主题仍保持「逐项还原」路径（快照已覆盖本轮新增的 sprite/type/Outline 字段）。
- 修改未提交到 git 仓库（仅工作区），待确认后再提交/推送。
