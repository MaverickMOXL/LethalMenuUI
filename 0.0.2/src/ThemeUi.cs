using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LethalMenuUI
{
    /// <summary>
    /// 界面主题。三套主题是同一套「外观槽位」的三种填法，除配色/底板/边框/选中指示外互不干涉：
    /// <list type="bullet">
    /// <item>Vanilla：原版不改变 —— 本模组一行外观都不写，颜色、底板、边框、字色、选中高亮全交给游戏原版。
    /// 布局类改造（按钮位置、横排、卡片化等）由各自开关决定，主题不参与。</item>
    /// <item>Classic：miuix 暗色表面分层（暖中性黑灰梯度）+ 橙色强调点缀 + 中性描边阶梯 + 暖白文字层级。</item>
    /// <item>Minimal：纯黑底、裸橙红大字、无底色块、无边框，选中项文字下方一条同色粗横线。</item>
    /// </list>
    /// </summary>
    internal enum ModeTheme
    {
        Vanilla = 0,
        Classic = 1,
        Minimal = 2
    }

    /// <summary>
    /// 圆角档位（分级圆角）。档位对应九宫格贴图里的实际像素圆角：
    /// Xs=4 / Sm=6 / Md=8 / Lg=12 / Xl=18。
    /// Md 是历史默认值，也是 <see cref="ThemeUi.RoundSprite()"/> 的档位，保证既有调用点的幂等判断不失效。
    /// </summary>
    internal enum RoundRadius
    {
        Xs = 0,
        Sm = 1,
        Md = 2,
        Lg = 3,
        Xl = 4
    }

    /// <summary>
    /// 表面层级（miuix 的 surface 分层梯度）。层级越高越靠近用户、越亮：
    /// Lowest（弹窗最底层）→ Low（卡片底）→ Container（面板）→ High（输入框/轨道）→ Highest（悬浮层）。
    /// </summary>
    internal enum SurfaceLevel
    {
        Lowest = 0,
        Low = 1,
        Container = 2,
        High = 3,
        Highest = 4
    }

    /// <summary>
    /// 一套主题的全部颜色角色（语义化令牌，命名对齐 miuix 的 Colors：primary / onPrimary /
    /// primaryContainer / surface / surfaceContainer / outline / dividerLine / windowDimming / errorContainer …）。
    /// 所有面板（主菜单、ESC、设置页、玩家卡片、提示弹窗、离开确认、载入提示、按键指引、滚动条）
    /// 只允许从 <see cref="ThemeUi.Tokens"/> 取色，不再在各自文件里写死颜色。
    /// 新增令牌只做加法：既有字段名与含义一律不变，新增字段排在末尾分组。
    /// </summary>
    internal sealed class ThemeColors
    {
        internal string Name;

        // —— 强调 / 交互 ——
        internal Color Primary;                 // 强调色（橙）：边框、下划线、图标、滑条进度
        internal Color OnPrimary;               // 强调色上的文字/图形
        internal Color PrimaryIdle;             // 强调色弱化档（未选中文字）
        internal Color PrimaryContainer;        // 高亮/悬停底块
        internal Color OnPrimaryContainer;      // 高亮底块上的文字
        internal Color SecondaryContainer;      // 次级中性按钮底（卡片内操作）
        internal Color OnSecondaryContainer;    // 次级中性按钮文字
        internal Color PlateIdle;               // 按钮/标签 常态底块
        internal Color PlateHover;              // 按钮/标签 悬停/选中底块
        internal Color PlatePressed;            // 按钮/标签 按下底块
        internal Color PlateMask;               // 覆盖原版底块用的不透明遮罩（Classic 同常态块 / Minimal 纯黑）

        // —— 表面（分层，对应 miuix 的 surface*）——
        internal Color Background;              // 全屏遮罩（ESC / 弹窗底层）
        internal Color Surface;                 // 面板 / 弹窗底板
        internal Color OnSurface;               // 主文字
        internal Color OnSurfaceSecondary;      // 次文字（按钮字等）
        internal Color OnSurfaceVariantSummary; // 说明 / 摘要文字
        internal Color OnSurfaceVariantActions; // 弱化操作文字
        internal Color DisabledOnSurface;       // 禁用文字
        internal Color SurfaceContainer;        // 卡片 / 条目底
        internal Color SurfaceContainerHigh;    // 输入框 / 轨道 / 次级组件底
        internal Color SurfaceContainerHighest; // 最高层容器
        internal Color EscFrame;                // ESC 装饰面板框
        internal Color ListPanel;               // 船员列表底板
        internal Color ListSlot;                // 船员列表条目底
        internal Color ListTrack;               // 船员列表轨道 / 分隔
        internal Color CardBorder;              // 卡片细边（弱橙）
        internal Color AvatarRing;              // 头像环

        // —— 描边 / 分隔 ——
        internal Color Outline;                 // 细边框（强调，偏橙）
        internal Color OutlineVariant;          // 弱边框 / 面板装饰
        internal Color DividerLine;             // 分隔线

        // —— 语义 ——
        internal Color Error;
        internal Color OnError;
        internal Color ErrorContainer;
        internal Color OnErrorContainer;
        internal Color Success;                 // 正向操作（保留/确认类按钮）
        internal Color OnSuccess;               // 正向底块上的文字

        // —— 遮罩 / 滚动条 / 状态 ——
        internal Color WindowDimming;           // 弹窗遮罩
        internal Color ScrollbarTrack;
        internal Color ScrollbarThumb;
        internal Color ScrollbarThumbHover;
        internal Color LoadingText;
        internal Color LoadingRule;
        internal Color ControlTipText;
        internal Color FieldBackground;
        internal Color FieldBackgroundEdit;
        internal Color SliderTrack;
        internal Color SliderFill;
        internal Color SliderFillMute;

        // ================= 新增：miuix 表面分层梯度 =================
        // 与既有 SurfaceContainer* 三档并存，补齐梯度两端，形成「五级连续梯度」。
        internal Color SurfaceDim;              // 最暗表面（全屏底、弹窗背板）
        internal Color SurfaceBright;           // 最亮表面（悬浮提示、气泡）
        internal Color SurfaceContainerLowest;  // 低于 SurfaceContainer 一档
        internal Color SurfaceContainerLow;     // 卡片的常态底（比 Container 更收敛）

        // ================= 新增：强调色 tonal 三档 =================
        // tonal palette 口径：Low 作容器底、Mid 即 Primary 本体、High 作文字/图标强调。
        internal Color PrimaryTonalLow;
        internal Color PrimaryTonalMid;
        internal Color PrimaryTonalHigh;

        // ================= 新增：描边与分隔的统一透明度阶梯 =================
        // 阶梯：Faint 0.06 → Soft 0.16 → Medium 0.24 → Strong 0.36/0.62。
        internal Color OutlineFaint;            // 极弱描边（几乎不可见的分层边界）
        internal Color OutlineSoft;             // 弱描边（卡片外框）
        internal Color OutlineStrong;           // 强调描边（选中/focus）
        internal Color DividerSubtle;           // 极细分隔
        internal Color DividerStrong;           // 强调分隔（分组之间）

        // ================= 新增：状态叠加层（state layer） =================
        // 直接作为叠加色使用（RGB 取对应基准色，alpha 走统一阶梯），
        // 不再各处自行拼 hover/pressed 底色，避免同一种状态在不同面板里浓淡不一。
        internal Color StateLayerHover;
        internal Color StateLayerFocus;
        internal Color StateLayerSelected;
        internal Color StateLayerPressed;
        internal Color StateLayerDragged;
    }

    /// <summary>
    /// 主题参数唯一来源。主菜单（MenuUi/BaconStyle）、设置页（SettingsUi）、ESC 面板（EscUi）、
    /// 玩家卡片 / 提示弹窗 / 离开确认 / 载入提示 / 按键指引 全部从这里取色和尺寸。
    /// 因此 BepInEx 配置里改了主题名之后，下一帧的幂等刷新就会套上新值，不需要重启游戏、也不需要重建 UI。
    ///
    /// 令牌体系按 miuix 收敛为四组：
    /// <list type="number">
    /// <item>表面分层梯度：SurfaceDim → SurfaceContainerLowest/Low/Container/High/Highest → SurfaceBright；</item>
    /// <item>强调色 tonal 三档：PrimaryTonalLow（容器底）/ PrimaryTonalMid（本体）/ PrimaryTonalHigh（文字强调）；</item>
    /// <item>描边与分隔的统一透明度阶梯（StrokeAlpha* / DividerAlpha*）+ 状态叠加层（StateAlpha*）；</item>
    /// <item>圆角与间距尺寸令牌（Radius* / Space* / StrokeWidth*）。</item>
    /// </list>
    /// </summary>
    internal static class ThemeUi
    {
        /// <summary>裸橙红，与设置页既有配色一致：RGB(254, 101, 22)。</summary>
        internal static readonly Color Accent = new Color(254f / 255f, 101f / 255f, 22f / 255f, 1f);

        /// <summary>未选中态的橙：同色降透明度，保持「同一根橙，只分亮暗」的观感。</summary>
        internal static readonly Color AccentIdle = new Color(254f / 255f, 101f / 255f, 22f / 255f, 0.5f);

        /// <summary>Minimal 下菜单文字专用橙：在 Accent 上提亮一档，保证裸橙字压在游戏画面上不糊。</summary>
        internal static readonly Color AccentText = new Color(1f, 0.56f, 0.24f, 1f);

        /// <summary>空色：Image 设成它即「看不见但仍吃点击」，热区尺寸完全不变。</summary>
        internal static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

        // ================= 尺寸令牌：圆角（设计语义，不等于贴图像素）=================
        // 按钮/标签用 Sm，卡片用 Md，弹窗用 Lg，全屏浮层用 Xl。
        internal const float RadiusXs = 4f;
        internal const float RadiusSm = 8f;
        internal const float RadiusMd = 12f;
        internal const float RadiusLg = 16f;
        internal const float RadiusXl = 24f;

        // ================= 尺寸令牌：间距（4 的倍数收敛，替代各处随手写 3/7/13）=================
        internal const float Space0 = 0f;
        internal const float Space1 = 2f;
        internal const float Space2 = 4f;
        internal const float Space3 = 8f;
        internal const float Space4 = 12f;
        internal const float Space5 = 16f;
        internal const float Space6 = 24f;
        internal const float Space7 = 32f;
        internal const float Space8 = 40f;

        // ================= 尺寸令牌：描边宽度 =================
        internal const float StrokeWidthHairline = 1f;
        internal const float StrokeWidthThin = 1.5f;
        internal const float StrokeWidthMedium = 2f;

        // ================= 统一透明度阶梯：描边 =================
        internal const float StrokeAlphaHairline = 0.06f;
        internal const float StrokeAlphaSubtle = 0.10f;
        internal const float StrokeAlphaSoft = 0.16f;
        internal const float StrokeAlphaMedium = 0.24f;
        internal const float StrokeAlphaStrong = 0.36f;
        internal const float StrokeAlphaBold = 0.52f;
        internal const float StrokeAlphaAccent = 0.62f;

        // ================= 统一透明度阶梯：分隔线 =================
        internal const float DividerAlphaSubtle = 0.08f;
        internal const float DividerAlphaMedium = 0.14f;
        internal const float DividerAlphaStrong = 0.24f;

        // ================= 统一透明度阶梯：状态叠加层（M3 state layer 口径）=================
        internal const float StateAlphaHover = 0.06f;
        internal const float StateAlphaFocus = 0.10f;
        internal const float StateAlphaSelected = 0.12f;
        internal const float StateAlphaPressed = 0.14f;
        internal const float StateAlphaDragged = 0.16f;

        // ================= 主题令牌表（唯一取色来源）=================
        // Classic：miuix 暗色 + 橙强调。
        //   · 表面：暖中性黑灰五级梯度（色相约 20°，饱和度压在 8%~12%，只有一点暖调，不再是高饱和深红）
        //   · 强调：orange tonal 三档（Low 容器底 / Mid 本体 / High 文字）
        //   · 文字：暖白 OnSurface + 0.72/0.60/0.46/0.38 的透明度阶梯，去掉纯白与刺眼高亮
        //   · 描边：中性弱框为主，橙色只出现在 focus/选中（OutlineStrong）
        // Minimal：纯黑底、裸橙红大字、无底色块、无边框，只保留文本层级与一条橙色粗横线。
        //   · 所有 Plate* / Outline / SurfaceContainer 均为全透明，状态叠加层同样置空，避免凭空冒出底块
        // Vanilla：调用方必须在写第一笔之前早退并走还原路径；Tokens 返回 Classic 仅作日志/兜底。
        private static readonly ThemeColors ClassicTokens = BuildClassic();
        private static readonly ThemeColors MinimalTokens = BuildMinimal();

        internal static ThemeColors Tokens
        {
            get { return Current == ModeTheme.Minimal ? MinimalTokens : ClassicTokens; }
        }

        private static Color Alpha(Color c, float a)
        {
            return new Color(c.r, c.g, c.b, a);
        }

        /// <summary>换透明度保留 RGB（外部拼叠加层用；等价于内部的 Alpha）。</summary>
        internal static Color WithAlpha(Color c, float a)
        {
            return new Color(c.r, c.g, c.b, Mathf.Clamp01(a));
        }

        /// <summary>状态叠加层：叠加色的 RGB + 指定 alpha（alpha 走 StateAlpha* 阶梯）。</summary>
        internal static Color StateLayer(Color overlay, float alpha)
        {
            return new Color(overlay.r, overlay.g, overlay.b, Mathf.Clamp01(alpha));
        }

        /// <summary>按层级取表面色（五级连续梯度），越靠近用户越亮。</summary>
        internal static Color SurfaceTone(ThemeColors t, SurfaceLevel level)
        {
            if (t == null) return Clear;
            switch (level)
            {
                case SurfaceLevel.Lowest: return t.SurfaceContainerLowest;
                case SurfaceLevel.Low: return t.SurfaceContainerLow;
                case SurfaceLevel.High: return t.SurfaceContainerHigh;
                case SurfaceLevel.Highest: return t.SurfaceContainerHighest;
                default: return t.SurfaceContainer;
            }
        }

        private static ThemeColors BuildClassic()
        {
            var t = new ThemeColors();
            t.Name = "Classic";

            Color accent = new Color(254f / 255f, 101f / 255f, 22f / 255f, 1f);   // #FE6516 tonal Mid
            Color accentHigh = new Color(1f, 0.565f, 0.376f, 1f);                 // tonal High（文字/图标）
            Color accentLow = new Color(0.310f, 0.145f, 0.075f, 1f);              // tonal Low（容器底）
            Color warm = new Color(0.937f, 0.906f, 0.890f, 1f);                   // 暖白主文字，替代纯白

            // 表面五级梯度：同一色相，只加亮，不加饱和
            Color surfaceDim = new Color(0.051f, 0.043f, 0.039f, 1f);
            Color surface = new Color(0.078f, 0.067f, 0.059f, 1f);
            Color surfaceBright = new Color(0.169f, 0.145f, 0.133f, 1f);
            Color cLowest = new Color(0.059f, 0.051f, 0.047f, 1f);
            Color cLow = new Color(0.098f, 0.082f, 0.078f, 1f);
            Color cMid = new Color(0.122f, 0.102f, 0.094f, 1f);
            Color cHigh = new Color(0.149f, 0.129f, 0.125f, 1f);
            Color cHighest = new Color(0.180f, 0.157f, 0.149f, 1f);

            // 强调
            t.Primary = accent;
            t.OnPrimary = new Color(0.086f, 0.043f, 0.024f, 1f);
            t.PrimaryIdle = Alpha(accent, 0.5f);
            t.PrimaryContainer = Alpha(accentLow, 0.92f);
            t.OnPrimaryContainer = accentHigh;
            t.SecondaryContainer = Alpha(cHigh, 0.96f);
            t.OnSecondaryContainer = new Color(0.902f, 0.863f, 0.843f, 1f);
            t.PlateIdle = Alpha(cLow, 0.92f);
            t.PlateHover = Alpha(cMid, 0.96f);
            t.PlatePressed = new Color(0.165f, 0.135f, 0.125f, 1f);
            t.PlateMask = new Color(cLow.r, cLow.g, cLow.b, 1f);

            // 表面 / 文字
            t.Background = new Color(0.024f, 0.020f, 0.018f, 0.74f);
            t.Surface = Alpha(surface, 0.97f);
            t.OnSurface = warm;
            t.OnSurfaceSecondary = Alpha(warm, 0.72f);
            t.OnSurfaceVariantSummary = Alpha(warm, 0.60f);
            t.OnSurfaceVariantActions = Alpha(warm, 0.46f);
            t.DisabledOnSurface = Alpha(warm, 0.38f);
            t.SurfaceContainer = Alpha(cMid, 0.90f);
            t.SurfaceContainerHigh = Alpha(cHigh, 0.95f);
            t.SurfaceContainerHighest = Alpha(cHighest, 0.97f);
            t.EscFrame = new Color(cLowest.r, cLowest.g, cLowest.b, 1f);
            t.ListPanel = Alpha(cLowest, 0.72f);
            t.ListSlot = Alpha(cHigh, 0.82f);
            t.ListTrack = Alpha(warm, DividerAlphaMedium);
            t.CardBorder = Alpha(accent, StrokeAlphaMedium);
            t.AvatarRing = Alpha(accent, 0.48f);

            // 描边 / 分隔（统一阶梯）
            t.Outline = Alpha(accent, StrokeAlphaAccent);
            t.OutlineVariant = Alpha(warm, StrokeAlphaSoft);
            t.DividerLine = Alpha(warm, DividerAlphaMedium);

            // 语义
            t.Error = new Color(0.851f, 0.322f, 0.278f, 1f);
            t.OnError = new Color(0.106f, 0.039f, 0.035f, 1f);
            t.ErrorContainer = new Color(0.278f, 0.086f, 0.075f, 0.98f);
            t.OnErrorContainer = new Color(1f, 0.722f, 0.663f, 1f);
            t.Success = new Color(0.451f, 0.722f, 0.502f, 1f);
            t.OnSuccess = new Color(0.039f, 0.098f, 0.051f, 1f);

            // 遮罩 / 滚动条 / 输入 / 滑条
            t.WindowDimming = new Color(0f, 0f, 0f, 0.56f);
            t.ScrollbarTrack = Alpha(warm, StrokeAlphaHairline);
            t.ScrollbarThumb = Alpha(accent, 0.42f);
            t.ScrollbarThumbHover = Alpha(accent, 0.72f);
            t.LoadingText = Alpha(accent, 0.66f);
            t.LoadingRule = Alpha(accent, StrokeAlphaMedium);
            t.ControlTipText = new Color(1f, 0.60f, 0.30f, 1f);
            t.FieldBackground = Alpha(cHigh, 0.72f);
            t.FieldBackgroundEdit = Alpha(accent, 0.20f);
            t.SliderTrack = Alpha(warm, StrokeAlphaSubtle);
            t.SliderFill = Alpha(accent, 0.92f);
            t.SliderFillMute = new Color(0.42f, 0.20f, 0.14f, 0.90f);

            // 新增：表面梯度两端
            t.SurfaceDim = surfaceDim;
            t.SurfaceBright = surfaceBright;
            t.SurfaceContainerLowest = Alpha(cLowest, 0.98f);
            t.SurfaceContainerLow = Alpha(cLow, 0.94f);

            // 新增：tonal 三档
            t.PrimaryTonalLow = accentLow;
            t.PrimaryTonalMid = accent;
            t.PrimaryTonalHigh = accentHigh;

            // 新增：描边 / 分隔阶梯
            t.OutlineFaint = Alpha(warm, StrokeAlphaHairline);
            t.OutlineSoft = Alpha(warm, StrokeAlphaSoft);
            t.OutlineStrong = Alpha(accent, StrokeAlphaAccent);
            t.DividerSubtle = Alpha(warm, DividerAlphaSubtle);
            t.DividerStrong = Alpha(accent, DividerAlphaStrong);

            // 新增：状态叠加层
            t.StateLayerHover = Alpha(warm, StateAlphaHover);
            t.StateLayerFocus = Alpha(accent, StateAlphaFocus);
            t.StateLayerSelected = Alpha(accent, StateAlphaSelected);
            t.StateLayerPressed = Alpha(warm, StateAlphaPressed);
            t.StateLayerDragged = Alpha(warm, StateAlphaDragged);
            return t;
        }

        private static ThemeColors BuildMinimal()
        {
            var t = new ThemeColors();
            t.Name = "Minimal";
            Color accent = new Color(254f / 255f, 101f / 255f, 22f / 255f, 1f);
            Color accentText = new Color(1f, 0.56f, 0.24f, 1f);
            Color warm = new Color(1f, 0.56f, 0.24f, 1f);

            t.Primary = accent;
            t.OnPrimary = new Color(0.06f, 0.04f, 0.03f, 1f);
            t.PrimaryIdle = Alpha(accent, 0.5f);
            t.PrimaryContainer = Clear;
            t.OnPrimaryContainer = accentText;
            t.SecondaryContainer = new Color(0f, 0f, 0f, 0.42f);
            t.OnSecondaryContainer = accentText;
            t.PlateIdle = Clear;
            t.PlateHover = Clear;
            t.PlatePressed = Clear;
            t.PlateMask = new Color(0f, 0f, 0f, 1f);

            t.Background = new Color(0f, 0f, 0f, 0.82f);
            t.Surface = new Color(0f, 0f, 0f, 0.92f);
            t.OnSurface = accentText;
            t.OnSurfaceSecondary = new Color(1f, 0.56f, 0.24f, 0.86f);
            t.OnSurfaceVariantSummary = new Color(1f, 0.62f, 0.36f, 0.68f);
            t.OnSurfaceVariantActions = Alpha(accent, 0.55f);
            t.DisabledOnSurface = new Color(0.50f, 0.42f, 0.36f, 1f);
            t.SurfaceContainer = Clear;
            t.SurfaceContainerHigh = new Color(1f, 1f, 1f, 0.07f);
            t.SurfaceContainerHighest = new Color(1f, 1f, 1f, 0.10f);
            t.EscFrame = Clear;
            t.ListPanel = new Color(0f, 0f, 0f, 0.14f);
            t.ListSlot = new Color(0f, 0f, 0f, 0.16f);
            t.ListTrack = new Color(0.30f, 0.30f, 0.30f, 0.20f);
            t.CardBorder = Clear;
            t.AvatarRing = Clear;

            t.Outline = Clear;
            t.OutlineVariant = Clear;
            t.DividerLine = Alpha(accent, 0.22f);

            t.Error = new Color(0.92f, 0.30f, 0.24f, 1f);
            t.OnError = new Color(1f, 0.95f, 0.92f, 1f);
            t.ErrorContainer = new Color(0.30f, 0.07f, 0.06f, 0.90f);
            t.OnErrorContainer = new Color(1f, 0.70f, 0.60f, 1f);
            t.Success = new Color(0.48f, 0.80f, 0.52f, 1f);
            t.OnSuccess = new Color(0.04f, 0.10f, 0.05f, 1f);

            t.WindowDimming = new Color(0f, 0f, 0f, 0.62f);
            t.ScrollbarTrack = new Color(1f, 1f, 1f, 0.08f);
            t.ScrollbarThumb = Alpha(accent, 0.50f);
            t.ScrollbarThumbHover = Alpha(accent, 0.85f);
            t.LoadingText = Alpha(accent, 0.52f);
            t.LoadingRule = Alpha(accent, 0.22f);
            t.ControlTipText = accentText;
            t.FieldBackground = new Color(1f, 1f, 1f, 0.06f);
            t.FieldBackgroundEdit = new Color(240f / 255f, 132f / 255f, 52f / 255f, 0.24f);
            t.SliderTrack = new Color(1f, 1f, 1f, 0.07f);
            t.SliderFill = new Color(1f, 0.62f, 0.30f, 0.95f);
            t.SliderFillMute = new Color(0.45f, 0.17f, 0.15f, 0.92f);

            // 新增令牌：Minimal 保持「纯黑无框裸橙字」，底色一律透明，只留极淡的分隔与选中提示
            t.SurfaceDim = new Color(0f, 0f, 0f, 0.90f);
            t.SurfaceBright = new Color(1f, 1f, 1f, StrokeAlphaSubtle);
            t.SurfaceContainerLowest = Clear;
            t.SurfaceContainerLow = new Color(0f, 0f, 0f, 0.10f);

            t.PrimaryTonalLow = Clear;
            t.PrimaryTonalMid = accent;
            t.PrimaryTonalHigh = accentText;

            t.OutlineFaint = Clear;
            t.OutlineSoft = Clear;
            t.OutlineStrong = Clear;
            t.DividerSubtle = Alpha(accent, DividerAlphaSubtle);
            t.DividerStrong = Alpha(accent, DividerAlphaStrong);

            t.StateLayerHover = Clear;
            t.StateLayerFocus = Clear;
            t.StateLayerSelected = Alpha(accent, StateAlphaSelected);
            t.StateLayerPressed = Clear;
            t.StateLayerDragged = Clear;
            return t;
        }

        // ================= 圆角九宫格（分级）=================
        // 所有自绘/接管的 Image 共用同一族九宫格贴图，按档位取不同圆角像素。
        // 圆角走 squircle（超椭圆）而不是标准圆弧：角部更饱满、直边与转角的曲率连续，
        // 这正是 miuix 卡片/按钮的连续圆角观感，而不是「直角矩形 + 四分之一圆」。
        // Md 档（32×32 / 圆角 8）与历史实现逐像素一致，既有调用点的 sprite 判等不受影响。
        private static Sprite _roundSprite;
        private static readonly Sprite[] _roundSprites = new Sprite[5];

        internal static Sprite RoundSprite()
        {
            return RoundSprite(RoundRadius.Md);
        }

        /// <summary>按档位取圆角九宫格（同档位只生成一次）。Md 即历史默认贴图。</summary>
        internal static Sprite RoundSprite(RoundRadius radius)
        {
            int index = (int)radius;
            if (index < 0 || index >= _roundSprites.Length) index = (int)RoundRadius.Md;

            Sprite cached = _roundSprites[index];
            if (cached != null)
            {
                return cached;
            }

            int size;
            int corner;
            switch ((RoundRadius)index)
            {
                case RoundRadius.Xs: size = 32; corner = 4; break;
                case RoundRadius.Sm: size = 32; corner = 6; break;
                case RoundRadius.Lg: size = 64; corner = 12; break;
                case RoundRadius.Xl: size = 64; corner = 18; break;
                default: size = 32; corner = 8; break;
            }

            Sprite built = BuildRoundSprite(size, corner, "LethalMenuUI_Round" + index);
            _roundSprites[index] = built;
            if (index == (int)RoundRadius.Md)
            {
                _roundSprite = built;
            }

            return built;
        }

        private static Sprite BuildRoundSprite(int size, int radius, string name)
        {
            // 超椭圆指数：4 时转角曲率最接近 HyperOS / iOS 的连续圆角，再大就明显偏方。
            const float squirclePower = 4f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "LethalMenuUI_" + name;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.HideAndDontSave;

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f;
                    float py = y + 0.5f;
                    float dx = 0f;
                    float dy = 0f;
                    if (px < radius) dx = radius - px;
                    else if (px > size - radius) dx = px - (size - radius);
                    if (py < radius) dy = radius - py;
                    else if (py > size - radius) dy = py - (size - radius);

                    // 直边区（dx 或 dy 为 0）整块保持不透明；只有四个转角才按超椭圆距离算 alpha。
                    // 超椭圆距离 = (|dx|^n + |dy|^n)^(1/n)：n=4 时 45° 方向比正圆更外扩，
                    // 于是转角看起来是「饱满的方角」而不是「四分之一圆」。+0.5 只用于边缘抗锯齿。
                    float a;
                    if (dx <= 0f || dy <= 0f)
                    {
                        a = 1f;
                    }
                    else
                    {
                        float dn = Mathf.Pow(Mathf.Pow(dx, squirclePower) + Mathf.Pow(dy, squirclePower), 1f / squirclePower);
                        a = Mathf.Clamp01(radius - dn + 0.5f);
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
            sp.name = "LethalMenuUI_" + name;
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        /// <summary>档位对应的贴图圆角像素（布局计算用：热区留白应不小于这个值）。</summary>
        internal static float CornerPixels(RoundRadius level)
        {
            switch (level)
            {
                case RoundRadius.Xs: return 4f;
                case RoundRadius.Sm: return 6f;
                case RoundRadius.Lg: return 12f;
                case RoundRadius.Xl: return 18f;
                default: return 8f;
            }
        }

        /// <summary>按控件短边尺寸自动选档：小徽标 Xs、按钮/标签 Sm、卡片 Md、弹窗 Lg、全屏浮层 Xl。</summary>
        internal static RoundRadius AutoRadius(RectTransform rt)
        {
            if (rt == null) return RoundRadius.Md;
            float shortSide = Mathf.Min(Mathf.Abs(rt.rect.width), Mathf.Abs(rt.rect.height));
            if (shortSide <= 0f) return RoundRadius.Md;
            if (shortSide < 24f) return RoundRadius.Xs;
            if (shortSide < 44f) return RoundRadius.Sm;
            if (shortSide < 96f) return RoundRadius.Md;
            if (shortSide < 220f) return RoundRadius.Lg;
            return RoundRadius.Xl;
        }

        /// <summary>把 Image 换成圆角九宫格（只换 sprite/type，不改颜色与热区）。默认 Md 档，行为与历史实现一致。</summary>
        internal static void ApplyRounded(Image img)
        {
            ApplyRounded(img, RoundRadius.Md);
        }

        /// <summary>把 Image 换成指定档位的圆角九宫格（分级圆角）。</summary>
        internal static void ApplyRounded(Image img, RoundRadius level)
        {
            if (img == null) return;
            Sprite sp = RoundSprite(level);
            if (img.sprite != sp) img.sprite = sp;
            if (img.type != Image.Type.Sliced) img.type = Image.Type.Sliced;
        }

        /// <summary>按控件短边自动选档后应用圆角（用于一次性新建的节点；不要放进每帧幂等刷新里）。</summary>
        internal static void ApplyRoundedAuto(Image img)
        {
            if (img == null) return;
            ApplyRounded(img, AutoRadius(img.rectTransform));
        }

        /// <summary>把 Image 还原成无 sprite 的直角纯色矩形（Vanilla 还原 / Minimal 无底板用）。</summary>
        internal static void ApplySquare(Image img)
        {
            if (img == null) return;
            if (img.sprite != null) img.sprite = null;
            if (img.type != Image.Type.Simple) img.type = Image.Type.Simple;
        }

        // 字间距（TMP characterSpacing，单位 1/100 em）。
        // 曾经在 Minimal 下放宽到 12 / 8 想让排版松一点，但字距同样属于字形观感，
        // 中文字形是方块，拉开字距后整行会散掉，和原版一眼就能看出差别，所以两套主题都回到原版值。
        private const float MenuSpacingOriginal = 0f;

        // 设置页顶部四标签的字间距：原版定稿值 3，Minimal 不得改动。
        private const float TabSpacingClassic = 3f;

        // 设置页标签选中下划线的粗细与纵向位置：Minimal 更粗（「粗横线」）。
        private const float TabUnderlineHeightClassic = 2.5f;
        private const float TabUnderlineHeightMinimal = 4f;
        private const float TabUnderlineYClassic = -15f;
        private const float TabUnderlineYMinimal = -16f;

        // 主菜单选中下划线：高度固定，纵向位置按文字实际字号贴到文字下沿（见 MenuUi.RefreshUnderline）。
        internal const float MenuUnderlineHeight = 3.5f;

        private static string _lastLoggedName = string.Empty;

        // ================= 主题解析缓存 =================
        private static bool _cacheReady;
        private static ModeTheme _cached;

        private static bool _modeReady;
        private static bool _modeFixed;

        internal static bool FixedMode
        {
            get
            {
                if (_modeReady) return _modeFixed;
                var entry = LethalMenuUIPlugin.CfgThemeMode;
                if (entry == null) return false;
                string raw = string.IsNullOrEmpty(entry.Value) ? string.Empty : entry.Value.Trim();
                _modeFixed = string.Equals(raw, "Fixed", StringComparison.OrdinalIgnoreCase);
                _modeReady = true;
                return _modeFixed;
            }
        }

        internal static string ModeName { get { return FixedMode ? "Fixed" : "RealTime"; } }

        /// <summary>主题名解析。整个模组只有这一处碰配置字符串。</summary>
        private static ModeTheme ParseTheme()
        {
            var entry = LethalMenuUIPlugin.CfgTheme;
            if (entry == null || string.IsNullOrEmpty(entry.Value))
            {
                return ModeTheme.Classic;
            }

            string raw = entry.Value.Trim();
            if (string.Equals(raw, "Minimal", StringComparison.OrdinalIgnoreCase))
            {
                return ModeTheme.Minimal;
            }

            if (string.Equals(raw, "Vanilla", StringComparison.OrdinalIgnoreCase))
            {
                return ModeTheme.Vanilla;
            }

            return ModeTheme.Classic;
        }

        internal static void InvalidateCache()
        {
            if (FixedMode)
            {
                return;
            }

            _cacheReady = false;
        }

        internal static ModeTheme Current
        {
            get
            {
                if (_cacheReady) return _cached;
                if (LethalMenuUIPlugin.CfgTheme == null) return ModeTheme.Classic;
                _cached = ParseTheme();
                _cacheReady = true;
                return _cached;
            }
        }

        internal static bool Minimal { get { return Current == ModeTheme.Minimal; } }

        internal static bool Vanilla { get { return Current == ModeTheme.Vanilla; } }

        /// <summary>是否允许本模组接管外观。Vanilla 下所有模块的外观入口都必须在写第一笔之前早退。</summary>
        internal static bool Styled { get { return Current != ModeTheme.Vanilla; } }

        internal static bool LayoutOn { get { return Current != ModeTheme.Vanilla; } }

        /// <summary>选中项文字下方的横线：只有 Minimal 用，Vanilla / Classic 都不生成。</summary>
        internal static bool ShowUnderline { get { return Minimal; } }

        internal static string CurrentName
        {
            get
            {
                switch (Current)
                {
                    case ModeTheme.Vanilla: return "Vanilla";
                    case ModeTheme.Minimal: return "Minimal";
                    default: return "Classic";
                }
            }
        }

        internal static string CurrentDescription
        {
            get
            {
                switch (Current)
                {
                    case ModeTheme.Vanilla:
                        return "Vanilla（原版不改变：本模组不写任何外观，配色/底板/边框/字色/选中高亮全部保持游戏原版）";
                    case ModeTheme.Minimal:
                        return "Minimal（纯黑底、裸橙红大字、无底色块、无边框、选中项文字下方橙色粗横线）";
                    default:
                        return "Classic（miuix 暗色表面分层 + 橙色强调点缀 + 中性描边阶梯 + 暖白文字层级）";
                }
            }
        }

        internal static float MenuCharacterSpacing { get { return MenuSpacingOriginal; } }

        internal static float TabCharacterSpacing { get { return TabSpacingClassic; } }

        internal static float TabUnderlineHeight { get { return Minimal ? TabUnderlineHeightMinimal : TabUnderlineHeightClassic; } }

        internal static float TabUnderlineY { get { return Minimal ? TabUnderlineYMinimal : TabUnderlineYClassic; } }

        internal static void LogIfChanged(string trigger)
        {
            string name = CurrentName;
            if (_lastLoggedName == name)
            {
                return;
            }

            _lastLoggedName = name;
            if (LethalMenuUIPlugin.L != null)
            {
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 当前主题: " + CurrentDescription + "（触发: " + trigger + "）");
            }
        }

        internal static void LogAlways(string trigger)
        {
            _lastLoggedName = CurrentName;
            if (LethalMenuUIPlugin.L != null)
            {
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 当前主题: " + CurrentDescription + "（触发: " + trigger + "）");
            }
        }
    }

    /// <summary>
    /// 主题排除名单（黑名单）。命中的节点及其全部子节点一律不参与主题改写：
    /// Classic 不给它套表面分层与描边，Minimal 也不把底板/描边刷成全透明 —— 两套主题下都保持游戏原版外观。
    ///
    /// 目前只有一项：公告面板 NewsPanel（游戏自带）。按名字沿父链逐级匹配，
    /// 所以面板内部的所有子节点（压暗背景、底板、细边框、插图、标题正文、「继续进行」按钮）
    /// 会被整棵子树一次性排除，不需要给每个子物体单独记账，也不需要在每帧把颜色压回去。
    ///
    /// 判定方式刻意用「父链名字精确比较」而不是持有对象引用：
    /// 公告面板会被游戏反复销毁重建，引用会变成假 null；按名字判定则重建后依然生效，
    /// 而且主题代码在面板还没被 LethalMenuUI 解析到之前就已经认得它。
    /// </summary>
    internal static class ThemeBlacklist
    {
        /// <summary>公告面板根节点名（游戏自带，大小写不敏感精确匹配）。</summary>
        internal const string NewsPanelRoot = "NewsPanel";

        private static readonly string[] RootNames = { NewsPanelRoot };

        private const int MaxDepth = 32;

        private static bool _logged;

        private static readonly Dictionary<int, bool> VerdictCache = new Dictionary<int, bool>(128);

        internal static void InvalidateCache()
        {
            if (VerdictCache.Count > 0) VerdictCache.Clear();
        }

        private static bool IsRootName(string name)
        {
            for (int i = 0; i < RootNames.Length; i++)
            {
                if (string.Equals(name, RootNames[i], StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        internal static bool IsExcluded(Transform t)
        {
            if (t == null) return false;

            int id = t.GetInstanceID();
            bool hit;
            if (VerdictCache.TryGetValue(id, out hit)) return hit;

            if (VerdictCache.Count >= 4096) VerdictCache.Clear();

            hit = false;
            for (int depth = 0; t != null && depth < MaxDepth; depth++)
            {
                if (IsRootName(t.name))
                {
                    hit = true;
                    break;
                }

                t = t.parent;
            }

            VerdictCache[id] = hit;
            return hit;
        }

        internal static bool IsExcluded(Component c)
        {
            return c != null && IsExcluded(c.transform);
        }

        internal static bool IsExcluded(GameObject go)
        {
            return go != null && IsExcluded(go.transform);
        }

        internal static void LogOnce()
        {
            if (_logged) return;
            _logged = true;
            if (LethalMenuUIPlugin.L != null)
            {
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 主题排除名单: " + string.Join(", ", RootNames)
                    + "（公告面板及其全部子节点不参与主题改写，始终保持原版外观）");
            }
        }
    }
}
