using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalMenuUI
{
    /// <summary>设置页的四个分类页。</summary>
    public enum SettingsPage
    {
        Audio,
        Video,
        Controls,
        Accessibility
    }

    internal sealed class SettingRow
    {
        internal RectTransform Rect;
        internal SettingsPage Page;
        internal int Column;
        internal float ExtraTop;
        internal float GapAfter;
        internal Vector2 Size;
        internal float ReserveTop;
        internal float ReserveBottom;
    }

    /// <summary>折叠组成员：记录行本身、在容器内的纵向偏移与行高，用于漂移后原位复算。</summary>
    internal sealed class FoldMember
    {
        internal RectTransform Rect;
        internal float Top;
        internal float Height;

        // 成员后缀（对象名去掉 LethalMenuUI_Row_ 前缀），用于成员对象被销毁后重新认领。
        internal string Suffix;
    }

    internal sealed class FoldGroup
    {
        internal SettingsPage Page;
        internal string Title;
        internal TextMeshProUGUI HeaderLabel;

        // 标题行与内容容器：两者都作为列内「一行」参与 ApplyLayout，列号天然一致。
        internal RectTransform Header;
        internal RectTransform Body;

        internal readonly List<FoldMember> Members = new List<FoldMember>();
        internal bool Expanded = true;
    }

    /// <summary>
    /// 把游戏的设置面板重排成：顶部一行大分类 + 中间分页内容 + 底部一行操作按钮，
    /// 麦克风相关选项收纳在默认展开的折叠分组里。
    ///
    /// 这里只做「布局重排」这一件事，且只使用原版 SettingsPanel 里已有的 SettingsOption 行：
    /// 不引用任何第三方模组的类型、不搬任何外部注入的行、也不为不存在的选项造行。
    /// 原版面板里没有额外的麦克风行时，「麦克风设置」折叠组直接不显示，其余四页照常构建。
    /// 真正的构建时机由 SettingsPatches 登记、本类 Tick 在下一帧执行。
    /// </summary>
    internal static class SettingsUi
    {
        // 本模组自建对象的统一名前缀。
        private const string Prefix = "LethalMenuUI_Row_";
        private const string UiRootName = Prefix + "UiRoot";
        private const string TabBarName = Prefix + "TabBar";
        private const string ContentName = Prefix + "Content";
        private const string BottomName = Prefix + "Bottom";
        private const string TabNamePrefix = Prefix + "Tab_";
        private const string PageNamePrefix = Prefix + "Page_";
        private const string FoldHeaderName = Prefix + "FoldHeader";

        // 原版麦克风行：除右栏已经单独摆放的三项外，其余含「麦克风 / Microphone」的原版行收进折叠组。
        // 关键词同时备中英两套，避免英文游戏下识别不到原版麦克风行。
        private const string MicKeyword = "麦克风";
        private const string MicKeywordEn = "microphone";

        private const string PanelObjectName = "SettingsPanel";

        // 折叠组标题：统一用主题高亮橙（与标签、按钮字同一根色），不再单独留一套米白。
        private static Color IdleTabColor { get { return ThemeUi.AccentText; } }

        // 顶部标签文字色：两套主题统一走 ThemeUi（选中满亮 AccentText / 未选中 AccentIdle）。
        private static Color TabActiveTextColor { get { return ThemeUi.Tokens.OnSurface; } }
        private static Color TabIdleTextColor { get { return ThemeUi.Tokens.PrimaryIdle; } }

        /// <summary>
        /// Vanilla 主题下自建文字的颜色。本模组自建的标签 / 按钮文字在原版里没有对应物，
        /// 所以 Vanilla 没有「主题色」可用：沿用原版模板文字的颜色，取不到就退回纯白，
        /// 保证一定看得见，且绝不含主题橙。
        /// </summary>
        private static Color VanillaTextColor(TMP_Text template)
        {
            if (template != null)
            {
                Color c = template.color;
                if (c.a > 0.5f && (c.r + c.g + c.b) > 0.45f)
                {
                    c.a = 1f;
                    return c;
                }
            }

            return Color.white;
        }
        private static readonly Color TabTransparentColor = ThemeUi.Clear;

        // Minimal 的底块：纯黑不透明，用来把原版那层深红块彻底盖掉。
        // 取值直接引用主题层的「不透明遮罩」令牌，Minimal 档就是纯黑 (0,0,0,1)。
        private static readonly Color TabMinimalColor = ThemeUi.Tokens.PlateMask;

        // Classic 标签底色块：与主菜单/ESC 按钮同一组 ThemeUi 令牌（常态暗色、选中提亮一档）。
        private static Color TabBlockIdle { get { return ThemeUi.Tokens.PlateIdle; } }
        private static Color TabBlockActive { get { return ThemeUi.Tokens.PlateHover; } }

        // 取不到 Selectable 目标色时的兜底：深红底，保证 Classic 观感不塌。
        // 三个色值统一收在 ThemeUi 里（主菜单 / 设置页 / ESC 面板共用同一组数字），这里只做转引用。
        internal static readonly Color ClassicFillFallback = ThemeUi.Tokens.PlateIdle;

        // 底部按钮的 Classic 底色块：常态深红、悬停/选中提亮一档，字始终用主题橙。
        internal static readonly Color ClassicBlockIdle = ThemeUi.Tokens.PlateIdle;
        internal static readonly Color ClassicBlockHover = ThemeUi.Tokens.PlateHover;

        /// <summary>
        /// 取控件自己的原版配色（ColorTint 目标色），Classic 的深红底色块直接抄原版，
        /// 不自己拍颜色，保证与游戏美术同源。取不到退回 <see cref="ClassicFillFallback"/>。
        /// </summary>
        internal static Color NativeFillOf(Selectable selectable, bool active)
        {
            if (selectable == null)
            {
                return ClassicFillFallback;
            }

            ColorBlock block = selectable.colors;
            Color c = active ? block.selectedColor : block.normalColor;
            if (c.a < 0.01f) c = block.normalColor;
            if (c.a < 0.01f) c = block.highlightedColor;

            // 原版按钮的 tint 常态色经常是纯白（真色在 sprite 上），这种取到也不能用，
            // 一律退回固定深红，保证 Classic 的底色块始终是深红而不是白块。
            bool tooBright = c.r > 0.75f && c.g > 0.75f && c.b > 0.75f;
            if (c.a < 0.01f || tooBright) c = ClassicFillFallback;
            return c;
        }

        /// <summary>
        /// 给自建底图挂/摘 1 像素橙色细边（Unity Outline 四次描边），只在 Classic 用。
        /// 幂等：反复调用只新增一次组件，切到别的主题只把组件 enabled 关掉。
        /// 边线颜色可选：默认 Accent 满亮；静息态可传入 BorderIdle（与主菜单/ESC 同一套边线亮度规则）。
        /// </summary>
        internal static void SetSkinOutline(Image target, bool on)
        {
            SetSkinOutline(target, on, ThemeUi.Accent);
        }

        internal static void SetSkinOutline(Image target, bool on, Color color)
        {
            if (target == null) return;

            // Unity 的 Outline 是「把原图整份复制后按 effectDistance 偏移上色」，
            // 而且 useGraphicAlpha=false 时完全无视源图 alpha。也就是说源图一旦是全透明，
            // Outline 仍会画出一整块橙色。所以源图透明时必须强行关掉，否则 Minimal 会多出橙色底块。
            if (on && target.color.a <= 0.001f) on = false;

            Outline outline = target.GetComponent<Outline>();
            if (!on)
            {
                if (outline != null && outline.enabled) outline.enabled = false;
                return;
            }

            if (outline == null) outline = target.gameObject.AddComponent<Outline>();
            if (outline.effectColor != color) outline.effectColor = color;
            // 描边粗细统一取主题层的发丝线宽（1px），不再写裸数字。
            Vector2 hairline = new Vector2(ThemeUi.StrokeWidthHairline, -ThemeUi.StrokeWidthHairline);
            if (outline.effectDistance != hairline) outline.effectDistance = hairline;
            if (outline.useGraphicAlpha) outline.useGraphicAlpha = false;
            if (!outline.enabled) outline.enabled = true;
        }

        private static readonly SettingsPage[] AllPages = (SettingsPage[])Enum.GetValues(typeof(SettingsPage));

        // 配置项缺省时的备用分类名，正常走 LethalMenuUIPlugin.CfgTabTitles。
        // 内置标题随 [General] Language 走：默认 English 显示英文，Chinese 显示中文。
        private static readonly string[] DefaultTabTitlesZh = { "音频设置", "图像显示", "控制设置", "辅助功能" };
        private static readonly string[] DefaultTabTitlesEn = { "Audio", "Graphics", "Controls", "Accessibility" };

        private const string DefaultMicSectionTitleZh = "麦克风设置";
        private const string DefaultMicSectionTitleEn = "Microphone";

        // 页内行距：所有行统一，保证双栏/单栏的纵向节奏一致，也与参考图的行距观感对齐。
        private const float RowGap = 14f;

        // 双栏页的行宽与列中心（列中心会按内容区实际宽度再做收缩，防止窄屏越界）。
        private const float DoubleColumnRowWidth = 300f;
        private const float MaxColumnOffset = 215f;

        // ---------------- 美化常量：只影响观感，不碰任何设置逻辑 ----------------

        // 页面三层的基准几何：标签栏高 48、距顶 28；底栏高 40、距根底 32。
        // 标签文字中心距顶 = 28 + 24 = 52，底部按钮文字中心距底 = 32 + 20 = 52，上下留白对称。
        private const float TabBarHeight = 48f;
        private const float TabBarTopOffset = 28f;
        private const float BottomBarHeight = 40f;
        private const float BottomBarY = 32f;

        // 内容区与「标签栏底边 / 底栏顶边」各留同一段安全间距，上下观感均衡。
        private const float ContentSafeGap = 28f;

        // 四个标签在内容区宽度内均分：字号、字距统一，不再各自 auto-size。
        // 字距与下划线尺寸改为跟随主题（ThemeUi）：Classic 是定稿的 3 / 2.5 / -15，
        // Minimal 放宽字距并把横线加粗。做成属性而不是常量，配置里换主题下一帧就能生效。
        private static float TabCharacterSpacing { get { return ThemeUi.TabCharacterSpacing; } }

        // 选中页指示：橙色短下划线，宽度贴合该标签文字宽度。
        private static float TabUnderlineHeight { get { return ThemeUi.TabUnderlineHeight; } }
        private static float TabUnderlineY { get { return ThemeUi.TabUnderlineY; } }
        // 最小宽度与文字两侧留白都取主题间距令牌：24 = Space6，4 = Space2，不再有裸数字。
        private const float TabUnderlineMinWidth = ThemeUi.Space6;

        // 底部三按钮等距分布。
        private const float BottomButtonWidth = 240f;
        private const float BottomButtonHeight = 40f;
        private const float BottomButtonSpacing = 268f;

        // 底部按钮区上方的极淡分隔线（低透明度，只做层级暗示）。
        private const float SeparatorGap = 16f;
        private static Color SeparatorColor { get { return ThemeUi.Tokens.DividerLine; } }

        // 行内滑块轨道统一宽度：原版各行滑块宽度不一致，统一后同一页/跨页的滑块长度才对得上。
        // 只改宽度，保留原生左边缘与锚点，不碰 Slider 的取值逻辑与热区中心。
        private const float SliderTrackWidth = 200f;

        // 图像页各行名称：原版行名是英文或本地化不稳定，这里接管成固定名字，
        // 只改「名称」这一个文字层，取值/勾选框保持原版逻辑。
        // 关键：名字必须跟着语言走。TMP 现在挂的是原版 3270 系列字体，里面没有中文字形，
        // 英文模式下写中文会整行渲染成方块（口口口），所以英文环境一律回英文名。
        private static string VideoNameTerrain
        {
            get { return ConfigLocale.IsChinese ? "地形/草地细节" : "Terrain detail"; }
        }

        private static string VideoNameMotionBlur
        {
            get { return ConfigLocale.IsChinese ? "动态模糊" : "Motion blur"; }
        }

        private static string VideoNameGamePixel
        {
            get { return ConfigLocale.IsChinese ? "游戏像素化" : "Game pixelation"; }
        }

        private static string VideoNameTerminalPixel
        {
            get { return ConfigLocale.IsChinese ? "终端像素化" : "Terminal pixelation"; }
        }

        private static string VideoNameIndirectLight
        {
            get { return ConfigLocale.IsChinese ? "间接光照" : "Indirect lighting"; }
        }

        private static string VideoNameFramerateCap
        {
            get { return ConfigLocale.IsChinese ? "帧率上限" : "Framerate cap"; }
        }

        private static string VideoNameDisplayMode
        {
            get { return ConfigLocale.IsChinese ? "显示模式" : "Display mode"; }
        }

        private static string VideoNameBrightness
        {
            get { return ConfigLocale.IsChinese ? "伽马值/画面亮度" : "Gamma / brightness"; }
        }

        // 四个分类固定，直接用下标数组代替字典，布局热路径上不再有哈希与装箱。
        private static readonly RectTransform[] PageRects = new RectTransform[4];
        private static readonly TextMeshProUGUI[] TabLabelArr = new TextMeshProUGUI[4];

        // 标签文字层全量登记：模板文字可能是 TMP_Text（不继承 Graphic，改 Graphic 改不到它），
        // 也可能存在旧版 UnityEngine.UI.Text 或同层多个 TMP 副本，
        // 因此每个标签下递归收集到的全部文字对象都登记下来，改色时逐个处理，屏幕上可见的那一层必然被改到。
        private static readonly List<TMP_Text>[] TabTextList = new List<TMP_Text>[4];
        private static readonly List<Text>[] TabLegacyTextList = new List<Text>[4];

        // 模板自带的文字层：改用「自建文字」后这些层一律隐藏，单独登记用于日志核对，
        // 一旦有别的脚本把它们重新点亮，Tick 里按这张表再压回去。
        private static readonly List<TMP_Text>[] TabTemplateTextList = new List<TMP_Text>[4];

        // 标签热区探测只打一次，避免每次切页都刷屏。
        private static bool _tabProbeLogged;

        // 标签文字普查也只打一次：确认标签矩形里到底有几层可见文字。
        private static bool _tabTextDumpDone;

        // 标签热区探测与名称左对齐都延后到画布布局稳定后再做：
        // 构建当帧的世界坐标还没刷新，直接量会得到与屏幕完全不符的假坐标（实测中心差了几百像素）。
        private static bool _tabProbePending;
        private static int _deferredGeometryFrames;

        // 名称左对齐请求：构建时只登记，等布局稳定后按真实屏幕像素闭环校准。
        private struct NameAlignRequest
        {
            public Transform ReferenceRow;
            public Transform Row;
            public TMP_Text Target;
        }

        private static readonly List<NameAlignRequest> NameAlignPending = new List<NameAlignRequest>();

        // 文字层改色的重入保护：OnPreRenderText 里改色会再触发布局，用标记挡住递归。
        private static bool _tabTextGuard;

        // 分类标签的底图：光靠改文字颜色分不出选中态，必须连标签底色一起切。
        private static readonly List<Image>[] TabImageList = new List<Image>[4];
        private static readonly List<RawImage>[] TabRawList = new List<RawImage>[4];

        // 每个标签下递归收集到的全部 Graphic（Image / RawImage / 其它绘制层），
        // 选中态改色时逐个处理，保证屏幕上真正可见的那一层一定被改到。
        private static readonly List<Graphic>[] TabGraphicList = new List<Graphic>[4];

        // 自建可换色底图：模板自带底图固定橙色且可能压在自建层之上，直接改它无效，
        // 因此改为「模板底图 alpha 压 0 + 自建纯色底图」的组合。
        private static readonly Image[] TabBgArr = new Image[4];
        private static bool _tabColorLogged;

        // 标签根矩形与选中下划线：下划线宽度按文字实测宽度刷新，raycastTarget 恒为 false。
        private static readonly RectTransform[] TabRtArr = new RectTransform[4];
        private static readonly Image[] TabUnderlineArr = new Image[4];

        // 选中指示条（共享滑条）：四条下划线只在构建期生成、正常运行时全部隐藏，
        // 屏幕上真正的"当前页"标记由这一根滑条承担 —— 换页时它在四个标签中心之间平滑滑动，
        // 不再出现"旧横线瞬间消失、新横线瞬间亮起"的跳变。
        // 宽度、位置两路都插值：标签文字宽度不同，只插位置会让横线在落点处突然伸缩。
        private static Image _tabSlide;
        private static RectTransform _tabSlideRt;
        private static bool _tabSlidePlaced;
        private static bool _tabSlideAnimating;
        // 同一帧只推进一次：重活闸门与每帧轻路径可能同帧都来要一帧进度，否��动画会快一倍。
        private static int _tabSlideFrame = -1;
        private static float _tabSlideT;
        private static float _tabSlideFromX;
        private static float _tabSlideToX;
        private static float _tabSlideFromW;
        private static float _tabSlideToW;
        private static float _tabSlideX;
        private static float _tabSlideW;
        private static int _tabSlidePage = -1;
        // 时长直接取动效层的「页面切换」档，与主菜单/ESC 的换页节奏保持一致。
        private const float TabSlideDuration = UiMotion.SlideDuration;
        // 曲线取强调型减速：起步快、收尾稳，符合 miuix 的层级移动手感。
        private const MotionCurve TabSlideCurve = MotionCurve.EmphasizedDecelerate;

        // 标签文字色 / 底块色的平滑过渡：换页与切主题时不再硬切换，
        // 颜色沿动效层曲线在几帧内收敛。三组并行数组（起点 / 实时值 / 目标）+ 进度。
        private static readonly Color[] TabTextFrom = new Color[4];
        private static readonly Color[] TabTextShown = new Color[4];
        private static readonly Color[] TabTextGoal = new Color[4];
        private static readonly Color[] TabTextSeen = new Color[4];
        private static readonly float[] TabTextProgress = new float[4];
        private static readonly bool[] TabTextInit = new bool[4];
        private static readonly Color[] TabBgFrom = new Color[4];
        private static readonly Color[] TabBgShown = new Color[4];
        private static readonly Color[] TabBgGoal = new Color[4];
        private static readonly Color[] TabBgSeen = new Color[4];
        private static readonly float[] TabBgProgress = new float[4];
        private static readonly bool[] TabBgInit = new bool[4];

        // 时长走动效层的悬停档：标签换色属于轻量状态变化，比换页滑条更快。
        private const float TabColorDuration = UiMotion.HoverDuration;
        private const MotionCurve TabColorCurve = MotionCurve.Standard;

        // Vanilla 专用：四个分类标签在"原版不改变"时该用的字色（取自各自的原版模板文字）。
        // 原版没有这四个自建标签，所以只能沿用模板色，不能写主题橙。
        private static readonly Color[] TabVanillaColors = new Color[4];

        // 四个标签统一字号：构建时按模板字号一次性定版，之后所有标签共用。
        private static float _tabFontSize;

        // 底部按钮区上方的极淡分隔线。
        private static Image _separator;

        // 内容块垂直居中：每页记录一次整体下沉量，避免每趟重排都重新算导致抖动。
        private static readonly float[] PageShiftY = new float[4];
        private static readonly bool[] PageShiftDone = new bool[4];

        // 行内几何普查只打一次：名称/取值控件的真实尺寸与基线，用来判断是否需要再校准。
        private static bool _rowGeometryDumped;

        // 四页全量行几何普查（本地坐标）只打一次，用于核对行距/基线/滑块宽度是否统一。
        private static bool _allRowsGeometryDumped;

        // 根节点是否已收进屏幕可见区、屏幕几何日志是否已打：各只做一次，避免每帧重算。
        private static bool _screenAligned;
        private static bool _screenLayoutDumped;

        // 折叠组登记表：Tick 里做漂移自愈（别的模组会重新摆这些行）。
        private static readonly List<FoldGroup> FoldGroupList = new List<FoldGroup>();
        private static bool _foldGeometryLogged;

        // 屏幕几何日志延后到画布布局稳定后再打，构建当帧的矩形还没刷新。
        private const int FoldGeometryDelayFrames = 20;
        private static int _foldGeometryFrames;

        // 折叠组定期复查（重新认领成员 + 去重）的帧间隔，压低每帧遍历成本。
        private const int FoldReclaimIntervalFrames = 30;
        private static int _foldReclaimFrames;

        // 折叠组内容容器名与排版常量。
        private const string FoldBodySuffix = "Body";
        private const float FoldMemberGap = 8f;
        private static readonly List<SettingRow>[] PageRowList = new List<SettingRow>[4];
        private static readonly bool[] PageDirty = new bool[4];

        // 布局测量用的临时角点缓冲，复用避免每行每趟都 new 一个数组。
        private static readonly Vector3[] CornerBuffer = new Vector3[4];

        private static RectTransform PageRt(SettingsPage page) => PageRects[(int)page];
        private static List<SettingRow> PageRows(SettingsPage page) => PageRowList[(int)page];

        private static RectTransform _root;
        private static RectTransform _tabBar;
        private static RectTransform _content;
        private static RectTransform _bottomBar;

        // 底部按钮的色块皮肤零件：自建底图 / 自建文字 / 被压掉的模板文字层。
        private static readonly Image[] BottomBgArr = new Image[3];
        private static readonly TextMeshProUGUI[] BottomLabelArr = new TextMeshProUGUI[3];
        private static readonly List<TMP_Text>[] BottomTemplateTexts = new List<TMP_Text>[3];
        private static SettingsPage _current = SettingsPage.Audio;

        // 面板与按键绑定让位状态（替代原来的 KeybindsWatch 协程）。
        private static Transform _panel;
        private static Transform _keybinds;
        private static bool _kbApplied;
        private static bool _kbHidden;
        private static float _pollTimer;

        // 延迟构建请求：由 SettingsPatches 的 OnEnable 后缀登记，Tick 下一帧消费。
        private static bool _pending;
        private static Transform _pendingSource;
        private static int _pendingFrames;

        // ---------------- 诊断与兜底状态 ----------------

        // Tick 心跳：日志里必须能证明驱动链真的在跑，否则分不清「没触发」和「早退」。
        private static long _tickCount;
        private static long _lastHeartbeatTick;

        // 入口计数：在任何配置判断之前累加，用来验证 Tick 是否真的被 Runner 调用。
        private static long _entryCount;

        // 协程兜底构建：不依赖 Tick 也能推进，避免驱动链某一环静默失效导致整页不构建。
        private static bool _coRunning;
        private static int _coRuns;

        // 关键路径日志节流计数，避免每帧刷屏。
        private static int _requestLogs;
        private static int _failLogs;
        private static int _scanLogs;
        private static int _findFallbackLogs;

        // 轮询兜底：两条补丁触发线都失效时，按名字扫描场景找到设置面板并缓存，面板一激活就构建。
        // 这样即使钩子完全不命中，进设置页也能出分页 UI。
        private static Transform _scanPanel;
        private static float _scanTimer;
        private const float ScanInterval = 0.4f;

        // 验收自检：插件目录下存在 selftest.txt（内容为截图输出目录）时，
        // 自动打开设置页、逐页切页并用游戏自身的 ScreenCapture 出图，绕开外部截图与模拟点击。
        private const string SelfTestFileName = "selftest.txt";
        private const string SelfTestDoneName = "selftest_done.txt";
        private static bool _selfTestLoaded;
        private static string _selfTestDir;
        private static int _selfTestState = -1;
        private static int _selfTestPage;
        private static int _selfTestWait;
        private static int _selfTestOpenTries;

        // ---------------- 对外入口 ----------------

        /// <summary>
        /// 登记一次延迟构建请求。设置页每次打开、每个设置行 OnEnable 都会调到，
        /// 这里刻意不做任何 UI 操作，只置标志，真正的构建放到下一帧的 Tick 里。
        /// </summary>
        internal static void RequestBuild(Transform from)
        {
            if (from == null)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] RequestBuild 收到空来源，已忽略");
                return;
            }

            if (LethalMenuUIPlugin.CfgEnableSettingUi != null && !LethalMenuUIPlugin.CfgEnableSettingUi.Value)
            {
                if (_requestLogs < 3)
                {
                    _requestLogs++;
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] RequestBuild 被配置关闭拦截：EnableSettingUi=false");
                }

                return;
            }

            _pending = true;
            _pendingSource = from;
            _pendingFrames = 0;

            _requestLogs++;
            if (_requestLogs <= 5 || _requestLogs % 200 == 0)
            {
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] RequestBuild 已登记构建请求，第 " + _requestLogs + " 次，来源=" + PathOf(from));
            }

            // 协程兜底：Tick 驱动链若因任何原因失效（外部改了 Runner、异常被吞等），
            // 协程仍然只依赖 Unity 引擎推进，确保构建请求一定被消费。
            StartBuildCo();
        }

        /// <summary>启动不依赖 Tick 的兜底构建协程（同一时刻只跑一份）。</summary>
        private static void StartBuildCo()
        {
            if (_coRunning)
            {
                return;
            }

            var runner = LethalMenuUIRunner.EnsureInstance("RequestBuild");
            if (runner == null)
            {
                if (_failLogs < 3)
                {
                    _failLogs++;
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 构建协程未启动：LethalMenuUIRunner 实例不存在");
                }

                return;
            }

            _coRunning = true;
            _coRuns++;
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 构建协程已启动，第 " + _coRuns + " 次");
            runner.StartCoroutine(BuildCo());
        }

        private static IEnumerator BuildCo()
        {
            int frames = 0;
            try
            {
                while (_pending && frames < 180)
                {
                    frames++;
                    yield return null;
                    try
                    {
                        if (EnsureBuilt(_pendingSource))
                        {
                            LethalMenuUIPlugin.L.LogInfo(
                                "[LethalMenuUI] 构建协程成功：第 " + frames + " 帧，来源=" + PathOf(_pendingSource));
                            _pending = false;
                            break;
                        }

                        if (frames <= 3 || frames % 30 == 0)
                        {
                            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 构建协程等待中：第 " + frames + " 帧");
                        }
                    }
                    catch (Exception e)
                    {
                        LethalMenuUIPlugin.L.LogError("[LethalMenuUI] 构建协程异常：" + e);
                        break;
                    }
                }

                if (_pending)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 构建协程放弃：连续 " + frames + " 帧未能构建，来源=" + PathOf(_pendingSource));
                }
            }
            finally
            {
                _coRunning = false;
            }
        }

        /// <summary>由 LethalMenuUIRunner.Update 每帧调用（插在 MenuUi.Tick 之后，独立 try/catch）。</summary>
        // ==== 脏标记（性能优化）====
        // VerifyFolds 会遍历全部折叠组做父子比较，RefreshTabs 会为每个标签重建 StringBuilder 并重刷
        // 底图/文字/下划线，原先每帧无条件执行；现在只在主题切换、切页、或距上次重刷超过
        // HeavyRefreshInterval 时执行一次，其余帧完全跳过。
        // 与主菜单同源的问题：0.25 秒兜底意味着闲置设置页每秒也要整轮重刷四次。
        // 切页、切主题、折叠展开都有各自的脏标记即时触发，这里只做兜底纠偏，2 秒足够。
        internal const float HeavyRefreshInterval = 2f;
        internal static bool _themeDirty = true;
        internal static float _nextHeavyRefresh;
        private static int _lastHeavyCurrent = -1;
        internal static long HeavyRuns;

        /// <summary>RefreshTabs 实际执行次数（性能探针用，只增不减）。</summary>
        internal static long TabRefreshRuns;

        /// <summary>主题切换时由插件调用，让设置页在下一帧立刻重刷。</summary>

        /// <summary>主题切换时由插件调用，让界面在下一帧立刻按新主题重刷。</summary>
        internal static void MarkThemeDirty() { _themeDirty = true; }

        /// <summary>
        /// 原版设置面板（SettingsPanel）眼下是不是打开着的。
        /// ESC 那边要据此把房间玩家列表让出来：设置面板是另一块盖上去的界面，
        /// PlayerList 不在它的显隐体系里，卡片会从设置页背后透出来看着像重叠。
        /// 只读已有缓存，不扫场景。
        /// </summary>
        internal static bool PanelVisible
        {
            get
            {
                Transform panel = _panel;
                if (panel == null && _root != null)
                {
                    panel = _root.parent;
                }

                if (panel == null)
                {
                    panel = _scanPanel;
                }

                return panel != null && panel.gameObject.activeInHierarchy;
            }
        }

        internal static void Tick()
        {
            // 入口日志：无条件累加，配置判断之前就打，专门用来区分「Tick 没被调用」和「Tick 内部早退」。
            // 只有首次一条是必打的，周期心跳只在开发者选项打开时输出。
            _entryCount++;
            if (_entryCount == 1 || (_entryCount % 3600 == 0 && LethalMenuUIPlugin.DiagLog))
            {
                LethalMenuUIPlugin.L.LogInfo(
                    "[LethalMenuUI] 设置页 Tick 进入：第 " + _entryCount + " 次调用，EnableSettingUi="
                    + (LethalMenuUIPlugin.CfgEnableSettingUi == null ? "null(未绑定)" : LethalMenuUIPlugin.CfgEnableSettingUi.Value.ToString())
                    + "，dll=" + typeof(SettingsUi).Assembly.Location);
            }

            if (LethalMenuUIPlugin.CfgEnableSettingUi != null && !LethalMenuUIPlugin.CfgEnableSettingUi.Value)
            {
                return;
            }

            _tickCount++;
            if (_tickCount == 1 || _tickCount - _lastHeartbeatTick >= 3600)
            {
                _lastHeartbeatTick = _tickCount;
                // 心跳内容（含路径与补丁命中数拼接）只在开发者选项打开时才成形，
                // 正常游玩每 3600 帧这里只做一次整数比较，不拼字符串。
                if (_tickCount == 1 || LethalMenuUIPlugin.DiagLog)
                {
                    LethalMenuUIPlugin.L.LogInfo(
                        "[LethalMenuUI] 设置页 Tick 心跳：第 " + _tickCount + " 帧，自建根="
                        + (_root == null ? "未构建" : PathOf(_root))
                        + "，pending=" + _pending + "，OnEnable 命中累计=" + SettingsPatches.OnEnableHits
                        + "，EnableUIPanel 命中累计=" + SettingsPatches.EnablePanelHits);
                }
            }

            // 补丁存活自检：被其它模组重写时自动重挂。
            SettingsPatches.EnsurePatched();

            if (_pending)
            {
                _pendingFrames++;
                try
                {
                    if (EnsureBuilt(_pendingSource))
                    {
                        if (_pendingFrames > 1)
                        {
                            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 设置页构建请求在第 " + _pendingFrames + " 帧完成，来源=" + PathOf(_pendingSource));
                        }

                        _pending = false;
                    }
                    else if (_pendingFrames > 120)
                    {
                        // 面板连续 120 帧没找到（设置页可能已经关了），放弃这一次请求，但必须留痕。
                        LethalMenuUIPlugin.L.LogWarning(
                            "[LethalMenuUI] 设置页构建请求放弃：连续 " + _pendingFrames + " 帧未能在目标面板上构建，来源=" + PathOf(_pendingSource));
                        _pending = false;
                    }
                    else if (_pendingFrames <= 3 || _pendingFrames % 30 == 0)
                    {
                        LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 设置页构建请求等待中，第 " + _pendingFrames + " 帧，来源=" + PathOf(_pendingSource));
                    }
                }
                catch (Exception e)
                {
                    _pending = false;
                    LethalMenuUIPlugin.L.LogError("[LethalMenuUI] 设置页重排失败：" + e);
                }
            }
            else if (_root == null)
            {
                // 钩子一条都没命中时的兜底：主动扫描场景里的设置面板，激活就建。
                ScanFallback();
            }

            // ==== 脏标记驱动的重活闸门（性能优化）====
            // 折叠自愈与标签重刷都是幂等写：值没变就只是白遍历白比较，热路径上完全不值得每帧跑。
            // 另外设置面板关着的时候（游戏内、主菜单未打开设置）整段直接跳过：
            // RefreshTabs 里会读 TMP preferredWidth（触发布局重算），关着也每 2 秒算一遍纯属白烧。
            float heavyNow = Time.unscaledTime;
            int heavyPage = (int)_current;
            bool settingsVisible = _root != null && PanelVisible;
            if (settingsVisible && (_themeDirty || heavyPage != _lastHeavyCurrent || heavyNow >= _nextHeavyRefresh))
            {
                HeavyRuns++;

                // 折叠组漂移自愈：行可能被原版重建或其它逻辑重摆，展开状态必须拉回同列。
                VerifyFolds();

                // 标签选中态对齐：原版/其它模组可能重建标签底图，这里幂等重刷一次。
                if (_tabBar != null)
                {
                    RefreshTabs();
                }

                // 主题切换：底部按钮皮肤只在构建时应用过一次，切换后必须重放，否则停在旧主题外观。
                if (_themeDirty)
                {
                    RefreshBottomSkins();
                }

                _themeDirty = false;
                _lastHeavyCurrent = heavyPage;
                _nextHeavyRefresh = heavyNow + HeavyRefreshInterval;
            }

            // 切回原版：把本模组改过的控件颜色与圆角形态一次性还回去，设置页立刻回到 100% 原版外观。
            // 不依赖设置页是否可见 —— 只要脏了就还原，避免"看不见时切换主题、再打开还是主题色"。
            if (ThemeUi.Vanilla)
            {
                if (_controlColorsDirty)
                {
                    RestoreControlOrigColors();
                }
            }
            // 每帧轻量推进（不进重活闸门）：标签文字/底块的颜色过渡，以及控件皮肤的幂等外观刷新。
            else if (settingsVisible)
            {
                // 指示条滑动与标签配色过渡都走每帧轻路径：换页当帧起步，0.26 秒内连续走完。
                StepTabSlide();
                AdvanceTabColorMotion();
                RefreshControlSkins();
            }

            // 布局稳定后再做真实屏幕像素测量：名称左对齐闭环校准 + 标签热区探测。
            ProcessDeferredGeometry();

            // 验收自检（仅在 selftest.txt 存在时运行，正常游玩不激活）。
            DriveSelfTest();

            PollKeybinds();
        }

        /// <summary>
        /// 延迟几何处理：构建当帧画布的屏幕坐标尚未刷新，量出来的世界坐标与真实像素完全对不上
        /// （实测标签中心差了数百像素）。这里等两帧、强制刷新画布后再用真实屏幕像素测量。
        /// </summary>
        private static void ProcessDeferredGeometry()
        {
            if (!_tabProbePending && NameAlignPending.Count == 0)
            {
                return;
            }

            if (_root == null)
            {
                NameAlignPending.Clear();
                _tabProbePending = false;
                return;
            }

            _deferredGeometryFrames++;
            if (_deferredGeometryFrames < 2)
            {
                return;
            }

            Canvas.ForceUpdateCanvases();

            // 面板本身可能比屏幕更宽、更靠右（实测右边界超出屏幕），先把自建根收进可见区，
            // 否则后面的均分、居中都是在错的坐标系里做的。
            try
            {
                if (!_screenAligned)
                {
                    AlignRootToScreen();
                    if (_screenAligned)
                    {
                        Canvas.ForceUpdateCanvases();
                    }
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 根节点归位异常：" + e.Message);
            }

            // 画布刚更新完，内容区真实高度才可信：重新排一遍各页，把「整页垂直居中」的下沉量定版。
            try
            {
                UnifySliderTracks();
                Canvas.ForceUpdateCanvases();

                for (int i = 0; i < PageShiftDone.Length; i++)
                {
                    PageShiftDone[i] = false;
                    PageShiftY[i] = 0f;
                }

                for (int i = 0; i < AllPages.Length; i++)
                {
                    SettingsPage p = AllPages[i];
                    if (PageRows(p).Count == 0)
                    {
                        continue;
                    }

                    ApplyLayout(p);
                    ApplyLayout(p);
                }

                // 再用真实屏幕像素复核一次当前页的行块居中（本地推算受面板缩放影响会偏）。
                CenterRowsOnScreen(_current);

                // 标签栏宽度也已确定，重摆一次让下划线跟着走。
                RefreshTabPlacement();
                DumpScreenLayout();
                DumpAllRowsGeometry();
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 布局定版异常：" + e.Message);
            }

            if (NameAlignPending.Count > 0)
            {
                var pending = new List<NameAlignRequest>(NameAlignPending);
                NameAlignPending.Clear();
                for (int i = 0; i < pending.Count; i++)
                {
                    try
                    {
                        CalibrateNameAlign(pending[i]);
                    }
                    catch (Exception e)
                    {
                        LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 名称左对齐异常：" + e.Message);
                    }
                }
            }

            if (_tabProbePending)
            {
                _tabProbePending = false;
                try
                {
                    ProbeTabHitAreas();
                }
                catch (Exception e)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 标签热区探测异常：" + e.Message);
                }
            }
        }

        /// <summary>
        /// 把自建根节点收进屏幕可见区域。实测该设置面板比屏幕更宽、整体偏右，直接铺满会让
        /// 第 4 个标签与右栏取值被屏幕右边缘裁掉，内容中心也不在屏幕中心。
        /// 这里只改自建根矩形（面板原有物体、标签/按钮热区尺寸一律不动），所有子层跟着一起归位。
        /// </summary>
        private static void AlignRootToScreen()
        {
            if (_root == null)
            {
                return;
            }

            Vector2 rootMin, rootMax;
            if (!TryScreenRect(_root, out rootMin, out rootMax))
            {
                return;
            }

            Rect localRect = _root.rect;
            float rootW = rootMax.x - rootMin.x;
            float rootH = rootMax.y - rootMin.y;
            if (rootW <= 1f || rootH <= 1f || localRect.width <= 1f || localRect.height <= 1f)
            {
                return;
            }

            // 屏幕像素 -> 根节点本地单位的换算比例（面板缩放不等于 1，不能拿常量硬算）。
            float scaleX = localRect.width / rootW;
            float scaleY = localRect.height / rootH;

            float left = Mathf.Max(rootMin.x, 0f);
            float right = Mathf.Min(rootMax.x, Screen.width);
            float bottom = Mathf.Max(rootMin.y, 0f);
            float top = Mathf.Min(rootMax.y, Screen.height);
            if (right - left < 64f || top - bottom < 64f)
            {
                return;
            }

            float insetLeft = (left - rootMin.x) * scaleX;
            float insetRight = (rootMax.x - right) * scaleX;
            float insetBottom = (bottom - rootMin.y) * scaleY;
            float insetTop = (rootMax.y - top) * scaleY;
            if (Mathf.Abs(insetLeft) < 0.5f && Mathf.Abs(insetRight) < 0.5f
                && Mathf.Abs(insetBottom) < 0.5f && Mathf.Abs(insetTop) < 0.5f)
            {
                return;
            }

            Vector2 oldMin = _root.offsetMin;
            Vector2 oldMax = _root.offsetMax;
            _root.offsetMin = new Vector2(oldMin.x + insetLeft, oldMin.y + insetBottom);
            _root.offsetMax = new Vector2(oldMax.x - insetRight, oldMax.y - insetTop);
            _screenAligned = true;

            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 根节点收进屏幕：屏幕=" + Screen.width + "x" + Screen.height
                + " 原屏幕矩形=(" + Mathf.Round(rootMin.x) + "," + Mathf.Round(rootMin.y)
                + ")-(" + Mathf.Round(rootMax.x) + "," + Mathf.Round(rootMax.y) + ")"
                + " 缩进 左=" + insetLeft.ToString("F1") + " 右=" + insetRight.ToString("F1")
                + " 下=" + insetBottom.ToString("F1") + " 上=" + insetTop.ToString("F1"));
        }

        /// <summary>
        /// 用真实屏幕像素把当前页的行块在内容区里上下居中。本地坐标推算不可靠（面板缩放与
        /// 屏幕比例不一致），所以直接量内容区与行块的屏幕矩形取差值，只写 PageShiftY，
        /// 不改行高、行距、列中心，也不动任何热区。
        /// </summary>
        private static void CenterRowsOnScreen(SettingsPage page)
        {
            RectTransform pageRt = PageRt(page);
            if (pageRt == null || _content == null)
            {
                return;
            }

            Vector2 contentMin, contentMax, pageMin, pageMax;
            if (!TryScreenRect(_content, out contentMin, out contentMax)
                || !TryScreenRect(pageRt, out pageMin, out pageMax))
            {
                return;
            }

            List<SettingRow> rows = PageRows(page);
            bool any = false;
            float highest = float.MinValue;
            float lowest = float.MaxValue;
            for (int i = 0; i < rows.Count; i++)
            {
                SettingRow row = rows[i];
                if (row.Rect == null || !row.Rect.gameObject.activeInHierarchy || IsFoldMember(row.Rect))
                {
                    continue;
                }

                Vector2 rowMin, rowMax;
                if (!TryScreenRect(row.Rect, out rowMin, out rowMax))
                {
                    continue;
                }

                highest = Mathf.Max(highest, rowMax.y);
                lowest = Mathf.Min(lowest, rowMin.y);
                any = true;
            }

            if (!any || highest <= lowest)
            {
                return;
            }

            float contentCenter = (contentMin.y + contentMax.y) * 0.5f;
            float rowsCenter = (highest + lowest) * 0.5f;
            float deltaPx = contentCenter - rowsCenter;
            if (Mathf.Abs(deltaPx) < 2f)
            {
                return;
            }

            float pagePxHeight = pageMax.y - pageMin.y;
            float localHeight = pageRt.rect.height;
            if (pagePxHeight <= 1f || localHeight <= 1f)
            {
                return;
            }

            // 屏幕 y 向上为正：行的中心低于内容中心(deltaPx>0)时要把行整体上移，故取负号换算成本地下沉量。
            float shiftLocal = -deltaPx * (localHeight / pagePxHeight);
            PageShiftY[(int)page] += shiftLocal;
            PageShiftDone[(int)page] = true;

            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 行块垂直居中：" + page
                + " 内容中心y=" + Mathf.Round(contentCenter)
                + " 行块中心y=" + Mathf.Round(rowsCenter)
                + " 行块高=" + Mathf.Round(highest - lowest)
                + " 修正px=" + deltaPx.ToString("F1")
                + " 下沉量=" + PageShiftY[(int)page].ToString("F1"));

            ApplyLayout(page);
        }

        /// <summary>屏幕几何核对：只读日志，用于确认三层区域与屏幕的对齐关系。</summary>
        private static void DumpScreenLayout()
        {
            if (_screenLayoutDumped || _root == null)
            {
                return;
            }

            _screenLayoutDumped = true;
            Vector2 rMin, rMax, tMin, tMax, cMin, cMax;
            if (!TryScreenRect(_root, out rMin, out rMax)
                || !TryScreenRect(_tabBar, out tMin, out tMax)
                || !TryScreenRect(_content, out cMin, out cMax))
            {
                return;
            }

            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 屏幕几何：屏幕=" + Screen.width + "x" + Screen.height
                + " 根=(" + Mathf.Round(rMin.x) + "," + Mathf.Round(rMin.y) + ")-(" + Mathf.Round(rMax.x) + "," + Mathf.Round(rMax.y) + ")"
                + " 标签栏=(" + Mathf.Round(tMin.x) + "," + Mathf.Round(tMin.y) + ")-(" + Mathf.Round(tMax.x) + "," + Mathf.Round(tMax.y) + ")"
                + " 内容区=(" + Mathf.Round(cMin.x) + "," + Mathf.Round(cMin.y) + ")-(" + Mathf.Round(cMax.x) + "," + Mathf.Round(cMax.y) + ")"
                + " 屏幕中心x=" + (Screen.width * 0.5f) + " 内容中心x=" + Mathf.Round((cMin.x + cMax.x) * 0.5f)
                + " 下沉量=" + PageShiftY[(int)_current].ToString("F1"));

            for (int i = 0; i < AllPages.Length; i++)
            {
                RectTransform rt = TabRtArr[i];
                if (rt == null)
                {
                    continue;
                }

                Vector2 tabMin, tabMax;
                if (!TryScreenRect(rt, out tabMin, out tabMax))
                {
                    continue;
                }

                TextMeshProUGUI label = TabLabelArr[i];
                float underline = TabUnderlineArr[i] != null ? TabUnderlineArr[i].rectTransform.sizeDelta.x : 0f;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 标签#" + i + "=" + AllPages[i]
                    + " 屏幕中心x=" + Mathf.Round((tabMin.x + tabMax.x) * 0.5f)
                    + " 屏幕区间=(" + Mathf.Round(tabMin.x) + "," + Mathf.Round(tabMax.x) + ")"
                    + " 文字宽=" + (label != null ? Mathf.Round(label.preferredWidth) : 0f)
                    + " 下划线宽=" + Mathf.Round(underline));
            }
        }

        /// <summary>
        /// 轮询兜底。不依赖任何 Harmony 钩子：定期在场景里找名为 SettingsPanel 的面板并缓存，
        /// 一旦面板处于激活状态就发起构建。面板未创建时按 ScanInterval 重试，命中后缓存不再扫描。
        /// </summary>
        private static void ScanFallback()
        {
            _scanTimer += Time.unscaledDeltaTime;
            if (_scanTimer < ScanInterval)
            {
                return;
            }

            _scanTimer = 0f;

            if (_scanPanel == null)
            {
                _scanPanel = FindPanelAnywhere();
                if (_scanPanel != null)
                {
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 轮询兜底：已定位设置面板 " + PathOf(_scanPanel));
                }
            }

            if (_scanPanel == null)
            {
                return;
            }

            if (!_scanPanel.gameObject.activeInHierarchy)
            {
                return;
            }

            if (_scanLogs < 10)
            {
                _scanLogs++;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 轮询兜底：设置面板已激活，开始构建（第 " + _scanLogs + " 次）");
            }

            try
            {
                EnsureBuilt(_scanPanel);
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogError("[LethalMenuUI] 轮询兜底构建失败：" + e);
            }
        }

        /// <summary>在整个已加载资源里按名字找设置面板（排除 prefab 资源），优先返回当前激活的那个。</summary>
        private static Transform FindPanelAnywhere()
        {
            Transform inactive = null;
            try
            {
                foreach (Transform candidate in Resources.FindObjectsOfTypeAll<Transform>())
                {
                    if (candidate == null || candidate.name != PanelObjectName)
                    {
                        continue;
                    }

                    if (candidate.GetComponent<RectTransform>() == null)
                    {
                        continue;
                    }

                    GameObject go = candidate.gameObject;
                    if (!go.scene.IsValid())
                    {
                        continue;
                    }

                    if (go.activeInHierarchy)
                    {
                        return candidate;
                    }

                    if (inactive == null)
                    {
                        inactive = candidate;
                    }
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 扫描设置面板异常: " + e.Message);
            }

            return inactive;
        }

        /// <summary>把 Transform 打成形如 A/B/C 的层级路径，日志里定位用。</summary>
        internal static string PathOf(Transform t)
        {
            if (t == null)
            {
                return "<null>";
            }

            var sb = new System.Text.StringBuilder(t.name);
            Transform p = t.parent;
            int guard = 0;
            while (p != null && guard++ < 32)
            {
                sb.Insert(0, p.name + "/");
                p = p.parent;
            }

            return sb.ToString();
        }

        /// <summary>
        /// 原版「修改按键绑定」会打开 SettingsPanel/KeybindsPanel，而自建的分类栏、内容区和底部按钮
        /// 不属于原版面板的显隐体系，会与按键绑定界面叠在一起。这里每帧跟随 KeybindsPanel 状态
        /// 让位：打开时隐藏自建 UI，关闭后原样恢复。
        /// 原来是 MonoBehaviour + 协程 50ms 轮询，改成 Tick 里的时间累加状态机，
        /// 不再往场景里挂组件，避免面板销毁时留下悬空协程。
        /// </summary>
        private static void PollKeybinds()
        {
            if (_root == null)
            {
                return;
            }

            _pollTimer += Time.unscaledDeltaTime;
            if (_pollTimer < 0.05f)
            {
                return;
            }

            _pollTimer = 0f;

            try
            {
                if (_panel == null)
                {
                    _panel = _root.parent;
                }

                if (_keybinds == null && _panel != null)
                {
                    _keybinds = _panel.Find("KeybindsPanel");
                }

                bool open = _keybinds != null && _keybinds.gameObject.activeInHierarchy;
                if (_kbApplied && open == _kbHidden)
                {
                    return;
                }

                _kbApplied = true;
                _kbHidden = open;
                SetRootVisible(!open);
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogError("[LethalMenuUI] 按键绑定兼容异常：" + e);
            }
        }

        /// <summary>构建入口。返回 true 表示本帧已经处理完（构建成功或已在目标面板上建过）。</summary>
        private static bool EnsureBuilt(Transform from)
        {
            if (from == null)
            {
                LogBuildSkipped("来源为空");
                return false;
            }

            Transform panel = FindPanel(from);
            if (panel == null)
            {
                LogBuildSkipped("未找到名为 " + PanelObjectName + " 且带 RectTransform 的面板，来源=" + PathOf(from));
                return false;
            }

            if (_root != null && _root.parent == panel)
            {
                return true;
            }

            // 设置面板被重建过（_root 还挂在旧面板上）：先拆掉旧的，再按新面板重建。
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root.gameObject);
                _root = null;
            }

            ResetState();
            _panel = panel;

            try
            {
                Build(panel);
                Show(SettingsPage.Audio);
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 设置页分页布局已构建。");

                int tabs = 0;
                for (int i = 0; i < TabLabelArr.Length; i++)
                {
                    if (TabLabelArr[i] != null)
                    {
                        tabs++;
                    }
                }

                LethalMenuUIPlugin.L.LogInfo(
                    "[LethalMenuUI] 构建明细：面板=" + PathOf(panel)
                    + "，分类标签数=" + tabs
                    + "，各页行数=" + RowCount(SettingsPage.Audio) + "/" + RowCount(SettingsPage.Video)
                    + "/" + RowCount(SettingsPage.Controls) + "/" + RowCount(SettingsPage.Accessibility));
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogError("[LethalMenuUI] 设置页重排失败：" + e);
                return true;
            }

            return true;
        }

        private static int RowCount(SettingsPage page)
        {
            List<SettingRow> rows = PageRowList[(int)page];
            return rows == null ? 0 : rows.Count;
        }

        /// <summary>构建没执行时留一条带原因的日志（限前 10 次，避免设置页反复开关时刷屏）。</summary>
        private static void LogBuildSkipped(string reason)
        {
            if (_failLogs >= 10)
            {
                return;
            }

            _failLogs++;
            LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 设置页构建未执行（第 " + _failLogs + " 次）：" + reason);
        }

        private static void ResetState()
        {
            for (int i = 0; i < 4; i++)
            {
                PageRects[i] = null;
                TabLabelArr[i] = null;
                TabTextList[i] = null;
                TabLegacyTextList[i] = null;
                TabTemplateTextList[i] = null;
                PageRowList[i] = null;
                PageDirty[i] = false;
            }

            _tabBar = null;
            _content = null;
            _bottomBar = null;
            _current = SettingsPage.Audio;
            _keybinds = null;
            _kbApplied = false;
            _kbHidden = false;
            _pollTimer = 0f;

            // 重建时清掉上一轮的折叠组登记与诊断开关，避免引用到已销毁的对象。
            FoldGroupList.Clear();
            _foldGeometryLogged = false;
            _foldGeometryFrames = 0;
            _foldReclaimFrames = 0;
            _tabColorLogged = false;
            _tabProbeLogged = false;
            _tabTextDumpDone = false;
            _tabProbePending = false;
            _deferredGeometryFrames = 0;
            NameAlignPending.Clear();
            for (int i = 0; i < TabImageList.Length; i++)
            {
                TabImageList[i] = null;
                TabRawList[i] = null;
                TabBgArr[i] = null;
                TabRtArr[i] = null;
                TabUnderlineArr[i] = null;
                PageShiftY[i] = 0f;
                PageShiftDone[i] = false;
            }

            _separator = null;
            _tabFontSize = 0f;
            _rowGeometryDumped = false;
            _screenAligned = false;
            _screenLayoutDumped = false;
        }

        private static Transform FindPanel(Transform from)
        {
            if (from == null)
            {
                return null;
            }

            // 1) 常规路径：从来源对象沿父链向上找同名面板（最快，命中最多的也是这条）。
            Transform t = from;
            while (t != null)
            {
                if (t.name == PanelObjectName && t.GetComponent<RectTransform>() != null)
                {
                    return t;
                }

                t = t.parent;
            }

            // 2) 兜底一：来源不在设置面板下（例如别的画布上也有 SettingsOption）时，
            //    在来源所属根节点下全量找同名面板。
            Transform root = from.root;
            if (root != null)
            {
                foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
                {
                    if (candidate.name == PanelObjectName && candidate.GetComponent<RectTransform>() != null)
                    {
                        LogFindFallback("根节点全量扫描命中 " + PathOf(candidate) + "，来源=" + PathOf(from));
                        return candidate;
                    }
                }
            }

            // 3) 兜底二：名字对不上（被别的模组改名/换层级）时，按 SettingsOption 组件回溯，
            //    取最近的、带 RectTransform 且名字含 Settings 的祖先。
            Transform byComponent = FindPanelByComponent(from);
            if (byComponent != null)
            {
                LogFindFallback("按 SettingsOption 组件回溯命中 " + PathOf(byComponent) + "，来源=" + PathOf(from));
                return byComponent;
            }

            return null;
        }

        /// <summary>按已存在的设置行组件回溯设置面板：这些行一定挂在设置面板下面。</summary>
        private static Transform FindPanelByComponent(Transform from)
        {
            try
            {
                Transform root = from != null ? from.root : null;
                if (root == null)
                {
                    return null;
                }

                SettingsOption[] options = root.GetComponentsInChildren<SettingsOption>(true);
                if (options == null || options.Length == 0)
                {
                    return null;
                }

                Transform best = null;
                foreach (SettingsOption option in options)
                {
                    if (option == null)
                    {
                        continue;
                    }

                    Transform p = option.transform.parent;
                    int guard = 0;
                    while (p != null && guard++ < 32)
                    {
                        if (p.GetComponent<RectTransform>() != null && p.name.IndexOf("Settings", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            // 取层级最浅的那个（最外层容器才是真正的设置面板）。
                            if (best == null || DepthOf(p) < DepthOf(best))
                            {
                                best = p;
                            }

                            break;
                        }

                        p = p.parent;
                    }
                }

                return best;
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 按组件查找设置面板异常: " + e.Message);
                return null;
            }
        }

        private static int DepthOf(Transform t)
        {
            int depth = 0;
            while (t != null && depth < 64)
            {
                depth++;
                t = t.parent;
            }

            return depth;
        }

        private static void LogFindFallback(string message)
        {
            if (_findFallbackLogs >= 10)
            {
                return;
            }

            _findFallbackLogs++;
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] FindPanel 兜底（第 " + _findFallbackLogs + " 次）：" + message);
        }

        private static void Build(Transform panel)
        {
            _root = new GameObject(UiRootName, typeof(RectTransform)).GetComponent<RectTransform>();
            _root.SetParent(panel, false);
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.pivot = new Vector2(0.5f, 0.5f);
            _root.offsetMin = new Vector2(0f, 56f);
            _root.offsetMax = Vector2.zero;
            _root.SetAsLastSibling();

            _tabBar = new GameObject(TabBarName, typeof(RectTransform)).GetComponent<RectTransform>();
            _tabBar.SetParent(_root, false);
            _tabBar.anchorMin = new Vector2(0f, 1f);
            _tabBar.anchorMax = new Vector2(1f, 1f);
            _tabBar.pivot = new Vector2(0.5f, 1f);
            // 标签栏与内容区同宽（左右各 20），四个标签才能在内容区宽度内真正均分。
            _tabBar.sizeDelta = new Vector2(-40f, TabBarHeight);
            _tabBar.anchoredPosition = new Vector2(0f, -TabBarTopOffset);

            _content = new GameObject(ContentName, typeof(RectTransform)).GetComponent<RectTransform>();
            _content.SetParent(_root, false);
            _content.anchorMin = Vector2.zero;
            _content.anchorMax = Vector2.one;
            _content.pivot = new Vector2(0.5f, 0.5f);
            // 上下各留同一段安全间距：上距标签栏底边、下距分隔线/底栏顶边都是 ContentSafeGap。
            _content.offsetMin = new Vector2(20f, BottomBarY + BottomBarHeight + ContentSafeGap);
            _content.offsetMax = new Vector2(-20f, -(TabBarTopOffset + TabBarHeight + ContentSafeGap));

            _bottomBar = new GameObject(BottomName, typeof(RectTransform)).GetComponent<RectTransform>();
            _bottomBar.SetParent(_root, false);
            _bottomBar.anchorMin = new Vector2(0f, 0f);
            _bottomBar.anchorMax = new Vector2(1f, 0f);
            _bottomBar.pivot = new Vector2(0.5f, 0f);
            _bottomBar.sizeDelta = new Vector2(-40f, BottomBarHeight);
            _bottomBar.anchoredPosition = new Vector2(0f, BottomBarY);

            // 底栏上方的极淡分隔线：宽度与内容区一致，1px 高，不接收点击。
            var sepObj = new GameObject(BottomName + "_Separator", typeof(RectTransform), typeof(Image));
            var sepRt = sepObj.GetComponent<RectTransform>();
            sepRt.SetParent(_root, false);
            sepRt.anchorMin = new Vector2(0f, 0f);
            sepRt.anchorMax = new Vector2(1f, 0f);
            sepRt.pivot = new Vector2(0.5f, 0f);
            sepRt.sizeDelta = new Vector2(-40f, 1f);
            sepRt.anchoredPosition = new Vector2(0f, BottomBarY + BottomBarHeight + SeparatorGap);
            sepRt.localScale = Vector3.one;

            _separator = sepObj.GetComponent<Image>();
            _separator.sprite = null;
            _separator.type = Image.Type.Simple;
            _separator.raycastTarget = false;
            _separator.color = SeparatorColor;

            for (int i = 0; i < AllPages.Length; i++)
            {
                SettingsPage page = AllPages[i];
                var pageRt = new GameObject(PageNamePrefix + page, typeof(RectTransform)).GetComponent<RectTransform>();
                pageRt.SetParent(_content, false);
                pageRt.anchorMin = Vector2.zero;
                pageRt.anchorMax = Vector2.one;
                pageRt.pivot = new Vector2(0.5f, 0.5f);
                pageRt.offsetMin = Vector2.zero;
                pageRt.offsetMax = Vector2.zero;
                PageRects[(int)page] = pageRt;
                PageRowList[(int)page] = new List<SettingRow>();
            }

            BuildTabs(panel);
            FillPages(panel);
            SetupBottomBar(panel);

            Transform headers = panel.Find("Headers");
            if (headers != null)
            {
                headers.gameObject.SetActive(false);
            }

            Transform counter = panel.Find("FramerateCounter");
            if (counter != null)
            {
                counter.gameObject.SetActive(false);
            }

            // 建行阶段只打脏标记，这里统一刷一次布局：整个构建从每加一行就全页重排降到一次。
            FlushLayout();
        }

        internal static void SetRootVisible(bool visible)
        {
            if (_tabBar != null && _tabBar.gameObject.activeSelf != visible)
            {
                _tabBar.gameObject.SetActive(visible);
            }

            if (_content != null && _content.gameObject.activeSelf != visible)
            {
                _content.gameObject.SetActive(visible);
            }

            if (_bottomBar != null && _bottomBar.gameObject.activeSelf != visible)
            {
                _bottomBar.gameObject.SetActive(visible);
            }

            if (_separator != null && _separator.gameObject.activeSelf != visible)
            {
                _separator.gameObject.SetActive(visible);
            }
        }

        private static void BuildTabs(Transform panel)
        {
            Transform template = FindButtonTemplate(panel, "SetToDefault", "BackButton", "KeybindingsButton", "Confirm");
            if (template == null)
            {
                // 找不到按钮模板就没法克隆分类标签，以前是静默 return，实机上只能看到「没有标签」。
                LethalMenuUIPlugin.L.LogWarning(
                    "[LethalMenuUI] BuildTabs 中止：面板 " + PathOf(panel) + " 下找不到按钮模板（SetToDefault/BackButton/KeybindingsButton/Confirm）");
                return;
            }

            int index = 0;
            LethalMenuUIPlugin.L.LogInfo(
                "[LethalMenuUI] 标签模板=" + PathOf(template)
                + " 按钮组件=" + template.GetComponents<Button>().Length
                + " EventTrigger=" + template.GetComponentsInChildren<UnityEngine.EventSystems.EventTrigger>(true).Length);
            for (int i = 0; i < AllPages.Length; i++)
            {
                SettingsPage page = AllPages[i];
                GameObject go = CloneClean(template, _tabBar, TabNamePrefix + page);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.localScale = Vector3.one;
                rt.sizeDelta = new Vector2(170f, 40f);
                rt.anchoredPosition = new Vector2(-270f + index * 180f, 0f);

                var button = go.GetComponent<Button>();
                if (button != null)
                {
                    button.transition = Selectable.Transition.None;
                    button.onClick.RemoveAllListeners();
                    SettingsPage captured = page;
                    button.onClick.AddListener(() => Show(captured));
                }

                // 标签模板来自游戏按钮，底图是固定橙色，只改模板自身的 Image 在实机上没效果
                // （模板底图可能有多层、或被原版每帧重置）。这里自建一块纯色底图铺满标签，
                // 并把模板自带底图的 alpha 压成 0，保证屏幕上看得到的只有我们这块可换色的底。
                var bgObj = new GameObject(TabNamePrefix + "Bg", typeof(RectTransform), typeof(Image));
                var bgRt = bgObj.GetComponent<RectTransform>();
                bgRt.SetParent(go.transform, false);
                bgRt.SetAsFirstSibling();
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = Vector2.zero;
                bgRt.offsetMax = Vector2.zero;
                bgRt.localScale = Vector3.one;

                var bgImage = bgObj.GetComponent<Image>();
                bgImage.sprite = null;
                bgImage.type = Image.Type.Simple;
                // 热区唯一化：整个标签只有这块自建底图接收点击，模板自带的绘制层下面会全部关掉 raycast，
                // 这样点击命中的对象是确定的，不会再「顺带」触发模板/原版按钮。
                bgImage.raycastTarget = true;
                // 裸文字画风：底图透明但仍保留 raycastTarget，标签热区不能丢。
                bgImage.color = TabTransparentColor;
                TabBgArr[(int)page] = bgImage;

                var images = new List<Image>();
                foreach (Image img in go.GetComponentsInChildren<Image>(true))
                {
                    if (img != bgImage)
                    {
                        img.raycastTarget = false;
                        images.Add(img);
                    }
                }

                TabImageList[(int)page] = images;

                var rawImages = new List<RawImage>();
                foreach (RawImage raw in go.GetComponentsInChildren<RawImage>(true))
                {
                    raw.raycastTarget = false;
                    rawImages.Add(raw);
                }

                TabRawList[(int)page] = rawImages;

                // ---------- 标签文字：自建 TMP，完全由本模组独占控制 ----------
                // 前几轮的经验：模板自带的 TMP 文字层改不动。日志显示顶点色已改成白字/深字、
                // 材质底也归了白，但屏幕上四个标签永远是模板橙色 RGB(254,101,22)，
                // 且截图与上一版逐字节相同 —— 说明真正参与渲染的不是我们改的那份对象/材质。
                // 这一版不再和模板文字较劲：模板文字层全部隐藏，另建一个我们自己 new 出来的
                // TMP 对象当标题，字体/字号/对齐沿用模板，颜色只由 SetTabTextColor 决定。
                TextMeshProUGUI templateLabel = FindLabel(go.transform);
                var templateTexts = new List<TMP_Text>();
                foreach (TMP_Text t in go.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (t != null)
                    {
                        templateTexts.Add(t);
                    }
                }

                if (templateLabel == null && templateTexts.Count > 0)
                {
                    // 模板里没有标准 Label 时，退化为「文字最长的那一个」当字体来源。
                    TMP_Text best = null;
                    for (int k = 0; k < templateTexts.Count; k++)
                    {
                        if (best == null || templateTexts[k].text.Length > best.text.Length)
                        {
                            best = templateTexts[k];
                        }
                    }

                    templateLabel = best as TextMeshProUGUI;
                }

                TMP_FontAsset fontAsset = templateLabel != null ? templateLabel.font : null;
                float templateFontSize = templateLabel != null ? templateLabel.fontSize : 18f;
                Material templateMaterial = templateLabel != null ? templateLabel.fontSharedMaterial : null;

                var labelObj = new GameObject(TabNamePrefix + "Label", typeof(RectTransform));
                var labelRt = labelObj.GetComponent<RectTransform>();
                labelRt.SetParent(go.transform, false);
                labelRt.SetAsLastSibling();
                labelRt.anchorMin = Vector2.zero;
                labelRt.anchorMax = Vector2.one;
                labelRt.offsetMin = new Vector2(4f, 0f);
                labelRt.offsetMax = new Vector2(-4f, 0f);
                labelRt.localScale = Vector3.one;

                TextMeshProUGUI label = labelObj.AddComponent<TextMeshProUGUI>();
                label.raycastTarget = false;   // 文字不参与点击，热区只留在标签底图上
                label.richText = false;        // 富文本 <color> 会盖掉顶点色，直接关掉
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Overflow;
                label.alignment = TextAlignmentOptions.Center;
                // 字号、字距、字重全部沿用模板原版：中文标签一旦换字号或加粗，笔画粗细就和游戏其它界面不一致。
                if (_tabFontSize <= 0f)
                {
                    _tabFontSize = templateFontSize > 0f ? templateFontSize : 20f;
                }

                label.enableAutoSizing = false;
                label.fontSize = _tabFontSize;
                label.characterSpacing = templateLabel != null ? templateLabel.characterSpacing : 0f;
                label.fontStyle = templateLabel != null ? templateLabel.fontStyle : FontStyles.Normal;
                label.lineSpacing = 0f;

                if (fontAsset == null)
                {
                    // 模板里没拿到字体时退回 TMP 默认字体，否则自建文字会完全不渲染（屏幕上等于没字）。
                    fontAsset = TMP_Settings.defaultFontAsset;
                }

                if (fontAsset != null)
                {
                    label.font = fontAsset;
                }

                // 材质走「shared 造实例 → 归白 → 挂回 shared」：
                // TMP 渲染用的是 fontSharedMaterial，只改 fontMaterial 返回的实例不生效，
                // 模板橙色 _FaceColor 就是这么一直压在顶点色上的。
                Material matSource = templateMaterial != null ? templateMaterial : (fontAsset != null ? fontAsset.material : null);
                if (matSource != null)
                {
                    var matInstance = new Material(matSource);
                    matInstance.name = matSource.name + "_LethalMenuUITabText";
                    if (matInstance.HasProperty("_FaceColor"))
                    {
                        matInstance.SetColor("_FaceColor", Color.white);
                    }

                    label.fontSharedMaterial = matInstance;
                }

                label.text = TabTitle((int)page);
                // 记住"原版该是什么色"：Vanilla 每帧刷新时都写回这个色，永远不带主题橙。
                TabVanillaColors[(int)page] = VanillaTextColor(templateLabel);
                label.color = ThemeUi.Vanilla ? TabVanillaColors[(int)page] : TabIdleTextColor;
                TabLabelArr[(int)page] = label;
                TabTextList[(int)page] = new List<TMP_Text> { label };
                label.OnPreRenderText -= OnTabTextPreRender;
                label.OnPreRenderText += OnTabTextPreRender;

                TabRtArr[(int)page] = rt;

                // ---------- 选中指示：文字下方的细橙色短下划线 ----------
                // 挂在标签自己身上（宽度对齐文字实测宽度），不接收点击，切页时由 RefreshTabs 幂等刷新，
                // 因此不会改动任何标签热区。
                var ulObj = new GameObject(TabNamePrefix + "Underline_" + page, typeof(RectTransform), typeof(Image));
                var ulRt = ulObj.GetComponent<RectTransform>();
                ulRt.SetParent(go.transform, false);
                ulRt.SetAsLastSibling();
                ulRt.anchorMin = new Vector2(0.5f, 0.5f);
                ulRt.anchorMax = new Vector2(0.5f, 0.5f);
                ulRt.pivot = new Vector2(0.5f, 0.5f);
                ulRt.sizeDelta = new Vector2(TabUnderlineMinWidth, TabUnderlineHeight);
                ulRt.anchoredPosition = new Vector2(0f, TabUnderlineY);
                ulRt.localScale = Vector3.one;

                var underline = ulObj.GetComponent<Image>();
                underline.sprite = null;
                underline.type = Image.Type.Simple;
                underline.raycastTarget = false;
                underline.color = TabActiveTextColor;
                TabUnderlineArr[(int)page] = underline;
                ulObj.SetActive(false);

                // 模板文字层全部关掉（并压掉 alpha 兜底），屏幕上只留我们自建的那一层。
                var hiddenNames = new System.Text.StringBuilder();
                for (int k = 0; k < templateTexts.Count; k++)
                {
                    TMP_Text t = templateTexts[k];
                    if (k > 0)
                    {
                        hiddenNames.Append(',');
                    }

                    hiddenNames.Append(t.name);
                    t.OnPreRenderText -= OnTabTextPreRender;
                    t.color = ThemeUi.WithAlpha(t.color, 0f);
                    if (t.gameObject.activeSelf)
                    {
                        t.gameObject.SetActive(false);
                    }
                }

                TabTemplateTextList[(int)page] = templateTexts;

                var legacyTexts = new List<Text>();
                foreach (Text t in go.GetComponentsInChildren<Text>(true))
                {
                    if (t != null)
                    {
                        t.gameObject.SetActive(false);
                        legacyTexts.Add(t);
                    }
                }

                TabLegacyTextList[(int)page] = legacyTexts;

                // 标签上除我们自己的点击回调之外的一切交互都要断干净：
                // 克隆会把原版按钮的 EventTrigger / 导航一起带过来，
                // 这正是「点标签连带触发原版重新映射控制」的可疑入口。
                foreach (var trigger in go.GetComponentsInChildren<UnityEngine.EventSystems.EventTrigger>(true))
                {
                    UnityEngine.Object.DestroyImmediate(trigger);
                }

                if (button != null)
                {
                    button.navigation = new Navigation { mode = Navigation.Mode.None };
                }

                int tabIndex = (int)page;
                var names = new System.Text.StringBuilder();
                for (int k = 0; k < templateTexts.Count; k++)
                {
                    if (k > 0)
                    {
                        names.Append(',');
                    }

                    names.Append(templateTexts[k].name);
                }

                // 递归收集该标签下「全部」Graphic（Image / RawImage / TMP 之外的任何绘制层），
                // 排除自建底图与文字本身。改色时逐个改，屏幕上看得到的那一层必然被覆盖到。
                var graphics = new List<Graphic>();
                foreach (Graphic g in go.GetComponentsInChildren<Graphic>(true))
                {
                    if (g == null || g == bgImage || g == underline || g is TMP_Text || g is Text)
                    {
                        continue;
                    }

                    g.raycastTarget = false;
                    graphics.Add(g);
                }

                TabGraphicList[(int)page] = graphics;

                LethalMenuUIPlugin.L.LogInfo(
                    "[LethalMenuUI] 标签底图接管：page=" + page
                    + " 模板Image=" + images.Count
                    + " RawImage=" + rawImages.Count
                    + " 全部Graphic=" + graphics.Count
                    + " 自建底图=" + TabNamePrefix + "Bg"
                    + " 自建文字=" + labelObj.name
                    + " 字色=" + ColorText(label.color)
                    + " 字体=" + (fontAsset != null ? fontAsset.name : "<无>")
                    + " 模板TMP已隐藏=[" + names + "]"
                    + " 旧版Text已隐藏=" + legacyTexts.Count
                    + " 索引=" + tabIndex);


                index++;
            }
        }

        /// <summary>
        /// 分类名：优先用配置里的自定义文字（TabTitles，用 / 分隔），留空就用默认中文文案。
        /// </summary>
        private static string TabTitle(int index)
        {
            try
            {
                var cfg = LethalMenuUIPlugin.CfgTabTitles;
                if (cfg != null && !string.IsNullOrEmpty(cfg.Value))
                {
                    string[] parts = cfg.Value.Split('/');
                    if (index >= 0 && index < parts.Length)
                    {
                        string text = parts[index] == null ? "" : parts[index].Trim();
                        if (text.Length > 0)
                        {
                            return text;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // 配置读取异常时退回默认文案，不影响布局。
            }

            string[] titles = ConfigLocale.IsChinese ? DefaultTabTitlesZh : DefaultTabTitlesEn;
            if (index >= 0 && index < titles.Length)
            {
                return titles[index];
            }

            return "";
        }

        private static Transform FindButtonTemplate(Transform panel, params string[] names)
        {
            foreach (string name in names)
            {
                Transform t = panel.Find(name);
                if (t != null && t.GetComponent<Button>() != null && FindLabel(t) != null)
                {
                    return t;
                }
            }

            return null;
        }

        /// <summary>
        /// 按参考图把原版设置行分派到四页：
        /// 音频/图像 = 左右双栏（Column 0/1），控制/辅助 = 居中单栏（只用 Column 0）。
        /// 行距统一取 RowGap，列内自上而下堆叠，列中心由 ApplyLayout 按内容区宽度动态计算。
        /// </summary>
        private static void FillPages(Transform panel)
        {
            Transform masterVolume = panel.Find("MasterVolume");
            Transform micSettings = panel.Find("MicSettings");
            Transform controlsOptions = panel.Find("ControlsOptions");
            Transform brightness = panel.Find("BrightnessSetting");
            Transform keybindings = panel.Find("KeybindingsButton");

            // ---------- 音频设置 ----------
            // 左栏：主音量 + 麦克风设置折叠组；右栏：当前输入设备、已启用、模式（按键发言）。
            if (masterVolume != null)
            {
                SetSize(masterVolume, DoubleColumnRowWidth, 56f);
                AddToPage(SettingsPage.Audio, masterVolume, 0, 0f, RowGap);
            }

            // 折叠组只收原版面板里额外存在的麦克风行（右栏已单独摆放的三行不算）。
            // 原版没有这类行时不显示该折叠组，绝不造行，也不搬任何第三方模组注入的行。
            BuildNativeMicFoldGroup(panel, masterVolume != null ? masterVolume : panel);

            if (micSettings != null)
            {
                NormalizeRowWidth(micSettings.Find("ChooseDevice"), DoubleColumnRowWidth);
                AddToPage(SettingsPage.Audio, micSettings.Find("ChooseDevice"), 1, 0f, RowGap);
                HideFaintText(micSettings.Find("SpeakerButton"));
                SetSize(micSettings.Find("SpeakerButton"), DoubleColumnRowWidth, 52f);
                AddToPage(SettingsPage.Audio, micSettings.Find("SpeakerButton"), 1, 0f, RowGap);
                NormalizeRowWidth(micSettings.Find("TalkMode"), DoubleColumnRowWidth);
                AddToPage(SettingsPage.Audio, micSettings.Find("TalkMode"), 1, 0f, RowGap);
                SetSize(micSettings.Find("VolumeDisplay"), 92f, 54f);
                micSettings.gameObject.SetActive(false);
            }

            // ---------- 图像显示 ----------
            // 左栏：地形/草地细节、动态模糊、游戏像素化、（本版面板若存在）终端像素化、间接光照；
            // 右栏：帧率上限、显示模式、伽马值/画面亮度。
            // 行名统一走 NameRow：只改「名称」那一个 TMP，取值 Label 与勾选框由原版自己维护，
            // 绝不搬动、绝不清空，也不会再把行高撑大把取值裁掉。
            Transform terrainRow = panel.Find("TerrainDetail");
            NormalizeRowWidth(terrainRow, DoubleColumnRowWidth);
            NameRow(terrainRow, VideoNameTerrain);
            AddToPage(SettingsPage.Video, terrainRow, 0, 0f, RowGap);

            Transform motionBlurRow = panel.Find("MotionBlur");
            NormalizeRowWidth(motionBlurRow, DoubleColumnRowWidth);
            NameRow(motionBlurRow, VideoNameMotionBlur);
            AddToPage(SettingsPage.Video, motionBlurRow, 0, 0f, RowGap);

            Transform pixelRow = panel.Find("PixelRes");
            NormalizeRowWidth(pixelRow, DoubleColumnRowWidth);
            NameRow(pixelRow, VideoNameGamePixel);
            AddToPage(SettingsPage.Video, pixelRow, 0, 0f, RowGap);

            Transform terminalPixelRow = FindTerminalPixelRow(panel, terrainRow, motionBlurRow, pixelRow);
            if (terminalPixelRow != null)
            {
                NormalizeRowWidth(terminalPixelRow, DoubleColumnRowWidth);
                NameRow(terminalPixelRow, VideoNameTerminalPixel);
                AddToPage(SettingsPage.Video, terminalPixelRow, 0, 0f, RowGap);
            }
            else
            {
                LethalMenuUIPlugin.L.LogInfo(
                    "[LethalMenuUI] 原版面板没有「终端像素化」行（PixelRes 只有一组取值标签），"
                    + "图像页左栏按实际存在项显示，不另造行。");
            }

            Transform indirectLightRow = panel.Find("AdvancedLighting");
            UnifyToggleRow(indirectLightRow, DoubleColumnRowWidth, 210f);
            NameRow(indirectLightRow, VideoNameIndirectLight, terrainRow);
            AddToPage(SettingsPage.Video, indirectLightRow, 0, 0f, RowGap);

            Transform framerateRow = panel.Find("FramerateCap");
            NormalizeRowWidth(framerateRow, DoubleColumnRowWidth);
            NameRow(framerateRow, VideoNameFramerateCap);
            AddToPage(SettingsPage.Video, framerateRow, 1, 0f, RowGap);

            Transform fullscreenRow = panel.Find("FullscreenMode");
            NormalizeRowWidth(fullscreenRow, DoubleColumnRowWidth);
            NameRow(fullscreenRow, VideoNameDisplayMode);
            AddToPage(SettingsPage.Video, fullscreenRow, 1, 0f, RowGap);

            NormalizeRowWidth(brightness, DoubleColumnRowWidth);
            NameRow(brightness, VideoNameBrightness);
            AddToPage(SettingsPage.Video, brightness, 1, 0f, RowGap);

            // ---------- 控制设置（居中单栏） ----------
            // 顺序按参考图：视角灵敏度、反转Y轴、修改按键绑定、切换冲刺。
            if (controlsOptions != null)
            {
                NormalizeRowWidth(controlsOptions.Find("LookSensitivity"), DoubleColumnRowWidth);
                AddToPage(SettingsPage.Controls, controlsOptions.Find("LookSensitivity"), 0, 0f, RowGap);
                UnifyToggleRow(controlsOptions.Find("InvertYAxis"), DoubleColumnRowWidth, 210f);
                AddToPage(SettingsPage.Controls, controlsOptions.Find("InvertYAxis"), 0, 0f, RowGap);
                // 原版「PushToTalk」与音频页的「模式：按键发言」重复，不单独成行，随容器一起隐藏。
                HideRow(controlsOptions.Find("PushToTalk"));
                controlsOptions.gameObject.SetActive(false);
            }

            NormalizeRowWidth(keybindings, DoubleColumnRowWidth);
            AddToPage(SettingsPage.Controls, keybindings, 0, 0f, RowGap);
            UnifyToggleRow(panel.Find("ToggleSprint"), DoubleColumnRowWidth, 210f);
            AddToPage(SettingsPage.Controls, panel.Find("ToggleSprint"), 0, 0f, RowGap);

            // ---------- 辅助功能（居中两项） ----------
            UnifyToggleRow(panel.Find("ArachniphobiaMode"), DoubleColumnRowWidth, 210f);
            AddToPage(SettingsPage.Accessibility, panel.Find("ArachniphobiaMode"), 0, 0f, RowGap);
            UnifyToggleRow(panel.Find("HeadBobbing"), DoubleColumnRowWidth, 210f);
            AddToPage(SettingsPage.Accessibility, panel.Find("HeadBobbing"), 0, 0f, RowGap);
            // 参考图辅助功能页只有两项，反转屏幕不在本模组页内显示，隐藏避免与分页内容重叠。
            HideRow(panel.Find("InvertScreenOption"));
        }

        /// <summary>
        /// 「麦克风设置」折叠组：只从原版 SettingsPanel 已有的行里挑，绝不造行、绝不搬第三方模组注入的行。
        /// 右栏已经单独摆放的三项（当前输入设备 / 已启用 / 模式）不算折叠内容，
        /// 剩下的原版行里若没有麦克风相关项，该折叠组整体不显示。
        /// 返回是否真的建立了折叠组（供构建明细日志使用）。
        /// </summary>
        private static bool BuildNativeMicFoldGroup(Transform panel, Transform labelSource)
        {
            var members = new List<GameObject>();
            var taken = new List<Transform>();

            Transform micSettings = panel.Find("MicSettings");
            if (micSettings != null)
            {
                // 右栏三项与只用于显示的数值文本已经占用，不能再进折叠组；
                // MicSettings 容器本身也要排除，否则会被整体当成一行收进来。
                taken.Add(micSettings);
                taken.Add(micSettings.Find("ChooseDevice"));
                taken.Add(micSettings.Find("SpeakerButton"));
                taken.Add(micSettings.Find("TalkMode"));
                taken.Add(micSettings.Find("VolumeDisplay"));

                foreach (Transform child in micSettings)
                {
                    if (!IsNativeOptionRow(child) || IsAnyOf(child, taken) || IsRegisteredRow(child))
                    {
                        continue;
                    }

                    members.Add(child.gameObject);
                }
            }

            // 面板直属行里也可能挂着原版麦克风项（不同版本层级不同），按标签文案兜底识别。
            foreach (Transform child in panel)
            {
                if (child == null || !IsNativeOptionRow(child))
                {
                    continue;
                }

                if (IsAnyOf(child, taken) || IsRegisteredRow(child) || members.Contains(child.gameObject))
                {
                    continue;
                }

                // 容器里只要包含已登记的行，就说明它不是一个独立设置行。
                if (ContainsRegisteredRow(child))
                {
                    continue;
                }

                string label = RowText(child);
                if (label != null
                    && (label.IndexOf(MicKeyword, StringComparison.Ordinal) >= 0
                        || label.IndexOf(MicKeywordEn, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    members.Add(child.gameObject);
                }
            }

            if (members.Count == 0)
            {
                LethalMenuUIPlugin.L.LogInfo(
                    "[LethalMenuUI] 原版面板没有额外的麦克风行，按规则跳过「麦克风设置」折叠组（不造行、不引用第三方模组）。");
                return false;
            }

            CreateFoldGroup(labelSource, MicSectionTitle(), members);
            return true;
        }

        /// <summary>原版设置行判定：带 SettingsOption 组件，或「文本 + 可交互控件」这一原版行组合。</summary>
        private static bool IsNativeOptionRow(Transform t)
        {
            if (t == null)
            {
                return false;
            }

            // 本模组自建对象一律排除，避免二次构建时把自己的行收进折叠组。
            if (t.name != null && t.name.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return false;
            }

            if (_root != null && t.IsChildOf(_root))
            {
                return false;
            }

            if (t.GetComponent<SettingsOption>() != null)
            {
                return true;
            }

            return t.GetComponentInChildren<TextMeshProUGUI>(true) != null
                   && t.GetComponentInChildren<Selectable>(true) != null;
        }

        private static bool IsAnyOf(Transform t, List<Transform> list)
        {
            if (t == null)
            {
                return true;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == t)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>该行是否已经被分派到某一页（含本页），已分派的不再重复收进折叠组。</summary>
        private static bool IsRegisteredRow(Transform t)
        {
            if (t == null)
            {
                return true;
            }

            for (int p = 0; p < PageRowList.Length; p++)
            {
                List<SettingRow> rows = PageRowList[p];
                if (rows == null)
                {
                    continue;
                }

                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] != null && rows[i].Rect == t)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>该容器下是否包含已经分派到各页的行（用于排除"容器被误当成一行"）。</summary>
        private static bool ContainsRegisteredRow(Transform t)
        {
            if (t == null)
            {
                return false;
            }

            for (int p = 0; p < PageRowList.Length; p++)
            {
                List<SettingRow> rows = PageRowList[p];
                if (rows == null)
                {
                    continue;
                }

                for (int i = 0; i < rows.Count; i++)
                {
                    Transform rt = rows[i] != null ? rows[i].Rect : null;
                    if (rt != null && rt != t && rt.IsChildOf(t))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string RowText(Transform t)
        {
            TextMeshProUGUI label = FindLabel(t);
            return label == null ? null : label.text;
        }


        private static string MicSectionTitle()
        {
            try
            {
                var cfg = LethalMenuUIPlugin.CfgMicSectionTitle;
                if (cfg != null && !string.IsNullOrEmpty(cfg.Value))
                {
                    return cfg.Value;
                }
            }
            catch (Exception e)
            {
                ThemeUi.LogIfChanged("[LethalMenuUI] 设置页补丁挂载异常已被兜住：" + e.GetType().Name);
            }

            // 没自定义就用默认文案（随 [General] Language 中英切换）。
            return ConfigLocale.IsChinese ? DefaultMicSectionTitleZh : DefaultMicSectionTitleEn;
        }

        /// <summary>
        /// 原生勾选行的行宽各不相同，勾选框的偏移也跟着各异（有的 144，有的 200），
        /// 放在同一列里会显得左右错位。这里统一行宽并把勾选框固定到同一个 x 上。
        /// </summary>
        private static void UnifyToggleRow(Transform row, float width, float checkX)
        {
            if (row == null)
            {
                return;
            }

            var rowRt = row as RectTransform;
            if (rowRt != null)
            {
                rowRt.anchorMin = new Vector2(0.5f, 0.5f);
                rowRt.anchorMax = new Vector2(0.5f, 0.5f);
                rowRt.pivot = new Vector2(0.5f, 0.5f);
                rowRt.sizeDelta = new Vector2(width, rowRt.sizeDelta.y);
            }

            foreach (Transform child in row)
            {
                if (child.name != "Background")
                {
                    continue;
                }

                var rt = child as RectTransform;
                if (rt == null)
                {
                    continue;
                }

                rt.anchorMin = new Vector2(0f, 0.5f);
                rt.anchorMax = new Vector2(0f, 0.5f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.sizeDelta = new Vector2(20f, 20f);
                rt.anchoredPosition = new Vector2(checkX, 0f);
            }
        }

        /// <summary>
        /// 给一行设置显示名称：只改「名称」这一个文字层。
        /// 原版行结构是 名称在 Label2（下拉行）/ Text (2)（勾选行）/ Text (1)（滑条行），
        /// 取值在 Label 或勾选框上：这里绝不动取值对象、也不改行高，避免取值被裁掉或名称丢失。
        /// </summary>
        private static void NameRow(Transform row, string name, Transform alignTo = null)
        {
            if (row == null)
            {
                return;
            }

            TMP_Text target = PickNameText(row);
            if (target == null)
            {
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 行名称跳过：" + row.name + " 没找到可用的名称文字层，保持原样。");
                return;
            }

            string before = target.text;
            target.gameObject.SetActive(true);
            if (target.text != name)
            {
                target.text = name;
            }

            LethalMenuUIPlugin.L.LogInfo(
                "[LethalMenuUI] 行名称：" + row.name + " -> " + name
                + " 对象=" + target.name
                + " 原值=" + (string.IsNullOrEmpty(before) ? "<空>" : before));

            // 勾选行的名称挂在 Text (2) 上，原版把它摆在勾选框右侧，和下拉行的 Label2 左边距差一截，
            // 分页后同一栏里就会「前几行靠左、勾选行右缩」。
            // 这里只先复制文字样式，几何留到布局稳定后按真实屏幕像素闭环校准（本地坐标推算实测完全失真）。
            if (alignTo != null)
            {
                ApplyNameStyle(alignTo, target);
                NameAlignPending.Add(new NameAlignRequest
                {
                    ReferenceRow = alignTo,
                    Row = row,
                    Target = target
                });
            }
        }

        /// <summary>
        /// 复制参考行名称文字的几何与字号/对齐/边距。只动名称层，不动取值层、不改行高。
        /// 位置部分只是给闭环校准一个合理起点，最终左边界由 CalibrateNameAlign 用真实像素量出来对齐。
        /// </summary>
        private static void ApplyNameStyle(Transform referenceRow, TMP_Text target)
        {
            if (referenceRow == null || target == null)
            {
                return;
            }

            TMP_Text reference = PickNameText(referenceRow);
            if (reference == null || reference == target)
            {
                return;
            }

            RectTransform src = reference.rectTransform;
            RectTransform dst = target.rectTransform;
            if (src == null || dst == null)
            {
                return;
            }

            dst.anchorMin = src.anchorMin;
            dst.anchorMax = src.anchorMax;
            dst.pivot = src.pivot;
            dst.sizeDelta = src.sizeDelta;
            dst.anchoredPosition = src.anchoredPosition;
            dst.localScale = Vector3.one;

            target.alignment = reference.alignment;
            target.fontSize = reference.fontSize;
            target.enableAutoSizing = reference.enableAutoSizing;
            target.fontSizeMin = reference.fontSizeMin;
            target.fontSizeMax = reference.fontSizeMax;
            target.margin = reference.margin;
            target.ForceMeshUpdate();
        }

        /// <summary>
        /// 名称左对齐闭环校准：不信任任何本地坐标推算，直接量「参考行名称」与「本行名称」的真实
        /// 屏幕左边界求差，再把差反算回 anchoredPosition，最多迭代 2 次，每次迭代后重新量真实像素。
        /// 日志打印「修正前实测 / delta / 修正后实测」三段真实屏幕像素值。
        /// </summary>
        private static void CalibrateNameAlign(NameAlignRequest request)
        {
            if (request.ReferenceRow == null || request.Row == null || request.Target == null)
            {
                return;
            }

            TMP_Text reference = PickNameText(request.ReferenceRow);
            if (reference == null || reference == request.Target)
            {
                return;
            }

            RectTransform src = reference.rectTransform;
            RectTransform dst = request.Target.rectTransform;
            if (src == null || dst == null)
            {
                return;
            }

            var parentRect = dst.parent as RectTransform;
            if (parentRect == null)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 名称左对齐跳过：" + request.Row.name + " 的名称层没有 RectTransform 父级。");
                return;
            }

            Canvas.ForceUpdateCanvases();

            Canvas canvas = dst.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;

            Vector2 refMin, refMax, curMin, curMax;
            if (!TryScreenRect(src, out refMin, out refMax) || !TryScreenRect(dst, out curMin, out curMax))
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 名称左对齐跳过：" + request.Row.name + " 屏幕矩形换算失败。");
                return;
            }

            float before = curMin.x;
            float firstDelta = refMin.x - curMin.x;
            int passes = 0;

            for (int pass = 0; pass < 2; pass++)
            {
                float delta = refMin.x - curMin.x;
                if (Mathf.Abs(delta) <= 1f)
                {
                    break;
                }

                float yMid = (curMin.y + curMax.y) * 0.5f;
                Vector2 fromScreen = new Vector2(curMin.x, yMid);
                Vector2 toScreen = new Vector2(curMin.x + delta, yMid);

                Vector2 localFrom, localTo;
                float localDelta;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, fromScreen, cam, out localFrom)
                    && RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, toScreen, cam, out localTo))
                {
                    localDelta = localTo.x - localFrom.x;
                }
                else
                {
                    // 兜底：屏幕像素反算本地单位（画布缩放 × 父级 lossyScale）。
                    float pixelPerUnit = Mathf.Abs(dst.lossyScale.x) * (canvas != null ? canvas.scaleFactor : 1f);
                    localDelta = pixelPerUnit > 0.0001f ? delta / pixelPerUnit : delta;
                }

                if (Mathf.Abs(localDelta) < 0.0001f)
                {
                    break;
                }

                dst.anchoredPosition = new Vector2(dst.anchoredPosition.x + localDelta, dst.anchoredPosition.y);
                request.Target.ForceMeshUpdate();
                Canvas.ForceUpdateCanvases();

                if (!TryScreenRect(dst, out curMin, out curMax))
                {
                    break;
                }

                passes++;
            }

            LethalMenuUIPlugin.L.LogInfo(
                "[LethalMenuUI] 名称左对齐：" + request.Row.name + "/" + request.Target.name
                + " 参考=" + request.ReferenceRow.name + "/" + reference.name
                + " 画布=" + (canvas == null ? "<无>" : canvas.renderMode + "/scale=" + canvas.scaleFactor.ToString("F3"))
                + " 修正前实测=" + before.ToString("F1")
                + " 参考实测=" + refMin.x.ToString("F1")
                + " delta=" + firstDelta.ToString("F1")
                + " 修正后实测=" + curMin.x.ToString("F1")
                + " 残差=" + (refMin.x - curMin.x).ToString("F1")
                + " 迭代=" + passes);
        }

        /// <summary>
        /// 挑出「名称」文字层：先按原版命名取，找不到再取不在 Label（取值）上的最长文字。
        /// </summary>
        private static TMP_Text PickNameText(Transform row)
        {
            string[] preferred = { "Label2", "Text (2)", "Text (1)", "Text (TMP)", "Text" };
            for (int i = 0; i < preferred.Length; i++)
            {
                Transform child = row.Find(preferred[i]);
                if (child == null)
                {
                    continue;
                }

                TMP_Text t = child.GetComponent<TMP_Text>();
                if (t != null)
                {
                    return t;
                }
            }

            TMP_Text best = null;
            foreach (TMP_Text t in row.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t == null || t.name == "Label")
                {
                    continue;
                }

                if (best == null || t.text.Length > best.text.Length)
                {
                    best = t;
                }
            }

            return best;
        }

        /// <summary>
        /// 在本版原版面板里找「终端像素化」行：只有面板里真的存在独立行才用，
        /// 找不到就返回 null（不造行、不借用其它行）。
        /// </summary>
        private static Transform FindTerminalPixelRow(Transform panel, params Transform[] used)
        {
            if (panel == null)
            {
                return null;
            }

            foreach (Transform child in panel)
            {
                if (child == null)
                {
                    continue;
                }

                bool skip = false;
                for (int i = 0; i < used.Length; i++)
                {
                    if (used[i] == child)
                    {
                        skip = true;
                        break;
                    }
                }

                if (skip)
                {
                    continue;
                }

                string lower = child.name.ToLowerInvariant();
                if (lower.Contains("terminal"))
                {
                    return child;
                }

                Transform nameT = child.Find("Label2");
                TMP_Text nameText = nameT != null ? nameT.GetComponent<TMP_Text>() : null;
                if (nameText != null && nameText.text != null)
                {
                    string txt = nameText.text.ToLowerInvariant();
                    if (txt.Contains("terminal") || txt.Contains("终端"))
                    {
                        return child;
                    }
                }
            }

            return null;
        }

        private static void CreateFoldGroup(Transform labelSource, string title, List<GameObject> members)
        {
            var group = new FoldGroup { Page = SettingsPage.Audio, Title = title };

            var header = new GameObject(FoldHeaderName, typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = header.GetComponent<RectTransform>();
            rt.SetParent(PageRt(SettingsPage.Audio), false);
            rt.sizeDelta = new Vector2(300f, 30f);

            var image = header.GetComponent<Image>();
            image.color = ThemeUi.Clear;

            var button = header.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = image;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() =>
            {
                group.Expanded = !group.Expanded;
                ApplyFold(group);
                FlushLayout();
            });

            group.HeaderLabel = CloneLabel(labelSource, header.transform);
            if (group.HeaderLabel != null)
            {
                group.HeaderLabel.alignment = TextAlignmentOptions.MidlineLeft;
                group.HeaderLabel.enableAutoSizing = true;
                group.HeaderLabel.color = IdleTabColor;
            }

            group.Header = rt;

            // 标题行与内容容器都按「列内一行」参与布局，列号由 CreateFoldGroup 单点决定，
            // 这样标题和展开内容不可能再被分到两列（之前逐行 AddToPage 时被外部重摆就是这个症状）。
            AddToPage(SettingsPage.Audio, header.transform, 0, 0f, RowGap);

            var body = new GameObject(FoldHeaderName + FoldBodySuffix, typeof(RectTransform));
            var bodyRt = body.GetComponent<RectTransform>();
            bodyRt.SetParent(PageRt(SettingsPage.Audio), false);
            bodyRt.localScale = Vector3.one;
            bodyRt.anchorMin = new Vector2(0.5f, 1f);
            bodyRt.anchorMax = new Vector2(0.5f, 1f);
            bodyRt.pivot = new Vector2(0.5f, 1f);
            bodyRt.sizeDelta = new Vector2(DoubleColumnRowWidth, 0f);
            group.Body = bodyRt;

            float top = 0f;
            foreach (GameObject member in members)
            {
                if (member == null)
                {
                    continue;
                }

                var memberRt = member.transform as RectTransform;
                if (memberRt == null)
                {
                    continue;
                }

                NormalizeRowWidth(member.transform, DoubleColumnRowWidth);
                float height = RowHeight(memberRt);
                group.Members.Add(new FoldMember
                {
                    Rect = memberRt,
                    Top = top,
                    Height = height,
                    Suffix = FoldMemberSuffix(memberRt),
                });
                top += height + FoldMemberGap;
            }

            if (group.Members.Count == 0)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 折叠组「" + title + "」没有可用内容行，跳过内容容器。");
                UnityEngine.Object.Destroy(body);
                group.Body = null;
                ApplyFold(group);
                return;
            }

            bodyRt.sizeDelta = new Vector2(DoubleColumnRowWidth, top - FoldMemberGap);
            AddToPage(SettingsPage.Audio, bodyRt, 0, 0f, RowGap);

            // 根因修正一：成员行退出页内行布局体系。
            // 它们此前作为「页内一行」留在 PageRowList 里，每次 ApplyLayout 都会被重新挂回页根、
            // 按登记的列号（右栏）摆位，于是断言刚拉进折叠组，紧接着的重排又把它拽回右栏。
            int unregistered = UnregisterFoldMembers(group);

            // 根因修正二：同一条提示文案如果在别处还有一份（重复注入或原版重复摆放），
            // 这里把非折叠成员的重复行统一隐藏，同名/同文案只保留折叠组里的那一份。
            int deduped = DedupeFoldRows(group);

            FoldGroupList.Add(group);
            ApplyFold(group);

            LethalMenuUIPlugin.L.LogInfo(
                "[LethalMenuUI] 折叠组成员接管：退出行布局=" + unregistered + " 隐藏重复行=" + deduped);

            LethalMenuUIPlugin.L.LogInfo(
                "[LethalMenuUI] 折叠组已构建：「" + title + "」内容行=" + group.Members.Count
                + "，容器高=" + bodyRt.sizeDelta.y.ToString("0")
                + "，标题列=0，内容容器列=0（同列对齐）");
        }

        private static void ApplyFold(FoldGroup group)
        {
            if (group.HeaderLabel != null)
            {
                string header = (group.Expanded ? "▼ " : "▶ ") + group.Title;
                if (group.HeaderLabel.text != header)
                {
                    group.HeaderLabel.text = header;
                }
            }

            if (group.Body != null && group.Body.gameObject.activeSelf != group.Expanded)
            {
                group.Body.gameObject.SetActive(group.Expanded);
            }

            if (group.Expanded)
            {
                AssertFoldMembers(group);
            }

            MarkLayoutDirty(group.Page);
        }

        /// <summary>
        /// 把折叠组内容按记录好的纵向位置复算一遍。内容行可能被原版重建或其它逻辑按自己的
        /// 坐标重摆（实机表现就是跑到右栏），所以这里每次都把父级与坐标拉回容器内。
        /// </summary>
        private static void AssertFoldMembers(FoldGroup group)
        {
            RectTransform body = group.Body;
            if (body == null)
            {
                return;
            }

            RectTransform pageRt = PageRt(group.Page);
            if (pageRt == null)
            {
                return;
            }

            if (body.parent != pageRt)
            {
                body.SetParent(pageRt, false);
            }

            body.localScale = Vector3.one;

            for (int i = 0; i < group.Members.Count; i++)
            {
                FoldMember member = group.Members[i];
                RectTransform mrt = member.Rect;
                if (mrt == null)
                {
                    continue;
                }

                if (mrt.parent != body)
                {
                    mrt.SetParent(body, false);
                }

                mrt.localScale = Vector3.one;
                mrt.anchorMin = new Vector2(0.5f, 1f);
                mrt.anchorMax = new Vector2(0.5f, 1f);
                mrt.pivot = new Vector2(0.5f, 0.5f);
                mrt.sizeDelta = new Vector2(DoubleColumnRowWidth, member.Height);

                var want = new Vector2(0f, -(member.Top + member.Height * 0.5f));
                if ((mrt.anchoredPosition - want).sqrMagnitude > 0.25f)
                {
                    mrt.anchoredPosition = want;
                }
            }

            // 本地坐标一致并不等于屏幕同列：父级宽度、pivot、相机缩放都可能让同一本地 x
            // 落到另一栏。这里再按屏幕 xMin 对齐一次。
            AlignFoldByScreen(group);
        }

        /// <summary>按屏幕 xMin 判定"同列"：屏幕左边缘一致才算同一列。</summary>
        private const float ScreenAlignTolerance = 1.5f;

        private static bool TryScreenRect(RectTransform rt, out Vector2 min, out Vector2 max)
        {
            min = Vector2.zero;
            max = Vector2.zero;
            if (rt == null)
            {
                return false;
            }

            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);

            Canvas canvas = rt.GetComponentInParent<Canvas>();
            Camera cam = null;
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                cam = canvas.worldCamera;
            }

            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            min = new Vector2(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y));
            max = new Vector2(Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            return true;
        }

        private static float ScreenXMin(RectTransform rt)
        {
            Vector2 min, max;
            return TryScreenRect(rt, out min, out max) ? min.x : 0f;
        }

        /// <summary>把折叠容器与全部成员按屏幕左边缘对齐到标题所在列。</summary>
        private static void AlignFoldByScreen(FoldGroup group)
        {
            RectTransform header = group.Header;
            RectTransform body = group.Body;
            if (header == null || body == null)
            {
                return;
            }

            float headerX = ScreenXMin(header);
            float bodyX = ScreenXMin(body);
            if (Mathf.Abs(bodyX - headerX) > ScreenAlignTolerance)
            {
                float scale = Mathf.Abs(body.lossyScale.x);
                if (scale < 0.0001f)
                {
                    scale = 1f;
                }

                body.anchoredPosition = new Vector2(
                    body.anchoredPosition.x + (headerX - bodyX) / scale,
                    body.anchoredPosition.y);
                bodyX = ScreenXMin(body);
            }

            int fixedCount = 0;
            for (int i = 0; i < group.Members.Count; i++)
            {
                RectTransform mrt = group.Members[i].Rect;
                if (mrt == null)
                {
                    continue;
                }

                float mx = ScreenXMin(mrt);
                if (Mathf.Abs(mx - bodyX) <= ScreenAlignTolerance)
                {
                    continue;
                }

                float scale = Mathf.Abs(mrt.lossyScale.x);
                if (scale < 0.0001f)
                {
                    scale = 1f;
                }

                mrt.anchoredPosition = new Vector2(
                    mrt.anchoredPosition.x + (bodyX - mx) / scale,
                    mrt.anchoredPosition.y);
                fixedCount++;
            }

            if (fixedCount > 0)
            {
                LethalMenuUIPlugin.L.LogInfo(
                    "[LethalMenuUI] 折叠组屏幕校正：" + group.Title + " 校正行数=" + fixedCount
                    + " 标题屏幕xMin=" + headerX.ToString("0") + " 容器屏幕xMin=" + bodyX.ToString("0"));
            }
        }

        /// <summary>该行是否属于某个折叠组的内容容器（含后代），此类行不参与页内行布局。</summary>
        private static bool IsFoldMember(RectTransform rt)
        {
            if (rt == null)
            {
                return false;
            }

            for (int i = 0; i < FoldGroupList.Count; i++)
            {
                FoldGroup group = FoldGroupList[i];
                if (group.Body != null && rt.IsChildOf(group.Body))
                {
                    return true;
                }

                for (int k = 0; k < group.Members.Count; k++)
                {
                    if (group.Members[k].Rect == rt)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>把折叠组成员从页内行布局清单里摘掉，交给折叠组独占管理。</summary>
        private static int UnregisterFoldMembers(FoldGroup group)
        {
            List<SettingRow> rows = PageRows(group.Page);
            if (rows == null)
            {
                return 0;
            }

            int removed = 0;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                RectTransform rt = rows[i].Rect;
                bool isMember = false;
                if (rt != null)
                {
                    for (int k = 0; k < group.Members.Count; k++)
                    {
                        if (group.Members[k].Rect == rt)
                        {
                            isMember = true;
                            break;
                        }
                    }
                }

                if (isMember)
                {
                    rows.RemoveAt(i);
                    removed++;
                }
            }

            return removed;
        }

        /// <summary>成员行标识：优先用去掉本模组前缀后的名字，原版行直接用原名。</summary>
        private static string FoldMemberSuffix(RectTransform rt)
        {
            if (rt == null || string.IsNullOrEmpty(rt.name))
            {
                return null;
            }

            return rt.name.StartsWith(Prefix, StringComparison.Ordinal) ? rt.name.Substring(Prefix.Length) : rt.name;
        }

        /// <summary>
        /// 同一句提示文案若在折叠组之外还有一份（重复摆放或重复构建），只保留折叠组里的那一份。
        /// 判定依据是行的标签文案，不再依赖任何第三方模组的命名约定；
        /// 已经分派到各页的行（PageRowList 里登记的）一律不参与，避免误隐藏正常设置行。
        /// </summary>
        private static int DedupeFoldRows(FoldGroup group)
        {
            if (group == null || group.Body == null || _root == null)
            {
                return 0;
            }

            int hidden = 0;
            for (int i = 0; i < group.Members.Count; i++)
            {
                RectTransform member = group.Members[i].Rect;
                if (member == null || !member.IsChildOf(group.Body))
                {
                    continue;
                }

                string text = RowText(member);
                if (string.IsNullOrEmpty(text))
                {
                    continue;
                }

                foreach (Transform t in _root.GetComponentsInChildren<Transform>(true))
                {
                    var rt = t as RectTransform;
                    if (rt == null || rt == member)
                    {
                        continue;
                    }

                    if (rt.IsChildOf(group.Body))
                    {
                        continue;
                    }

                    // 自建对象（标题、页容器、折叠标题）不参与去重。
                    if (rt.name != null && rt.name.StartsWith(Prefix, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!rt.gameObject.activeSelf || IsRegisteredRow(rt))
                    {
                        continue;
                    }

                    string other = RowText(rt);
                    if (other == null || other != text)
                    {
                        continue;
                    }

                    rt.gameObject.SetActive(false);
                    hidden++;
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 重复行隐藏：" + text + " 路径=" + PathOf(rt));
                }
            }

            return hidden;
        }

        /// <summary>定期复查：成员对象被销毁时剔除登记，再对展开的折叠组复算一次位置。</summary>
        private static int ReclaimFoldRows()
        {
            if (FoldGroupList.Count == 0 || _root == null)
            {
                return 0;
            }

            int changed = 0;
            for (int i = 0; i < FoldGroupList.Count; i++)
            {
                FoldGroup group = FoldGroupList[i];
                if (group.Body == null)
                {
                    continue;
                }

                int before = group.Members.Count;
                group.Members.RemoveAll(m => m == null || m.Rect == null);
                if (group.Members.Count != before)
                {
                    changed += before - group.Members.Count;
                    LethalMenuUIPlugin.L.LogInfo(
                        "[LethalMenuUI] 折叠组成员已失效剔除：「" + group.Title + "」剩余 " + group.Members.Count + " 行");
                }

                if (group.Expanded)
                {
                    AssertFoldMembers(group);
                }

                changed += DedupeFoldRows(group);
            }

            return changed;
        }

        /// <summary>
        /// 一次性输出折叠组的「屏幕几何」：父级链、rect 屏幕 xMin/xMax/宽、世界坐标。
        /// 本地坐标相同并不代表屏幕同列，定位"标题在左栏、成员在右栏"必须看屏幕数据。
        /// 延后若干帧再打，等画布完成首次布局，避免读到构建期未刷新的矩形。
        /// </summary>
        private static void LogFoldGeometry()
        {
            if (_foldGeometryLogged || FoldGroupList.Count == 0)
            {
                return;
            }

            _foldGeometryFrames++;
            if (_foldGeometryFrames < FoldGeometryDelayFrames)
            {
                return;
            }

            _foldGeometryLogged = true;
            for (int i = 0; i < FoldGroupList.Count; i++)
            {
                FoldGroup group = FoldGroupList[i];
                if (group.Header == null || group.Body == null)
                {
                    continue;
                }

                var text = new System.Text.StringBuilder();
                text.Append("[LethalMenuUI] 折叠组屏幕几何：").Append(group.Title)
                    .Append(" 标题x=").Append(group.Header.anchoredPosition.x.ToString("0.0"))
                    .Append(" 容器x=").Append(group.Body.anchoredPosition.x.ToString("0.0"))
                    .Append(" 容器激活=").Append(group.Body.gameObject.activeSelf)
                    .Append(" 内容行=").Append(group.Members.Count)
                    .Append(" 标题[").Append(ScreenRectText(group.Header)).Append("]")
                    .Append(" 容器[").Append(ScreenRectText(group.Body)).Append("]")
                    .Append(" 标题父链=").Append(ParentChain(group.Header));

                for (int k = 0; k < group.Members.Count; k++)
                {
                    RectTransform mrt = group.Members[k].Rect;
                    if (mrt == null)
                    {
                        text.Append(" | ").Append(group.Members[k].Suffix).Append("=对象已丢失");
                        continue;
                    }

                    text.Append(" | ").Append(mrt.name)
                        .Append(" 本地x=").Append(mrt.anchoredPosition.x.ToString("0.0"))
                        .Append(" 本地y=").Append(mrt.anchoredPosition.y.ToString("0.0"))
                        .Append(" [").Append(ScreenRectText(mrt)).Append("]")
                        .Append(" 世界=").Append(WorldText(mrt))
                        .Append(" 父链=").Append(ParentChain(mrt));
                }

                LethalMenuUIPlugin.L.LogInfo(text.ToString());
            }
        }

        private static string ScreenRectText(RectTransform rt)
        {
            Vector2 min, max;
            if (!TryScreenRect(rt, out min, out max))
            {
                return "无";
            }

            return "屏幕xMin=" + min.x.ToString("0") + " 屏幕xMax=" + max.x.ToString("0")
                + " 屏宽=" + (max.x - min.x).ToString("0")
                + " 屏幕yMin=" + min.y.ToString("0") + " 屏幕yMax=" + max.y.ToString("0");
        }

        private static string WorldText(RectTransform rt)
        {
            if (rt == null)
            {
                return "无";
            }

            Vector3 p = rt.position;
            return "(" + p.x.ToString("0.0") + "," + p.y.ToString("0.0") + ")";
        }

        /// <summary>父级链完整路径，用于发现成员被挂到了另一栏的父级下。</summary>
        private static string ParentChain(Transform t)
        {
            if (t == null)
            {
                return "null";
            }

            var sb = new System.Text.StringBuilder();
            Transform cur = t;
            int guard = 0;
            while (cur != null && guard < 12)
            {
                if (sb.Length > 0)
                {
                    sb.Append(" < ");
                }

                sb.Append(cur.name);
                cur = cur.parent;
                guard++;
            }

            return sb.ToString();
        }

        /// <summary>Tick 内的折叠组漂移自愈：别的模组把行搬走或折叠态被改动时立即恢复。</summary>
        private static void VerifyFolds()
        {
            if (FoldGroupList.Count == 0)
            {
                return;
            }

            bool dirty = false;

            // 外部模组可能在我们之后重排/重建这些行，周期性重新认领并清掉重复行。
            _foldReclaimFrames++;
            if (_foldReclaimFrames >= FoldReclaimIntervalFrames)
            {
                _foldReclaimFrames = 0;
                if (ReclaimFoldRows() > 0)
                {
                    dirty = true;
                }
            }

            for (int i = 0; i < FoldGroupList.Count; i++)
            {
                FoldGroup group = FoldGroupList[i];
                if (group.Body == null)
                {
                    continue;
                }

                if (group.Body.gameObject.activeSelf != group.Expanded)
                {
                    ApplyFold(group);
                    dirty = true;
                    continue;
                }

                if (!group.Expanded)
                {
                    continue;
                }

                if (FoldDrifted(group))
                {
                    AssertFoldMembers(group);
                    MarkLayoutDirty(group.Page);
                    dirty = true;
                }
            }

            if (dirty)
            {
                FlushLayout();
            }
        }

        private static bool FoldDrifted(FoldGroup group)
        {
            RectTransform body = group.Body;
            RectTransform pageRt = PageRt(group.Page);
            if (body == null || pageRt == null)
            {
                return false;
            }

            if (body.parent != pageRt)
            {
                return true;
            }

            if (group.Header != null && Mathf.Abs(body.anchoredPosition.x - group.Header.anchoredPosition.x) > 0.5f)
            {
                return true;
            }

            for (int i = 0; i < group.Members.Count; i++)
            {
                FoldMember member = group.Members[i];
                RectTransform mrt = member.Rect;
                if (mrt == null)
                {
                    continue;
                }

                if (mrt.parent != body)
                {
                    return true;
                }

                var want = new Vector2(0f, -(member.Top + member.Height * 0.5f));
                if ((mrt.anchoredPosition - want).sqrMagnitude > 0.25f)
                {
                    return true;
                }
            }

            // 屏幕层面再判定一次：本地坐标一致但屏幕 xMin 分叉，实机上就是"标题在左栏、成员在右栏"。
            if (group.Header == null)
            {
                return false;
            }

            float headerScreen = ScreenXMin(group.Header);
            float bodyScreen = ScreenXMin(body);
            if (Mathf.Abs(bodyScreen - headerScreen) > ScreenAlignTolerance)
            {
                return true;
            }

            for (int i = 0; i < group.Members.Count; i++)
            {
                RectTransform mrt = group.Members[i].Rect;
                if (mrt == null)
                {
                    continue;
                }

                if (Mathf.Abs(ScreenXMin(mrt) - bodyScreen) > ScreenAlignTolerance)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>行高取值与 AddToPage 一致：优先 sizeDelta，其次 rect，最后回退 56。</summary>
        private static float RowHeight(RectTransform rt)
        {
            if (rt == null)
            {
                return 56f;
            }

            float height = rt.sizeDelta.y;
            if (height <= 1f)
            {
                height = rt.rect.height;
            }

            if (height <= 1f)
            {
                height = 56f;
            }

            return height;
        }

        /// <summary>
        /// 底部三按钮：默认米白底深字，悬停金色底白字，与顶部标签共用同一套配色、字号与直角色块。
        /// </summary>
        private static void SetupBottomBar(Transform panel)
        {
            // 三个按钮以底栏中心为对称轴等距排布，间距与宽度都用常量统一，保证等距且垂直居中一致。
            // 底部按钮文字随 [General] Language 走：默认 English 显示英文，Chinese 显示中文。
            string[] bottomTitles = ConfigLocale.IsChinese
                ? new[] { "返回", "确认更改", "恢复全部设置" }
                : new[] { "Back", "Confirm changes", "Reset all to default" };

            MoveBottomButton(panel, "BackButton", -BottomButtonSpacing, 0, bottomTitles[0]);
            MoveBottomButton(panel, "Confirm", 0f, 1, bottomTitles[1]);
            MoveBottomButton(panel, "SetToDefault", BottomButtonSpacing, 2, bottomTitles[2]);
        }

        private static void MoveBottomButton(Transform panel, string name, float x, int index, string title)
        {
            Transform source = panel.Find(name);
            if (source == null)
            {
                return;
            }

            var rt = source as RectTransform;
            if (rt == null)
            {
                return;
            }

            rt.SetParent(_bottomBar, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.localScale = Vector3.one;
            // 高度与宽度统一常量：底栏高 40，按钮铺满底栏高度，以底栏中心为垂直基准 → 三按钮垂直居中一致。
            rt.sizeDelta = new Vector2(BottomButtonWidth, BottomButtonHeight);
            rt.anchoredPosition = new Vector2(x, 0f);

            foreach (Transform child in source)
            {
                var image = child.GetComponent<Image>();
                if (image == null)
                {
                    continue;
                }

                var imageRt = child as RectTransform;
                if (imageRt == null)
                {
                    continue;
                }

                imageRt.anchorMin = new Vector2(0.5f, 0.5f);
                imageRt.anchorMax = new Vector2(0.5f, 0.5f);
                imageRt.pivot = new Vector2(0.5f, 0.5f);
                imageRt.sizeDelta = new Vector2(240f, 40f);
                imageRt.anchoredPosition = Vector2.zero;
            }

            // 模板文字先取样（字体、字号、材质），随后整层压掉：模板文字是橙色、顶点色改不动，
            // 顶部标签当年就是被这层橙色卡住才改成自建 TMP 的，这里沿用同一套做法。
            TextMeshProUGUI templateLabel = FindLabel(source);
            TMP_FontAsset fontAsset = templateLabel != null ? templateLabel.font : null;
            float templateFontSize = templateLabel != null ? templateLabel.fontSize : 18f;
            Material templateMaterial = templateLabel != null ? templateLabel.fontSharedMaterial : null;

            var option = source.GetComponent<SettingsOption>();
            if (option != null && templateLabel != null)
            {
                // 仍然把模板文字登记给 SettingsOption，保持原版设置项内部引用完整。
                option.textElement = templateLabel;
            }

            // 自建底图：与顶部标签同款直角色块，不含 sprite、无描边，四角天然是直角。
            var bgObj = new GameObject(BottomName + "_Bg_" + name, typeof(RectTransform), typeof(Image));
            var bgRt = bgObj.GetComponent<RectTransform>();
            bgRt.SetParent(source, false);
            bgRt.SetAsFirstSibling();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            bgRt.localScale = Vector3.one;

            var bgImage = bgObj.GetComponent<Image>();
            bgImage.sprite = null;
            bgImage.type = Image.Type.Simple;
            // 热区唯一化：点击命中的只有这块自建底图，事件照旧冒泡给原按钮的 Button，
            // 原有点击逻辑（返回 / 确认更改 / 恢复默认）完全不用改。
            bgImage.raycastTarget = true;
            // 底部按钮恢复裸字画风：底图透明只留热区，视觉上没有矩形色块。
            bgImage.color = TabTransparentColor;

            foreach (Image img in source.GetComponentsInChildren<Image>(true))
            {
                if (img != bgImage)
                {
                    img.raycastTarget = false;
                }
            }

            foreach (RawImage raw in source.GetComponentsInChildren<RawImage>(true))
            {
                raw.raycastTarget = false;
            }

            foreach (Graphic g in source.GetComponentsInChildren<Graphic>(true))
            {
                if (g == null || g == bgImage || g is TMP_Text || g is Text)
                {
                    continue;
                }

                g.raycastTarget = false;
            }

            var hiddenTexts = new List<TMP_Text>();
            foreach (TMP_Text t in source.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t == null || t.gameObject == source.gameObject)
                {
                    continue;
                }

                t.color = ThemeUi.WithAlpha(t.color, 0f);
                if (t.gameObject.activeSelf)
                {
                    t.gameObject.SetActive(false);
                }

                hiddenTexts.Add(t);
            }

            foreach (Text t in source.GetComponentsInChildren<Text>(true))
            {
                if (t != null && t.gameObject != source.gameObject)
                {
                    t.gameObject.SetActive(false);
                }
            }

            BottomBgArr[index] = bgImage;
            BottomTemplateTexts[index] = hiddenTexts;

            if (templateLabel == null)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 底部按钮 " + name + " 找不到模板文字，仅套用底块。");
                return;
            }

            var labelObj = new GameObject(BottomName + "_Label_" + name, typeof(RectTransform));
            var labelRt = labelObj.GetComponent<RectTransform>();
            labelRt.SetParent(source, false);
            labelRt.SetAsLastSibling();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = new Vector2(6f, 0f);
            labelRt.offsetMax = new Vector2(-6f, 0f);
            labelRt.localScale = Vector3.one;

            TextMeshProUGUI label = labelObj.AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
            label.richText = false;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.alignment = TextAlignmentOptions.Center;
            // 字号策略与顶部标签一致：原样沿用模板。旧实现把下限压到 8、上限钉在模板字号，
            // 等于替原版重新定义了字号区间，中文字形会被缩放出不同笔画粗细。
            label.enableAutoSizing = templateLabel != null ? templateLabel.enableAutoSizing : false;
            label.fontSizeMin = templateLabel != null ? templateLabel.fontSizeMin : 8f;
            label.fontSizeMax = templateLabel != null ? templateLabel.fontSizeMax : (templateFontSize > 0f ? templateFontSize : 20f);
            label.fontSize = templateFontSize > 0f ? templateFontSize : 20f;

            if (fontAsset == null)
            {
                fontAsset = TMP_Settings.defaultFontAsset;
            }

            if (fontAsset != null)
            {
                label.font = fontAsset;
            }

            // 材质同顶部标签：shared 造实例 → _FaceColor 归白 → 挂回 shared，
            // 否则模板材质里的橙色继续压在顶点色上面。
            Material matSource = templateMaterial != null ? templateMaterial : (fontAsset != null ? fontAsset.material : null);
            if (matSource != null)
            {
                var matInstance = new Material(matSource);
                matInstance.name = matSource.name + "_LethalMenuUIBottomText";
                if (matInstance.HasProperty("_FaceColor"))
                {
                    matInstance.SetColor("_FaceColor", Color.white);
                }

                label.fontSharedMaterial = matInstance;
            }

            label.text = title;
            label.color = ThemeUi.Vanilla ? VanillaTextColor(templateLabel) : TabActiveTextColor;
            BottomLabelArr[index] = label;

            var skin = source.gameObject.AddComponent<BottomButtonSkin>();
            skin.Bind(bgImage, label, hiddenTexts, TabTransparentColor, TabTransparentColor, TabActiveTextColor, TabActiveTextColor);

            LethalMenuUIPlugin.L.LogInfo(
                "[LethalMenuUI] 底部按钮接管：" + name
                + " 位置=" + x.ToString("F0")
                + " 尺寸=240x40"
                + " 自建底图=" + bgObj.name
                + " 自建文字=" + labelObj.name
                + " 文字=" + title
                + " 字色=" + ColorText(label.color)
                + " 字体=" + (fontAsset != null ? fontAsset.name : "<无>")
                + " 模板文字已隐藏=" + hiddenTexts.Count);
        }

        private static SettingRow AddToPage(SettingsPage page, Transform target, int column, float extraTop, float gapAfter)
        {
            if (target == null)
            {
                return null;
            }

            var rt = target as RectTransform;
            if (rt == null)
            {
                return null;
            }

            rt.SetParent(PageRt(page), false);
            rt.localScale = Vector3.one;

            // 部分原生行的 sizeDelta.y 为 0（高度由锚点拉伸决定），这里回退到实测高度，
            // 否则行距累加会算成 0，整列行重叠。
            float height = rt.sizeDelta.y;
            if (height <= 1f)
            {
                height = rt.rect.height;
            }

            if (height <= 1f)
            {
                height = 56f;
            }

            var row = new SettingRow
            {
                Rect = rt,
                Page = page,
                Column = column,
                ExtraTop = extraTop,
                GapAfter = gapAfter,
                Size = new Vector2(rt.sizeDelta.x, height)
            };

            PageRows(page).Add(row);
            MarkLayoutDirty(page);
            return row;
        }

        /// <summary>标记该页需要重排，由 FlushLayout 统一消费，避免每加一行就整页重排。</summary>
        private static void MarkLayoutDirty(SettingsPage page)
        {
            PageDirty[(int)page] = true;
        }

        private static void FlushLayout()
        {
            for (int i = 0; i < PageDirty.Length; i++)
            {
                if (!PageDirty[i])
                {
                    continue;
                }

                PageDirty[i] = false;
                LayoutRows(AllPages[i]);
            }
        }

        private static void LayoutRows(SettingsPage page)
        {
            if (PageRt(page) == null || PageRows(page) == null)
            {
                return;
            }

            // 跑两遍：第一遍把行摆到页内，第二遍在稳定坐标上重新测量后微调间距。
            // 避免首次从原生父级换父时读到旧坐标导致间距算错。
            ApplyLayout(page);
            ApplyLayout(page);
        }

        /// <summary>控制/辅助页走居中单栏，音频/图像页走左右双栏。</summary>
        private static bool IsSingleColumn(SettingsPage page)
        {
            return page == SettingsPage.Controls || page == SettingsPage.Accessibility;
        }

        /// <summary>
        /// 双栏列中心：默认 215，内容区变窄时按「半宽 - 行宽一半 - 中缝」收缩，保证行不越出内容区。
        /// </summary>
        private static float ColumnOffset(float contentWidth)
        {
            if (contentWidth <= 1f)
            {
                return MaxColumnOffset;
            }

            float limit = (contentWidth * 0.5f) - (DoubleColumnRowWidth * 0.5f) - 12f;
            if (limit < 0f)
            {
                // 内容区比两列行宽之和还窄时，退化成贴合边缘，绝不越界。
                limit = 0f;
            }

            return Mathf.Min(MaxColumnOffset, limit);
        }

        private static void ApplyLayout(SettingsPage page)
        {
            float usedLeft = 0f;
            float usedRight = 0f;
            bool single = IsSingleColumn(page);
            float colX = single ? 0f : ColumnOffset(_content != null ? _content.rect.width : 0f);

            // 整页内容相对上下留白均衡：先把本页的总高与可用高对齐，算出一个整体下沉量，
            // 之后每行都加同一个 shiftY，行距/列中心都不受影响。
            // 注意：行锚点在页顶、锚距向下为负，所以下沉一定要取负号，否则内容会被顶出内容区上边。
            float shiftY = -PageShiftY[(int)page];

            RectTransform pageRt = PageRt(page);
            List<SettingRow> rows = PageRows(page);
            for (int i = 0; i < rows.Count; i++)
            {
                SettingRow row = rows[i];
                if (row.Rect == null || !row.Rect.gameObject.activeSelf)
                {
                    continue;
                }

                // 折叠组成员不参与页内行布局：它们的父级与坐标由折叠组自己管，
                // 一旦被这里重新挂回页根并按列号摆位，就会跑到另一栏（实机症状）。
                if (IsFoldMember(row.Rect))
                {
                    continue;
                }

                // 行必须挂在本页根的下面，否则外部模组一旦改父，坐标就会跑到别的列上去。
                if (pageRt != null && row.Rect.parent != pageRt)
                {
                    row.Rect.SetParent(pageRt, false);
                }

                MeasureOverflow(row);

                row.Rect.localScale = Vector3.one;
                row.Rect.anchorMin = new Vector2(0.5f, 1f);
                row.Rect.anchorMax = new Vector2(0.5f, 1f);
                row.Rect.pivot = new Vector2(0.5f, 0.5f);

                int column = single ? 0 : row.Column;
                float height = row.Size.y;
                float top = (column == 0 ? usedLeft : usedRight) + row.ExtraTop;
                float centerY = shiftY - (top + row.ReserveTop + (height * 0.5f));
                row.Rect.anchoredPosition = new Vector2(column == 0 ? -colX : colX, centerY);

                float next = top + row.ReserveTop + height + row.ReserveBottom + row.GapAfter;
                if (column == 0)
                {
                    usedLeft = next;
                }
                else
                {
                    usedRight = next;
                }
            }

            // 本页第一次排完就定版整体下沉量：让内容块在内容区里上下留白相等，之后不再重算（避免抖动）。
            if (!PageShiftDone[(int)page] && pageRt != null)
            {
                float totalHeight = Mathf.Max(usedLeft, usedRight);
                float availHeight = pageRt.rect.height;
                if (availHeight > 1f && totalHeight > 1f)
                {
                    PageShiftY[(int)page] = Mathf.Max(0f, (availHeight - totalHeight) * 0.5f);
                    PageShiftDone[(int)page] = true;
                }
            }

            if (!_rowGeometryDumped && page == _current)
            {
                _rowGeometryDumped = true;
                DumpRowGeometry(page, usedLeft, usedRight, shiftY);
            }
        }

        /// <summary>
        /// 行内滑块轨道统一宽度：四页里只要出现 Slider，就把它的轨道宽度收到同一个定值，
        /// 只改宽度（保留原生锚点与左边缘），不动 min/max/value，也不改拖动逻辑。
        /// </summary>
        private static void UnifySliderTracks()
        {
            int fixedCount = 0;
            for (int i = 0; i < AllPages.Length; i++)
            {
                RectTransform pageRt = PageRt(AllPages[i]);
                if (pageRt == null)
                {
                    continue;
                }

                foreach (Slider slider in pageRt.GetComponentsInChildren<Slider>(true))
                {
                    if (slider == null)
                    {
                        continue;
                    }

                    var srt = slider.transform as RectTransform;
                    if (srt == null || srt.sizeDelta.x <= 1f)
                    {
                        continue;
                    }

                    if (Mathf.Abs(srt.sizeDelta.x - SliderTrackWidth) < 0.05f)
                    {
                        continue;
                    }

                    srt.sizeDelta = new Vector2(SliderTrackWidth, srt.sizeDelta.y);
                    fixedCount++;
                }
            }

            if (fixedCount > 0)
            {
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 滑块轨道统一宽度：" + SliderTrackWidth.ToString("F1")
                    + " 本次修正控件数=" + fixedCount);
            }
        }

        /// <summary>
        /// 四页行几何普查：用本地坐标统计每行高度、名称文字相对行中心的偏移与滑块宽度，
        /// 只读不改。本地量值不受页是否激活影响，因此四页都能一次打全，用于核对
        /// 「行距是否统一」「名称与控件基线是否一致」「滑块宽度是否统一」。
        /// </summary>
        private static void DumpAllRowsGeometry()
        {
            if (_allRowsGeometryDumped)
            {
                return;
            }

            _allRowsGeometryDumped = true;
            try
            {
                for (int i = 0; i < AllPages.Length; i++)
                {
                    SettingsPage page = AllPages[i];
                    RectTransform pageRt = PageRt(page);
                    List<SettingRow> rows = PageRows(page);
                    if (pageRt == null || rows == null || rows.Count == 0)
                    {
                        continue;
                    }

                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 全页几何 页=" + page
                        + " 行数=" + rows.Count
                        + " 页高=" + pageRt.rect.height.ToString("F1")
                        + " 列模式=" + (IsSingleColumn(page) ? "单栏居中" : "双栏")
                        + " 下沉=" + PageShiftY[i].ToString("F1"));

                    for (int r = 0; r < rows.Count; r++)
                    {
                        SettingRow row = rows[r];
                        if (row.Rect == null)
                        {
                            continue;
                        }

                        var line = new System.Text.StringBuilder();
                        line.Append("  行").Append(r)
                            .Append(" 列=").Append(row.Column)
                            .Append(" 高=").Append(row.Rect.sizeDelta.y.ToString("F1"))
                            .Append(" 宽=").Append(row.Rect.sizeDelta.x.ToString("F1"))
                            .Append(" x=").Append(row.Rect.anchoredPosition.x.ToString("F1"))
                            .Append(" y=").Append(row.Rect.anchoredPosition.y.ToString("F1"));

                        TMP_Text nameText = PickNameText(row.Rect);
                        if (nameText != null)
                        {
                            line.Append(" 名[").Append(nameText.text)
                                .Append(" 宽=").Append(nameText.rectTransform.sizeDelta.x.ToString("F1"))
                                .Append(" 局部y=").Append(nameText.rectTransform.localPosition.y.ToString("F1"))
                                .Append(']');
                        }

                        foreach (Transform child in row.Rect)
                        {
                            var crt = child as RectTransform;
                            if (crt == null)
                            {
                                continue;
                            }

                            var slider = child.GetComponent<Slider>();
                            if (slider == null)
                            {
                                continue;
                            }

                            line.Append(" 滑块[宽=").Append(crt.sizeDelta.x.ToString("F1"))
                                .Append(" 高=").Append(crt.sizeDelta.y.ToString("F1"))
                                .Append(" x=").Append(crt.anchoredPosition.x.ToString("F1"))
                                .Append(" 局部y=").Append(crt.localPosition.y.ToString("F1"))
                                .Append(']');
                        }

                        LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI]" + line);
                    }
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 全页几何普查异常：" + e.Message);
            }
        }

        /// <summary>
        /// 行几何普查：把每页栏高、下沉量、每行的名称文字尺寸与子控件相对行中心的偏移打到日志，
        /// 用于判断「名称与取值基线是否对齐」「滑块宽度是否一致」，只读不改任何坐标。
        /// </summary>
        private static void DumpRowGeometry(SettingsPage page, float usedLeft, float usedRight, float shiftY)
        {
            try
            {
                RectTransform pageRt = PageRt(page);
                var head = new System.Text.StringBuilder();
                head.Append("页=").Append(page)
                    .Append(" 左栏高=").Append(usedLeft.ToString("F1"))
                    .Append(" 右栏高=").Append(usedRight.ToString("F1"))
                    .Append(" 下沉=").Append(shiftY.ToString("F1"));
                if (pageRt != null)
                {
                    head.Append(" 内容区高=").Append(pageRt.rect.height.ToString("F1"))
                        .Append(" 内容区宽=").Append(pageRt.rect.width.ToString("F1"));
                }

                if (_content != null)
                {
                    head.Append(" 内容Rect=").Append(_content.rect.height.ToString("F1"));
                }

                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 行几何 " + head);

                List<SettingRow> rows = PageRows(page);
                for (int i = 0; i < rows.Count; i++)
                {
                    SettingRow row = rows[i];
                    if (row.Rect == null || !row.Rect.gameObject.activeSelf)
                    {
                        continue;
                    }

                    float scaleY = Mathf.Abs(row.Rect.lossyScale.y);
                    if (scaleY < 0.0001f)
                    {
                        scaleY = 1f;
                    }

                    row.Rect.GetWorldCorners(CornerBuffer);
                    float rowCenterWorld = (CornerBuffer[0].y + CornerBuffer[2].y) * 0.5f;

                    var line = new System.Text.StringBuilder();
                    line.Append("  行").Append(i)
                        .Append(" 列=").Append(row.Column)
                        .Append(" 尺寸=").Append(row.Size.x.ToString("F1")).Append('x').Append(row.Size.y.ToString("F1"))
                        .Append(" pos=").Append(row.Rect.anchoredPosition.x.ToString("F1"))
                        .Append(',').Append(row.Rect.anchoredPosition.y.ToString("F1"));

                    TMP_Text nameText = PickNameText(row.Rect);
                    if (nameText != null)
                    {
                        var nrt = nameText.rectTransform;
                        nrt.GetWorldCorners(CornerBuffer);
                        float nameCenter = (CornerBuffer[0].y + CornerBuffer[2].y) * 0.5f;
                        line.Append(" 名[").Append(nameText.text)
                            .Append(" 宽=").Append(nrt.sizeDelta.x.ToString("F1"))
                            .Append(" 高=").Append(nrt.sizeDelta.y.ToString("F1"))
                            .Append(" 字号=").Append(nameText.fontSize.ToString("F1"))
                            .Append(" dy=").Append(((nameCenter - rowCenterWorld) / scaleY).ToString("F1"))
                            .Append(']');
                    }

                    foreach (Transform child in row.Rect)
                    {
                        var crt = child as RectTransform;
                        if (crt == null || !crt.gameObject.activeInHierarchy)
                        {
                            continue;
                        }

                        crt.GetWorldCorners(CornerBuffer);
                        float childCenter = (CornerBuffer[0].y + CornerBuffer[2].y) * 0.5f;
                        var slider = child.GetComponent<Slider>();
                        line.Append(" <").Append(child.name)
                            .Append(" 宽=").Append(crt.sizeDelta.x.ToString("F1"))
                            .Append(" 高=").Append(crt.sizeDelta.y.ToString("F1"))
                            .Append(" dy=").Append(((childCenter - rowCenterWorld) / scaleY).ToString("F1"));
                        if (slider != null)
                        {
                            line.Append(" 滑块");
                        }

                        line.Append('>');
                    }

                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI]" + line);
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 行几何普查异常：" + e.Message);
            }
        }

        /// <summary>
        /// 实测行内内容相对行矩形的上下溢出量：原生行把标题排在行上方，
        /// 若直接按 sizeDelta 累加，标题会压到上一行，因此把溢出量计入行间距。
        /// </summary>
        private static void MeasureOverflow(SettingRow row)
        {
            row.ReserveTop = 0f;
            row.ReserveBottom = 0f;
            RectTransform rt = row.Rect;
            if (rt == null || rt.childCount == 0)
            {
                return;
            }

            float scaleY = Mathf.Abs(rt.lossyScale.y);
            if (scaleY < 0.0001f)
            {
                scaleY = 1f;
            }

            var corners = CornerBuffer;
            rt.GetWorldCorners(corners);
            float rowTop = corners[2].y;
            float rowBottom = corners[0].y;

            bool has = false;
            float contentTop = rowTop;
            float contentBottom = rowBottom;
            foreach (Transform child in rt)
            {
                var crt = child as RectTransform;
                if (crt == null || !crt.gameObject.activeInHierarchy)
                {
                    continue;
                }

                crt.GetWorldCorners(corners);
                if (!has)
                {
                    contentTop = corners[2].y;
                    contentBottom = corners[0].y;
                    has = true;
                }
                else
                {
                    contentTop = Mathf.Max(contentTop, corners[2].y);
                    contentBottom = Mathf.Min(contentBottom, corners[0].y);
                }
            }

            if (!has)
            {
                return;
            }

            row.ReserveTop = Mathf.Max(0f, (contentTop - rowTop) / scaleY) + 4f;
            row.ReserveBottom = Mathf.Max(0f, (rowBottom - contentBottom) / scaleY) + 2f;
        }

        private static void SetSize(Transform target, float width, float height)
        {
            var rt = target as RectTransform;
            if (rt == null)
            {
                return;
            }

            rt.sizeDelta = new Vector2(width, height);
        }

        /// <summary>只统一行宽，保留原生行高，避免左右两列的控件左右边缘参差不齐。</summary>
        private static void NormalizeRowWidth(Transform row, float width)
        {
            var rt = row as RectTransform;
            if (rt == null)
            {
                return;
            }

            rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
        }

        /// <summary>把不进入本模组分页的原版行连同其背景一起隐藏，避免它留在原面板上与分页内容重叠。</summary>
        private static void HideRow(Transform row)
        {
            if (row == null)
            {
                return;
            }

            row.gameObject.SetActive(false);
        }

        private static void HideFaintText(Transform row)
        {
            if (row == null)
            {
                return;
            }

            foreach (TextMeshProUGUI text in row.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (text.color.a < 0.5f)
                {
                    text.gameObject.SetActive(false);
                }
            }
        }

        private static GameObject CloneClean(Transform template, Transform parent, string name)
        {
            GameObject go = UnityEngine.Object.Instantiate(template.gameObject, parent);
            go.name = name;
            go.SetActive(true);
            go.transform.localScale = Vector3.one;

            foreach (var component in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (component == null)
                {
                    continue;
                }

                if (component is TextMeshProUGUI)
                {
                    continue;
                }

                // 保留所有 UnityEngine 自带 UI 组件（Button / Slider / Toggle / Image 等），
                // 只清掉游戏自定义脚本，避免克隆后滑条、背景被一起删掉而变成"空行"。
                if (component is UnityEngine.UI.Selectable || component is UnityEngine.UI.Graphic)
                {
                    continue;
                }

                string ns = component.GetType().Namespace;
                if (ns != null && ns.StartsWith("UnityEngine"))
                {
                    continue;
                }

                UnityEngine.Object.DestroyImmediate(component);
            }

            return go;
        }

        private static TextMeshProUGUI CloneLabel(Transform source, Transform parent)
        {
            TextMeshProUGUI src = FindLabel(source);
            if (src == null)
            {
                return null;
            }

            GameObject go = UnityEngine.Object.Instantiate(src.gameObject, parent);
            go.name = "Label";
            go.SetActive(true);

            foreach (var component in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (component == null || component is TextMeshProUGUI)
                {
                    continue;
                }

                UnityEngine.Object.DestroyImmediate(component);
            }

            var rt = go.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(8f, 0f);
                rt.offsetMax = new Vector2(-8f, 0f);
                rt.localScale = Vector3.one;
            }

            return go.GetComponent<TextMeshProUGUI>();
        }

        private static TextMeshProUGUI FindLabel(Transform t)
        {
            if (t == null)
            {
                return null;
            }

            var texts = t.GetComponentsInChildren<TextMeshProUGUI>(true);
            if (texts == null || texts.Length == 0)
            {
                return null;
            }

            // 取文本最长的那个当标签，纯循环实现，省掉 LINQ 排序带来的临时分配。
            TextMeshProUGUI best = null;
            int bestLength = -1;
            for (int i = 0; i < texts.Length; i++)
            {
                TextMeshProUGUI candidate = texts[i];
                if (candidate == null)
                {
                    continue;
                }

                string content = candidate.text;
                int length = content == null ? 0 : content.Length;
                if (length > bestLength)
                {
                    bestLength = length;
                    best = candidate;
                }
            }

            return best;
        }

        private static void Show(SettingsPage page)
        {
            _current = page;

            FlushLayout();

            for (int i = 0; i < PageRects.Length; i++)
            {
                RectTransform rt = PageRects[i];
                if (rt == null)
                {
                    continue;
                }

                bool active = i == (int)page;
                if (rt.gameObject.activeSelf != active)
                {
                    rt.gameObject.SetActive(active);
                }
            }

            LayoutRows(page);
            LogFoldGeometry();
            RefreshTabs();
            DumpSettings();

            // 切页后清掉 EventSystem 的选中对象：不清的话键盘/手柄的 Submit、导航事件会留在
            // 上一个被点到（或原版默认选中）的按钮上，出现过「点标签顺手把原版按钮也按了」的情况。
            ClearEventSelection();

            // 标签热区探测：打印四个标签真实屏幕矩形中心命中的全部 UI 对象，
            // 命中里只要出现原版行/按钮，就说明标签盖住了原版热区（点标签连带触发原版交互的根因）。
            // 构建当帧量屏幕坐标会失真，这里只置标记，等布局稳定后在 Tick 里用真实像素探测。
            _tabProbePending = true;

            if (!_tabTextDumpDone && _tabBar != null)
            {
                _tabTextDumpDone = true;
                for (int i = 0; i < AllPages.Length; i++)
                {
                    DumpTabTexts(_tabBar.Find(TabNamePrefix + AllPages[i]), AllPages[i]);
                }
            }
        }

        /// <summary>清空 EventSystem 当前选中对象，避免残留焦点把后续事件送给原版按钮。</summary>
        private static void ClearEventSelection()
        {
            try
            {
                var es = UnityEngine.EventSystems.EventSystem.current;
                if (es != null && es.currentSelectedGameObject != null)
                {
                    es.SetSelectedGameObject(null);
                }
            }
            catch (Exception)
            {
                // 事件系统缺失时忽略，不影响布局。
            }
        }

        /// <summary>
        /// 标签热区探测（只打一次）：在每个标签的屏幕中心做一次 GraphicRaycaster 射线，
        /// 打印按深度排序的全部命中对象路径。
        /// </summary>
        private static void ProbeTabHitAreas()
        {
            if (_tabProbeLogged || _tabBar == null || _root == null)
            {
                return;
            }

            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 标签热区探测跳过：没有 EventSystem。");
                return;
            }

            var raycaster = _root.GetComponentInParent<UnityEngine.UI.GraphicRaycaster>();
            if (raycaster == null)
            {
                raycaster = _root.GetComponentInChildren<UnityEngine.UI.GraphicRaycaster>(true);
            }

            if (raycaster == null)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 标签热区探测跳过：没有 GraphicRaycaster。");
                return;
            }

            _tabProbeLogged = true;

            Canvas canvas = _root.GetComponentInParent<Canvas>();
            LethalMenuUIPlugin.L.LogInfo(
                "[LethalMenuUI] 标签热区探测：画布=" + (canvas == null ? "<无>" : canvas.renderMode + "/scale=" + canvas.scaleFactor.ToString("F3"))
                + " 射线器=" + PathOf(raycaster.transform)
                + " 屏幕尺寸=" + Screen.width + "x" + Screen.height);

            for (int i = 0; i < AllPages.Length; i++)
            {
                Transform tab = _tabBar.Find(TabNamePrefix + AllPages[i]);
                var rt = tab as RectTransform;
                if (rt == null)
                {
                    continue;
                }

                // 真实屏幕矩形：GetWorldCorners 之后按画布相机换算到屏幕像素
                // （Overlay 画布世界坐标即屏幕坐标，相机传 null）。
                Vector2 min, max;
                if (!TryScreenRect(rt, out min, out max))
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 标签热区探测跳过：page=" + AllPages[i] + " 屏幕矩形换算失败。");
                    continue;
                }

                float cx = (min.x + max.x) * 0.5f;
                float cy = (min.y + max.y) * 0.5f;
                float width = max.x - min.x;
                float height = max.y - min.y;

                var ped = new UnityEngine.EventSystems.PointerEventData(es)
                {
                    position = new Vector2(cx, cy)
                };
                var hits = new List<UnityEngine.EventSystems.RaycastResult>();
                raycaster.Raycast(ped, hits);

                var sb = new System.Text.StringBuilder();
                for (int h = 0; h < hits.Count; h++)
                {
                    if (h > 0)
                    {
                        sb.Append(" | ");
                    }

                    GameObject go = hits[h].gameObject;
                    sb.Append(go != null ? PathOf(go.transform) : "<null>");
                }

                LethalMenuUIPlugin.L.LogInfo(
                    "[LethalMenuUI] 标签热区探测：page=" + AllPages[i]
                    + " 中心屏幕=(" + cx.ToString("F0") + "," + cy.ToString("F0") + ")"
                    + " 矩形=(" + min.x.ToString("F0") + "," + min.y.ToString("F0")
                    + ")-(" + max.x.ToString("F0") + "," + max.y.ToString("F0") + ")"
                    + " 宽高=(" + width.ToString("F0") + "," + height.ToString("F0") + ")"
                    + " 命中数=" + hits.Count
                    + " 命中=[" + sb + "]");
            }
        }

        /// <summary>
        /// 标签屏幕矩形范围内的全部 TMP_Text 诊断（含未被收集的）：打印完整路径、屏幕坐标、
        /// 顶点色、共享材质名与 CanvasRenderer 颜色，用来确认还有没有第二个可见文字层。
        /// </summary>
        private static void DumpTabTexts(Transform tab, SettingsPage page)
        {
            if (tab == null || _root == null)
            {
                return;
            }

            var rt = tab as RectTransform;
            if (rt == null)
            {
                return;
            }

            Vector2 tabMin, tabMax;
            if (!TryScreenRect(rt, out tabMin, out tabMax))
            {
                return;
            }

            float minX = tabMin.x;
            float minY = tabMin.y;
            float maxX = tabMax.x;
            float maxY = tabMax.y;

            var sb = new System.Text.StringBuilder();
            int count = 0;
            foreach (TMP_Text t in _root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t == null)
                {
                    continue;
                }

                RectTransform trt = t.rectTransform;
                Vector2 textMin, textMax;
                if (!TryScreenRect(trt, out textMin, out textMax))
                {
                    continue;
                }

                float tx = textMin.x;
                float ty = textMin.y;
                float tx2 = textMax.x;
                float ty2 = textMax.y;

                // 只关心和标签矩形相交的文字层
                if (tx2 < minX || tx > maxX || ty2 < minY || ty > maxY)
                {
                    continue;
                }

                if (count > 0)
                {
                    sb.Append(" || ");
                }

                count++;
                Material mat = t.fontSharedMaterial;
                sb.Append("[").Append(count).Append("] ").Append(PathOf(t.transform))
                  .Append(" 激活=").Append(t.gameObject.activeInHierarchy)
                  .Append(" 屏幕=(").Append(tx.ToString("F0")).Append(",").Append(ty.ToString("F0"))
                  .Append(")-(").Append(tx2.ToString("F0")).Append(",").Append(ty2.ToString("F0")).Append(")")
                  .Append(" 文本=\"").Append(t.text).Append("\"")
                  .Append(" 色=").Append(ColorText(t.color))
                  .Append(" 共享材质=").Append(mat != null ? mat.name : "<无>")
                  .Append(" 画布色=").Append(t.canvasRenderer != null ? ColorText(t.canvasRenderer.GetColor()) : "<无>");
            }

            LethalMenuUIPlugin.L.LogInfo(
                "[LethalMenuUI] 标签文字普查：page=" + page
                + " 标签屏幕矩形=(" + minX.ToString("F0") + "," + minY.ToString("F0") + ")-(" + maxX.ToString("F0") + "," + maxY.ToString("F0") + ")"
                + " 相交文字层数=" + count
                + " 明细=" + sb);
        }

        /// <summary>
        /// 刷新分类标签选中态。做法是「全量接管」：
        /// 1) 自建一块纯色底图铺满标签，作为唯一稳定可见的底色；
        /// 2) 递归收集到的该标签下全部 Graphic（Image / RawImage）逐个改成目标底色，alpha 强制为 1，
        ///    这样不管屏幕上真正可见的是哪一层，它的颜色都必然等于目标色；
        /// 3) 文字单独改色。
        /// Tick 每帧幂等再执行一次，防止被原版面板重建重置。
        /// </summary>
        // 这两个 StringBuilder 每帧都会重建（每帧两份托管分配），改成复用一个实例。
        private static readonly System.Text.StringBuilder _sbTabNames = new System.Text.StringBuilder(256);
        private static readonly System.Text.StringBuilder _sbTabLayers = new System.Text.StringBuilder(128);

        /// <summary>主题切换后重刷设置页底部按钮皮肤（幂等，只碰外观）。</summary>
        private static void RefreshBottomSkins()
        {
            if (_root == null)
            {
                return;
            }

            BottomButtonSkin[] skins = _root.GetComponentsInChildren<BottomButtonSkin>(true);
            for (int i = 0; i < skins.Length; i++)
            {
                if (skins[i] != null)
                {
                    skins[i].OnThemeChanged();
                }
            }
        }

        // 控件皮肤的扫描节流：设置页可能挂上百个 Selectable，每帧全量遍历不值得。
        // 0.4 秒扫一次即可——开关/滑条的即时反馈由原版自身的过渡承担，这里只负责静态外观与圆角。
        private const float ControlRefreshInterval = 0.4f;
        private static float _nextControlRefresh;

        // 控件原版颜色备份：主题切回 Vanilla 时要把被我们改过的色值原样还回去，
        // 否则"设置页 100% 还原原版"就不成立了。键用实例 ID，值再持一份 Graphic 引用来回写。
        private static readonly System.Collections.Generic.Dictionary<int, Color> _origColors =
            new System.Collections.Generic.Dictionary<int, Color>(256);
        private static readonly System.Collections.Generic.Dictionary<int, Graphic> _origGraphics =
            new System.Collections.Generic.Dictionary<int, Graphic>(256);
        // 圆角是通过换 sprite + 改 Image.Type 实现的，所以切回原版时这两样也必须一起还回去，
        // 否则控件会顶着圆角 sprite 冒充原版。
        private static readonly System.Collections.Generic.Dictionary<int, Sprite> _origSprites =
            new System.Collections.Generic.Dictionary<int, Sprite>(256);
        private static readonly System.Collections.Generic.Dictionary<int, Image.Type> _origTypes =
            new System.Collections.Generic.Dictionary<int, Image.Type>(256);
        // 标签文字为了压掉模板橙色底，会把 fontSharedMaterial 换成白色实例材质。
        // 这份字典记住换之前的原材质，切回原版时才能还回去，否则原版橙字会变白字。
        private static readonly System.Collections.Generic.Dictionary<int, Material> _origTabMats =
            new System.Collections.Generic.Dictionary<int, Material>(64);
        private static bool _controlColorsDirty;

        /// <summary>改色前先记一份原色，只记第一次见到的那个值。</summary>
        private static void RememberColor(Graphic g)
        {
            if (g == null)
            {
                return;
            }

            int key = g.GetInstanceID();
            if (_origColors.ContainsKey(key))
            {
                return;
            }

            _origColors[key] = g.color;
            _origGraphics[key] = g;

            Image img = g as Image;
            if (img != null)
            {
                _origSprites[key] = img.sprite;
                _origTypes[key] = img.type;
            }

            if (_origColors.Count > 16384)
            {
                _origColors.Clear();
                _origGraphics.Clear();
                _origSprites.Clear();
                _origTypes.Clear();
            }
        }

        /// <summary>一次性把整棵设置页现有颜色与圆角形态记到底：必须在任何主题改色之前调用。</summary>
        private static void CaptureOriginalColors()
        {
            if (_root == null)
            {
                return;
            }

            Graphic[] all = _root.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < all.Length; i++)
            {
                RememberColor(all[i]);
            }
        }

        /// <summary>把缓存里的原版颜色全部写回，然后清空缓存（幂等，可重复调用）。</summary>
        private static void RestoreControlOrigColors()
        {
            _controlColorsDirty = false;
            if (_origColors.Count == 0)
            {
                return;
            }

            foreach (System.Collections.Generic.KeyValuePair<int, Graphic> pair in _origGraphics)
            {
                Graphic g = pair.Value;
                if (g == null)
                {
                    continue;
                }

                g.color = _origColors[pair.Key];

                Image img = g as Image;
                if (img != null)
                {
                    Sprite sp;
                    if (_origSprites.TryGetValue(pair.Key, out sp))
                    {
                        img.sprite = sp;
                    }

                    Image.Type tp;
                    if (_origTypes.TryGetValue(pair.Key, out tp))
                    {
                        img.type = tp;
                    }
                }
            }

            _origColors.Clear();
            _origGraphics.Clear();
            _origSprites.Clear();
            _origTypes.Clear();
        }

        /// <summary>
        /// 设置条目外观统一：开关、滑条、输入框、下拉框的配色与圆角一律从主题层取值。
        /// 全部通过 Selectable 自带的 targetGraphic / fillRect / handleRect / textComponent 定位，
        /// 不依赖节点名、不改锚点尺寸、不碰 min/max/value/isOn 等任何数值与交互语义，纯外观幂等写。
        /// Vanilla 直接返回：原版控件一个像素都不改。
        /// </summary>
        private static void RefreshControlSkins()
        {
            if (ThemeUi.Vanilla || _root == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now < _nextControlRefresh)
            {
                return;
            }

            _nextControlRefresh = now + ControlRefreshInterval;

            // 第一次进入主题态：趁原版还没被改过，先把整棵树的原貌（颜色 + sprite + Image.Type）抄一份底。
            if (!_controlColorsDirty)
            {
                CaptureOriginalColors();
                _controlColorsDirty = true;
            }

            Toggle[] toggles = _root.GetComponentsInChildren<Toggle>(true);
            for (int i = 0; i < toggles.Length; i++)
            {
                StyleToggle(toggles[i]);
            }

            Slider[] sliders = _root.GetComponentsInChildren<Slider>(true);
            for (int i = 0; i < sliders.Length; i++)
            {
                StyleSlider(sliders[i]);
            }

            InputField[] inputs = _root.GetComponentsInChildren<InputField>(true);
            for (int i = 0; i < inputs.Length; i++)
            {
                StyleInputField(inputs[i]);
            }

            Dropdown[] drops = _root.GetComponentsInChildren<Dropdown>(true);
            for (int i = 0; i < drops.Length; i++)
            {
                StyleDropdown(drops[i]);
            }

            TMP_InputField[] tmpInputs = _root.GetComponentsInChildren<TMP_InputField>(true);
            for (int i = 0; i < tmpInputs.Length; i++)
            {
                StyleTmpInputField(tmpInputs[i]);
            }

            TMP_Dropdown[] tmpDrops = _root.GetComponentsInChildren<TMP_Dropdown>(true);
            for (int i = 0; i < tmpDrops.Length; i++)
            {
                StyleTmpDropdown(tmpDrops[i]);
            }

            // 条目名称/数值/说明文字：统一压到主题的文字层级阶梯上，去掉原版残留的刺眼纯白。
            StyleRowTexts();
        }


        // 每个文字实例的原版亮度档：只在首次见到时判一次并记住，
        // 否则写回令牌后亮度已变，下一次再按亮度反推就会来回抖动。
        private static readonly System.Collections.Generic.Dictionary<int, byte> _textTier =
            new System.Collections.Generic.Dictionary<int, byte>(256);

        /// <summary>
        /// 条目文字归并：把设置页正文（行名称、数值、说明、提示）的颜色收进主题文字阶梯。
        /// 只处理"灰阶"文字；本身带色相的文字（警告/成功/错误）一律保留原义不动。
        /// 每个实例的档位首次判定后固定，不随写回值来回翻转。Vanilla 不进入本方法。
        /// </summary>
        private static void StyleRowTexts()
        {
            if (ThemeUi.Vanilla || _root == null)
            {
                return;
            }

            TMP_Text[] tmpTexts = _root.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < tmpTexts.Length; i++)
            {
                ApplyTextTier(tmpTexts[i], tmpTexts[i] != null ? tmpTexts[i].color : Color.clear);
            }

            Text[] legacyTexts = _root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < legacyTexts.Length; i++)
            {
                ApplyTextTier(legacyTexts[i], legacyTexts[i] != null ? legacyTexts[i].color : Color.clear);
            }
        }

        /// <summary>单个文字的分档与写回；跳过标签栏与底部按钮自己的文字（它们各有归属）。</summary>
        private static void ApplyTextTier(Graphic text, Color current)
        {
            if (text == null)
            {
                return;
            }

            if (IsTabOwned(text.transform))
            {
                return;
            }

            int key = text.GetInstanceID();
            byte tier;
            if (!_textTier.TryGetValue(key, out tier))
            {
                tier = ClassifyTextTier(current);
                _textTier[key] = tier;
                if (_textTier.Count > 4096)
                {
                    // 面板反复重建会不断产生新实例，攒太多就整体重判一次，避免字典无界增长。
                    _textTier.Clear();
                    _textTier[key] = tier;
                }
            }

            Color want;
            switch (tier)
            {
                case 1:
                    want = ThemeUi.Tokens.OnSurface;
                    break;
                case 2:
                    want = ThemeUi.Tokens.OnSurfaceSecondary;
                    break;
                case 3:
                    want = ThemeUi.Tokens.DisabledOnSurface;
                    break;
                default:
                    return; // 0 = 带色相/透明，原样保留
            }

            if (text.color != want && text.color.a > 0.01f)
            {
                text.color = want;
            }
        }

        /// <summary>
        /// 按原版亮度分三档：亮 → OnSurface（条目名称），中 → OnSurfaceSecondary（草稿/说明），
        /// 暗 → DisabledOnSurface（禁用）。色相偏离灰阶的、几乎透明的，返回 0 表示不接管。
        /// </summary>
        private static byte ClassifyTextTier(Color c)
        {
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            float min = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
            if (max - min > 0.12f)
            {
                return 0; // 有色相：错误红、成功绿、强调橙，语义色不能灰化
            }

            if (c.a <= 0.05f)
            {
                return 0;
            }

            float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            if (lum >= 0.58f)
            {
                return 1;
            }

            if (lum >= 0.26f)
            {
                return 2;
            }

            return 3;
        }

        /// <summary>父链判断：文字是否属于分类标签或底部按钮（这两处的颜色各有专门逻辑）。</summary>
        private static bool IsTabOwned(Transform t)
        {
            for (int guard = 0; t != null && guard < 12; guard++)
            {
                if (t.name != null && t.name.StartsWith(TabNamePrefix, System.StringComparison.Ordinal))
                {
                    return true;
                }

                if (t.GetComponent<BottomButtonSkin>() != null)
                {
                    return true;
                }

                t = t.parent;
            }

            return false;
        }

        /// <summary>
        /// 开关：方块走小档圆角，未选中是浅色输入底，选中是强调底色 + 强调色勾。
        /// 圆角用显式 Xs 档而不是按短边自动选档：这些控件尺寸由原版布局给，刚重建时 rect 还没算出来，
        /// 自动选档会在两档之间来回跳，显式档位才是稳定的。
        /// </summary>
        private static void StyleToggle(Toggle toggle)
        {
            if (toggle == null)
            {
                return;
            }

            Image box = toggle.targetGraphic as Image;
            if (box != null)
            {
                ThemeUi.ApplyRounded(box, RoundRadius.Xs);
                Color want = toggle.isOn ? ThemeUi.Tokens.Primary : ThemeUi.Tokens.FieldBackground;
                if (box.color != want)
                {
                    box.color = want;
                }

                // 描边：选中更亮一档；Minimal 无框，交给主题层的 Clear 描边自动收起。
                SetSkinOutline(box, !ThemeUi.Minimal, toggle.isOn ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant);
            }

            Graphic mark = toggle.graphic;
            if (mark != null)
            {
                Color wantMark = ThemeUi.Tokens.OnPrimary;
                if (mark.color != wantMark)
                {
                    mark.color = wantMark;
                }
            }
        }

        /// <summary>
        /// 滑条：轨道、已填充段、滑块三段各自取主题令牌。
        /// 只写颜色与圆角，min/max/value、方向、拖动区域尺寸一律保持原版。
        /// </summary>
        private static void StyleSlider(Slider slider)
        {
            if (slider == null)
            {
                return;
            }

            Image track = slider.targetGraphic as Image;
            if (track != null)
            {
                // 细长横条：AutoRadius 会按短边自动落到最小档，避免九宫格圆角把轨道压变形。
                ThemeUi.ApplyRounded(track, RoundRadius.Xs);
                if (track.color != ThemeUi.Tokens.SliderTrack)
                {
                    track.color = ThemeUi.Tokens.SliderTrack;
                }
            }

            if (slider.fillRect != null)
            {
                Image fill = slider.fillRect.GetComponent<Image>();
                if (fill != null)
                {
                    ThemeUi.ApplyRounded(fill, RoundRadius.Xs);
                    if (fill.color != ThemeUi.Tokens.SliderFill)
                    {
                        fill.color = ThemeUi.Tokens.SliderFill;
                    }
                }
            }

            if (slider.handleRect != null)
            {
                Image handle = slider.handleRect.GetComponent<Image>();
                if (handle != null)
                {
                    ThemeUi.ApplyRounded(handle, RoundRadius.Xs);
                    if (handle.color != ThemeUi.Tokens.Primary)
                    {
                        handle.color = ThemeUi.Tokens.Primary;
                    }

                    SetSkinOutline(handle, !ThemeUi.Minimal, ThemeUi.Tokens.OutlineVariant);
                }
            }
        }

        /// <summary>旧版输入框：底色走 FieldBackground，聚焦时切到编辑档更亮的一层。</summary>
        private static void StyleInputField(InputField input)
        {
            if (input == null)
            {
                return;
            }

            Image box = input.targetGraphic as Image;
            if (box != null)
            {
                ThemeUi.ApplyRounded(box, RoundRadius.Sm);
                Color want = input.isFocused ? ThemeUi.Tokens.FieldBackgroundEdit : ThemeUi.Tokens.FieldBackground;
                if (box.color != want)
                {
                    box.color = want;
                }

                SetSkinOutline(box, !ThemeUi.Minimal, input.isFocused ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant);
            }

            Graphic text = input.textComponent;
            if (text != null && text.color != ThemeUi.Tokens.OnSurface)
            {
                text.color = ThemeUi.Tokens.OnSurface;
            }

            Graphic hint = input.placeholder;
            if (hint != null && hint.color != ThemeUi.Tokens.OnSurfaceSecondary)
            {
                hint.color = ThemeUi.Tokens.OnSurfaceSecondary;
            }
        }

        /// <summary>展开列表项文字：与正文同一套 OnSurface 阶梯，只改颜色不改字号与对齐。</summary>
        private static void StyleDropdownItemText(Graphic item)
        {
            if (item == null)
            {
                return;
            }

            RememberColor(item);
            if (item.color != ThemeUi.Tokens.OnSurface)
            {
                item.color = ThemeUi.Tokens.OnSurface;
            }
        }

        /// <summary>
        /// 展开列表的模板底板：原版是白底九宫格，铺到暗色面板上会晃眼。
        /// 只认 Unity Dropdown 模板自带的 Item Background 节点，改成字段底色，其余节点一律不碰。
        /// </summary>
        private static void StyleDropdownTemplate(RectTransform template)
        {
            if (template == null)
            {
                return;
            }

            Transform itemBg = template.Find("Viewport/Content/Item/Item Background");
            if (itemBg == null)
            {
                return;
            }

            Image bg = itemBg.GetComponent<Image>();
            if (bg == null)
            {
                return;
            }

            RememberColor(bg);
            ThemeUi.ApplyRounded(bg, RoundRadius.Xs);
            if (bg.color != ThemeUi.Tokens.FieldBackground)
            {
                bg.color = ThemeUi.Tokens.FieldBackground;
            }
        }

        /// <summary>旧版下拉框：主框与输入框同底色，展开列表项跟随令牌，其余原版模板节点不碰。</summary>
        private static void StyleDropdown(Dropdown drop)
        {
            if (drop == null)
            {
                return;
            }

            Image box = drop.targetGraphic as Image;
            if (box != null)
            {
                ThemeUi.ApplyRounded(box, RoundRadius.Sm);
                // 展开时主框提亮一档，和输入框聚焦用同一个"编辑中"底色，视觉上属于同一族字段。
                // 旧版 Dropdown 没暴露展开状态，就用它自己的模板是否激活来判断。
                bool open = drop.template != null && drop.template.gameObject.activeSelf;
                Color want = open ? ThemeUi.Tokens.FieldBackgroundEdit : ThemeUi.Tokens.FieldBackground;
                if (box.color != want)
                {
                    box.color = want;
                }

                SetSkinOutline(box, !ThemeUi.Minimal, open ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant);
            }

            Graphic caption = drop.captionText;
            if (caption != null && caption.color != ThemeUi.Tokens.OnSurface)
            {
                caption.color = ThemeUi.Tokens.OnSurface;
            }

            // 展开列表里每一项的文字也要落在同一阶梯上，否则弹出来是一层原版白字。
            StyleDropdownItemText(drop.itemText);
            StyleDropdownTemplate(drop.template);
        }

        /// <summary>TextMeshPro 输入框：与旧版同一套令牌，文字层是 TMP 也要走 OnSurface 阶梯。</summary>
        private static void StyleTmpInputField(TMP_InputField input)
        {
            if (input == null)
            {
                return;
            }

            Image box = input.targetGraphic as Image;
            if (box != null)
            {
                ThemeUi.ApplyRounded(box, RoundRadius.Sm);
                Color want = input.isFocused ? ThemeUi.Tokens.FieldBackgroundEdit : ThemeUi.Tokens.FieldBackground;
                if (box.color != want)
                {
                    box.color = want;
                }

                SetSkinOutline(box, !ThemeUi.Minimal, input.isFocused ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant);
            }

            TMP_Text text = input.textComponent;
            if (text != null && text.color != ThemeUi.Tokens.OnSurface)
            {
                text.color = ThemeUi.Tokens.OnSurface;
            }

            Graphic hint = input.placeholder;
            if (hint != null)
            {
                TMP_Text tmpHint = hint as TMP_Text;
                if (tmpHint != null)
                {
                    if (tmpHint.color != ThemeUi.Tokens.OnSurfaceSecondary)
                    {
                        tmpHint.color = ThemeUi.Tokens.OnSurfaceSecondary;
                    }
                }
                else if (hint.color != ThemeUi.Tokens.OnSurfaceSecondary)
                {
                    hint.color = ThemeUi.Tokens.OnSurfaceSecondary;
                }
            }
        }

        /// <summary>TextMeshPro 下拉框：主框与标题文字取同一套令牌。</summary>
        private static void StyleTmpDropdown(TMP_Dropdown drop)
        {
            if (drop == null)
            {
                return;
            }

            Image box = drop.targetGraphic as Image;
            if (box != null)
            {
                ThemeUi.ApplyRounded(box, RoundRadius.Sm);
                Color want = drop.IsExpanded ? ThemeUi.Tokens.FieldBackgroundEdit : ThemeUi.Tokens.FieldBackground;
                if (box.color != want)
                {
                    box.color = want;
                }

                SetSkinOutline(box, !ThemeUi.Minimal, drop.IsExpanded ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant);
            }

            TMP_Text caption = drop.captionText;
            if (caption != null && caption.color != ThemeUi.Tokens.OnSurface)
            {
                caption.color = ThemeUi.Tokens.OnSurface;
            }

            StyleDropdownItemText(drop.itemText);
            StyleDropdownTemplate(drop.template);
        }

        /// <summary>
        /// 取某个标签自己的 Selectable（原版是 Button），用来读它的 ColorTint 原版色。
        /// 拿不到就返回 null，由 <see cref="NativeFillOf"/> 退回兜底深红。
        /// </summary>
        private static Selectable GetTabSelectable(int index)
        {
            if (index < 0 || index >= TabRtArr.Length)
            {
                return null;
            }

            RectTransform rt = TabRtArr[index];
            if (rt == null)
            {
                return null;
            }

            Selectable sel = rt.GetComponent<Selectable>();
            if (sel == null)
            {
                sel = rt.GetComponentInChildren<Selectable>(true);
            }
            return sel;
        }

        private static void RefreshTabs()
        {
            TabRefreshRuns++;

            _sbTabNames.Clear();
            var names = _sbTabNames;

            // 先按内容区实际宽度把四个标签摆到各自单元格中心（只挪位置，不动尺寸，热区尺寸不变）。
            RefreshTabPlacement();

            // Vanilla：过渡通道整体让路。不清空的话，通道里还留着上一次主题态的实时色，
            // 下面会把原版色再覆盖回主题色，原版外观就保不住了。
            if (ThemeUi.Vanilla)
            {
                ResetTabColorMotion();
            }

            for (int i = 0; i < TabLabelArr.Length; i++)
            {
                bool active = i == (int)_current;
                // 底块按主题分三档：
                //   Minimal —— 纯黑不透明，把原版那层深红块彻底盖掉，只剩橙红大字 + 粗横线；
                //   Classic —— 主题的表面梯度底色块（选中 PlateHover / 常态 PlateIdle）+ 发丝线描边；
                //   Vanilla —— 一律不铺自建底色，外观整段交回原版。
                Color background = ThemeUi.Minimal
                    ? TabMinimalColor
                    : (active ? TabBlockActive : TabBlockIdle);
                // 文字色统一走 ThemeUi（就是同一根裸橙红 RGB(254,101,22)）：选中满亮，未选中半透明。
                // Vanilla 例外：写回各自的原版模板色，本模组一个主题色都不加。
                Color text = ThemeUi.Vanilla
                    ? (TabVanillaColors[i].a > 0.001f ? TabVanillaColors[i] : Color.white)
                    : (active ? ThemeUi.Tokens.OnSurface : ThemeUi.Tokens.PrimaryIdle);

                // 目标色交给过渡通道，这里拿回"此刻该显示的颜色"，换页/切主题才不会有硬切。
                // Vanilla 不进通道：原版色必须原样落地，不能拿插值结果顶上去。
                if (!ThemeUi.Vanilla)
                {
                    text = SetTabGoal(i, TabTextFrom, TabTextShown, TabTextGoal, TabTextSeen, TabTextProgress, TabTextInit, text);
                }

                if (TabLabelArr[i] != null)
                {
                    // 选中态不再靠 FontStyles.Bold 表达：加粗改的是字形笔画，中文会明显变粗、糊边。
                    // 现在只靠字色亮度（TabActiveText / TabIdleText）与选中横线区分，字重、字距一律原版。
                    FontGuard.RestoreStyle(TabLabelArr[i]);
                    FontGuard.RestoreSpacing(TabLabelArr[i]);

                    if (TabLabelArr[i].color != text)
                    {
                        TabLabelArr[i].color = text;
                    }
                }

                // 1) 自建底图：只有 Classic 铺深红块并压 1px 橙色细边；
                //    Minimal 保持全透明（靠模板层刷黑，画出无块无边的裸字效果）；
                //    Vanilla 同样透明，一块颜色都不加。
                bool classicBlock = !ThemeUi.Vanilla && !ThemeUi.Minimal;
                Image bg = TabBgArr[i];
                Color fill = classicBlock ? background : TabTransparentColor;
                // 底块同一条过渡通道：选中块与常态块之间淡入淡出，不再突跳。Vanilla 同样不进入通道。
                if (!ThemeUi.Vanilla)
                {
                    fill = SetTabGoal(i, TabBgFrom, TabBgShown, TabBgGoal, TabBgSeen, TabBgProgress, TabBgInit, fill);
                }
                if (bg != null)
                {
                    // 统一圆角：Classic 用全模组同一张圆角九宫格；Minimal / Vanilla 回到直角透明热区。
                    if (classicBlock) ThemeUi.ApplyRounded(bg, RoundRadius.Md);
                    else ThemeUi.ApplySquare(bg);
                    if (bg.color != fill)
                    {
                        bg.color = fill;
                    }
                }
                // 边线：选中满亮橙，未选中压到 62% —— 与主菜单/ESC 同一规则。
                SetSkinOutline(bg, classicBlock, ((active) ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant));

                // 2) 模板自带的全部 Graphic：逐个改成目标底色（已排除自建下划线）。
                //    Vanilla 整段跳过，模板层原样保留，避免把原版图层改成别的颜色。
                _sbTabLayers.Clear();
                var layers = _sbTabLayers;
                Color layerTarget = ThemeUi.Minimal ? TabTransparentColor : background;
                int recolored = ThemeUi.Vanilla ? 0 : RecolorTabGraphics(i, layerTarget, layers);

                // 3) 文字颜色：TMP_Text 与旧版 UI.Text 全部逐个改，不只改登记的那一个标题。
                var textDetail = _tabColorLogged ? null : new System.Text.StringBuilder();
                int textCount = RecolorTabTexts(i, text, textDetail);

                // 4) 模板自带文字层：Tick 幂等再压一次，防止原版面板每帧把它重新激活/改回橙色。
                int hidden = EnsureTemplateTextsHidden(i);

                // 5) 选中下划线放在最后刷新：只有当前页显示，宽度跟文字实测宽度走，切页时跟随迁移。
                //    必须排在所有改色步骤之后，否则会被批量底色覆盖成黑色，屏幕上等于没有下划线。
                RefreshTabUnderline(i, active);

                if (!_tabColorLogged)
                {
                    names.Append(" | page=").Append(i)
                         .Append(' ').Append(active ? "选中" : "未选中")
                         .Append(" 改色层数=").Append(recolored)
                         .Append(" 目标底=").Append(ColorText(background))
                         .Append(" 文字层数=").Append(textCount)
                         .Append(" 模板文字已压=").Append(hidden)
                         .Append(" 目标字=").Append(ColorText(text))
                         .Append(" 实际字[").Append(textDetail).Append(']')
                         .Append(" 图层[").Append(layers).Append(']');
                }
            }

            if (!_tabColorLogged)
            {
                _tabColorLogged = true;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 标签改色完成" + names);
            }
        }

        /// <summary>
        /// 四个标签在标签栏（与内容区同宽）内均分：第 i 个标签中心 = 栏左 + 单元格宽 × (i + 0.5)。
        /// 只改 anchoredPosition.x，不改 sizeDelta，点击热区尺寸与原来完全一致。
        /// </summary>
        private static void RefreshTabPlacement()
        {
            if (_tabBar == null)
            {
                return;
            }

            float barWidth = _tabBar.rect.width;
            if (barWidth <= 1f)
            {
                return;
            }

            float cell = barWidth / AllPages.Length;
            float left = -barWidth * 0.5f;
            for (int i = 0; i < TabRtArr.Length; i++)
            {
                RectTransform rt = TabRtArr[i];
                if (rt == null)
                {
                    continue;
                }

                float wantX = left + cell * (i + 0.5f);
                Vector2 pos = rt.anchoredPosition;
                if (Mathf.Abs(pos.x - wantX) > 0.5f)
                {
                    rt.anchoredPosition = new Vector2(wantX, pos.y);
                }
            }
        }

        /// <summary>
        /// 选中指示条：非 Vanilla 下由「一根共享滑条」表达当前页，换页时在四个标签中心之间平滑滑动
        /// （位置与宽度双通道插值，用动效层的新曲线族）。四条旧下划线仍继续维护尺寸，但一律不上屏。
        /// Vanilla：滑条与四条下划线全部收起，选中态交回原版自己表达。
        /// </summary>
        private static void RefreshTabUnderline(int index, bool active)
        {
            if (index < 0 || index >= TabUnderlineArr.Length)
            {
                return;
            }

            Image underline = TabUnderlineArr[index];
            if (underline == null)
            {
                return;
            }

            // Vanilla：原版不改变 —— 本模组的选中横线一律收起，选中态交回原版自己表达。
            if (ThemeUi.Vanilla)
            {
                if (underline.gameObject.activeSelf)
                {
                    underline.gameObject.SetActive(false);
                }

                HideTabSlide();
                return;
            }

            // 非 Vanilla：旧的下划线不再上屏，屏幕上那根由共享滑条承担，避免出现两根横线。
            if (underline.gameObject.activeSelf)
            {
                underline.gameObject.SetActive(false);
            }

            if (!active)
            {
                return;
            }

            // 选中指示线统一用 Accent 本体（满亮橙），与边框/图标同色；文字才是更亮的 AccentText。
            Color lineColor = ThemeUi.Accent;
            if (underline.color != lineColor)
            {
                underline.color = lineColor;
            }

            float width = TabUnderlineMinWidth;
            TextMeshProUGUI label = TabLabelArr[index];
            if (label != null)
            {
                float pref = label.preferredWidth;
                if (float.IsNaN(pref) || float.IsInfinity(pref) || pref <= 1f)
                {
                    pref = label.textBounds.size.x;
                }

                if (!float.IsNaN(pref) && !float.IsInfinity(pref) && pref > 1f)
                {
                    // 略比文字窄一点，视觉上更像「托住文字」而不是一条长横线。
                    width = Mathf.Max(TabUnderlineMinWidth, pref - ThemeUi.Space2);
                }
            }

            // 粗细与纵向位置都跟随主题（Minimal 更粗），逐帧对齐，切主题不必重建标签。
            float height = TabUnderlineHeight;
            RectTransform rt = underline.rectTransform;
            if (rt != null)
            {
                if (Mathf.Abs(rt.sizeDelta.x - width) > 0.3f || Mathf.Abs(rt.sizeDelta.y - height) > 0.01f)
                {
                    rt.sizeDelta = new Vector2(width, height);
                }

                float y = TabUnderlineY;
                if (Mathf.Abs(rt.anchoredPosition.y - y) > 0.3f)
                {
                    rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
                }
            }

            // 共享滑条的落点 = 该标签在标签栏里的水平中心（RefreshTabPlacement 已按内容区宽度均分好）。
            float targetX = 0f;
            if (index < TabRtArr.Length && TabRtArr[index] != null)
            {
                targetX = TabRtArr[index].anchoredPosition.x;
            }

            DriveTabSlide(index, targetX, width, height);
        }

        /// <summary>
        /// 懒创建共享滑条：挂在标签栏下、四个标签之后（保证压在最上层），只建一次。
        /// 不设 raycastTarget，绝不参与点击，标签热区尺寸完全不受影响。
        /// </summary>
        private static void EnsureTabSlide()
        {
            if (_tabSlide != null && _tabSlideRt != null)
            {
                return;
            }

            if (_tabBar == null)
            {
                return;
            }

            var go = new GameObject(TabNamePrefix + "Slide", typeof(RectTransform), typeof(Image));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(_tabBar, false);
            rt.SetAsLastSibling();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(TabUnderlineMinWidth, TabUnderlineHeight);
            rt.anchoredPosition = new Vector2(0f, TabUnderlineY);

            Image img = go.GetComponent<Image>();
            img.sprite = null;
            img.type = Image.Type.Simple;
            img.raycastTarget = false;
            img.color = ThemeUi.Accent;
            // 细横条同样走分级圆角：短边极小 → 自动落到最小档 Xs，两端自然收圆，不做直角硬边。
            ThemeUi.ApplyRounded(img, RoundRadius.Xs);

            _tabSlide = img;
            _tabSlideRt = rt;
            _tabSlidePlaced = false;
            _tabSlidePage = -1;
            go.SetActive(false);
        }

        /// <summary>Vanilla 用：滑条整体收进隐藏态，同时清空「已就位」标记，切回主题时重新直接落位。</summary>
        private static void HideTabSlide()
        {
            if (_tabSlide != null && _tabSlide.gameObject.activeSelf)
            {
                _tabSlide.gameObject.SetActive(false);
            }

            _tabSlidePlaced = false;
        }

        /// <summary>
        /// 驱动共享滑条：换页时从当前实时位置/宽度平滑推到新目标，同页重排只更新终点不打断动画。
        /// 时间基准用 unscaledDeltaTime，菜单暂停时也照常走完。
        /// </summary>
        private static void DriveTabSlide(int page, float targetX, float width, float height)
        {
            EnsureTabSlide();
            if (_tabSlideRt == null || _tabSlide == null)
            {
                return;
            }

            if (_tabSlidePage != page)
            {
                _tabSlidePage = page;
                _tabSlideFromX = _tabSlidePlaced ? _tabSlideX : targetX;
                _tabSlideFromW = _tabSlidePlaced ? _tabSlideW : width;
                _tabSlideToX = targetX;
                _tabSlideToW = width;
                // 首次上屏不滑动：打开设置页时横线直接就位，不从上一个位置滑进来。
                _tabSlideT = _tabSlidePlaced ? 0f : 1f;
                _tabSlideAnimating = _tabSlidePlaced;
            }
            else
            {
                _tabSlideToX = targetX;
                _tabSlideToW = width;
                if (!_tabSlideAnimating)
                {
                    _tabSlideX = targetX;
                    _tabSlideW = width;
                }
            }

            StepTabSlide();

            if (!_tabSlide.gameObject.activeSelf)
            {
                _tabSlide.gameObject.SetActive(true);
            }

            // 切主题时横线颜色跟着 ThemeUi 走（Accent 本体），不必重建节点。
            if (_tabSlide.color != ThemeUi.Accent)
            {
                _tabSlide.color = ThemeUi.Accent;
            }

            _tabSlideRt.sizeDelta = new Vector2(_tabSlideW, height);
            _tabSlideRt.anchoredPosition = new Vector2(_tabSlideX, TabUnderlineY);
            _tabSlidePlaced = true;
        }

        /// <summary>
        /// 推进共享滑条一帧：位置与宽度同时插值，曲线取动效层的强调型减速，时长取 SlideDuration。
        /// 每帧由 Tick 的轻路径驱动，换页后不会因为重活闸门没到点而卡在半路。
        /// </summary>
        private static void StepTabSlide()
        {
            if (!_tabSlideAnimating)
            {
                return;
            }

            if (_tabSlideFrame == Time.frameCount)
            {
                return;
            }

            _tabSlideFrame = Time.frameCount;

            _tabSlideT += Time.unscaledDeltaTime / Mathf.Max(0.01f, TabSlideDuration);
            float k = _tabSlideT >= 1f ? 1f : UiMotion.CurveValue(TabSlideCurve, Mathf.Clamp01(_tabSlideT));
            _tabSlideX = Mathf.LerpUnclamped(_tabSlideFromX, _tabSlideToX, k);
            _tabSlideW = Mathf.LerpUnclamped(_tabSlideFromW, _tabSlideToW, k);
            if (_tabSlideT >= 1f)
            {
                _tabSlideAnimating = false;
                _tabSlideX = _tabSlideToX;
                _tabSlideW = _tabSlideToW;
            }

            if (_tabSlideRt != null)
            {
                _tabSlideRt.sizeDelta = new Vector2(_tabSlideW, TabUnderlineHeight);
                _tabSlideRt.anchoredPosition = new Vector2(_tabSlideX, TabUnderlineY);
            }
        }

        /// <summary>
        /// 颜色过渡通道：登记新目标色，返回"此刻该显示的颜色"。
        /// 目标第一次出现时从实时值重新起步，动画途中再次改目标也不会回弹。
        /// </summary>
        private static Color SetTabGoal(int index, Color[] from, Color[] shown, Color[] goalArr, Color[] seen, float[] progress, bool[] init, Color goal)
        {
            if (index < 0 || index >= from.Length)
            {
                return goal;
            }

            if (!init[index])
            {
                init[index] = true;
                from[index] = goal;
                shown[index] = goal;
                goalArr[index] = goal;
                seen[index] = goal;
                progress[index] = 1f;
                return goal;
            }

            if (seen[index] != goal)
            {
                seen[index] = goal;
                goalArr[index] = goal;
                from[index] = shown[index];
                progress[index] = 0f;
            }

            if (progress[index] >= 1f)
            {
                shown[index] = goalArr[index];
            }

            return shown[index];
        }

        /// <summary>
        /// 清空标签配色过渡通道：通道回到"未起步"状态，下次非 Vanilla 时从当下颜色重新插值，
        /// 不会把上一轮主题态的实时色带到原版外观里。
        /// </summary>
        private static void ResetTabColorMotion()
        {
            for (int i = 0; i < TabTextInit.Length; i++)
            {
                TabTextInit[i] = false;
                TabTextProgress[i] = 1f;
                TabBgInit[i] = false;
                TabBgProgress[i] = 1f;
            }
        }

        /// <summary>推进单个通道一帧；返回 true 表示本帧有变化需要写回控件。</summary>
        private static bool StepTabColor(int index, Color[] from, Color[] shown, Color[] goalArr, float[] progress, bool[] init, float dt)
        {
            if (!init[index] || progress[index] >= 1f)
            {
                return false;
            }

            progress[index] = Mathf.Min(1f, progress[index] + dt / Mathf.Max(0.01f, TabColorDuration));
            if (progress[index] >= 1f)
            {
                shown[index] = goalArr[index];
            }
            else
            {
                float k = UiMotion.CurveValue(TabColorCurve, progress[index]);
                shown[index] = Color.LerpUnclamped(from[index], goalArr[index], k);
            }

            return true;
        }

        /// <summary>
        /// 每帧轻量推进：标签文字色与底块色的过渡都在这里跑。
        /// 只在设置面板可见时执行，且 Vanilla 一律不插值（原版外观保持模板原色，一帧都不许被改写）。
        /// </summary>
        private static void AdvanceTabColorMotion()
        {
            if (ThemeUi.Vanilla)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < TabLabelArr.Length; i++)
            {
                if (StepTabColor(i, TabTextFrom, TabTextShown, TabTextGoal, TabTextProgress, TabTextInit, dt)
                    && TabLabelArr[i] != null)
                {
                    TabLabelArr[i].color = TabTextShown[i];
                }

                if (StepTabColor(i, TabBgFrom, TabBgShown, TabBgGoal, TabBgProgress, TabBgInit, dt)
                    && TabBgArr[i] != null)
                {
                    TabBgArr[i].color = TabBgShown[i];
                }
            }
        }

        /// <summary>
        /// 把某个标签里模板自带的文字层彻底压掉（隐藏 + alpha 0 + 关 raycast）。
        /// 每帧幂等执行：原版面板重建或刷新时可能把它们重新激活，这里负责一直压住。
        /// </summary>
        private static int EnsureTemplateTextsHidden(int index)
        {
            if (index < 0 || index >= TabTemplateTextList.Length)
            {
                return 0;
            }

            List<TMP_Text> list = TabTemplateTextList[index];
            if (list == null)
            {
                return 0;
            }

            int hidden = 0;
            for (int i = 0; i < list.Count; i++)
            {
                TMP_Text t = list[i];
                if (t == null)
                {
                    continue;
                }

                // 自建标题不在这个列表里，不会误伤。
                if (t.gameObject.activeSelf)
                {
                    t.gameObject.SetActive(false);
                }

                hidden++;
            }

            return hidden;
        }

        /// <summary>渲染前再校准一次文字色，防止原版面板在帧末把标题颜色改回去。</summary>
        private static void OnTabTextPreRender(TMP_TextInfo info)
        {
            if (info == null || info.textComponent == null || _tabTextGuard)
            {
                return;
            }

            // Vanilla：原版不改变 —— 顶部标签的文字颜色一律交回原版脚本，本模组不做渲染前校准。
            if (ThemeUi.Vanilla)
            {
                return;
            }

            TMP_Text text = info.textComponent;

            int index = -1;
            for (int i = 0; i < TabTextList.Length; i++)
            {
                List<TMP_Text> list = TabTextList[i];
                if (list == null)
                {
                    continue;
                }

                if (list.Contains(text))
                {
                    index = i;
                    break;
                }
            }

            if (index < 0)
            {
                return;
            }

            _tabTextGuard = true;
            try
            {
                ApplyTabTextColor(text, index == (int)_current ? TabActiveTextColor : TabIdleTextColor, null);
            }
            finally
            {
                _tabTextGuard = false;
            }
        }

        /// <summary>
        /// 改某个标签下所有文字层的颜色，返回改到的层数。
        /// detail 非空时把每个文字对象名、目标色与改后实际颜色写进去，用于核对「改的是不是屏幕上可见的那层」。
        /// </summary>
        private static int RecolorTabTexts(int index, Color target, System.Text.StringBuilder detail)
        {
            int count = 0;

            // 顶部标签靠亮橙 vs 半透明暗橙区分选中态，这里不能把 alpha 强行拉满；
            // 仅当传入完全透明时兜底为不透明，避免文字彻底看不见。
            if (target.a <= 0.02f)
            {
                target.a = 1f;
            }

            List<TMP_Text> tmps = TabTextList[index];
            if (tmps != null)
            {
                for (int k = 0; k < tmps.Count; k++)
                {
                    TMP_Text t = tmps[k];
                    if (t == null)
                    {
                        continue;
                    }

                    ApplyTabTextColor(t, target, detail);
                    count++;
                }
            }

            List<Text> legacy = TabLegacyTextList[index];
            if (legacy != null)
            {
                for (int k = 0; k < legacy.Count; k++)
                {
                    Text t = legacy[k];
                    if (t == null)
                    {
                        continue;
                    }

                    // 同样先记原色，切回原版时这层文字要回到模板原色。
                    RememberColor(t);

                    if (t.color != target)
                    {
                        t.color = target;
                    }

                    count++;
                    if (detail != null)
                    {
                        if (detail.Length > 0)
                        {
                            detail.Append("; ");
                        }

                        detail.Append(t.name).Append("(UI.Text)=").Append(ColorText(t.color));
                    }
                }
            }

            return count;
        }

        /// <summary>把标签文字的共享材质还回模板原本那一份（仅在切回 Vanilla 时用）。</summary>
        private static void RestoreTabTextMaterial(TMP_Text text)
        {
            Material original;
            if (!_origTabMats.TryGetValue(text.GetInstanceID(), out original) || original == null)
            {
                return;
            }

            if (text.fontSharedMaterial != original)
            {
                text.fontSharedMaterial = original;
                text.SetMaterialDirty();
            }
        }

        /// <summary>
        /// 单个 TMP 文字层改色。TMP 的最终颜色 = 顶点色 × 材质 _FaceColor，
        /// 模板材质自带橙色底（RGB 约 254,101,22）时只改顶点色仍会显示橙色，
        /// 所以这里同时把顶点色、faceColor 和实例材质的 _FaceColor 一起归位。
        /// </summary>
        private static void ApplyTabTextColor(TMP_Text text, Color target, System.Text.StringBuilder detail)
        {
            if (text == null)
            {
                return;
            }

            // Vanilla：原版不改变 —— 顶点色、faceColor、实例材质 _FaceColor 一律不动，配色全交原版。
            // 但本模组之前可能已经把材质换成白色实例，这里要先还回原材质，否则原版橙字会顶成白字。
            if (ThemeUi.Vanilla)
            {
                RestoreTabTextMaterial(text);
                return;
            }

            RememberColor(text);

            if (text.color != target)
            {
                text.color = target;
            }

            if (text.faceColor != target)
            {
                text.faceColor = target;
            }

            if (text.enableVertexGradient)
            {
                // 顶点渐变的四个角会盖掉 color，直接关掉，保证只有一种文字色。
                text.enableVertexGradient = false;
            }

            // 关键修正：TMP 渲染用的是 fontSharedMaterial，只改 fontMaterial 返回的实例不会生效，
            // 模板橙色 _FaceColor 就是这样一直压在顶点色上（日志白字、屏幕橙字）。
            // 这里改成「从 shared 造一个实例 → _FaceColor 归白 → 再挂回 shared」。
            Material shared = text.fontSharedMaterial;
            if (shared != null && shared.HasProperty("_FaceColor"))
            {
                Color face = shared.GetColor("_FaceColor");
                if (face.r < 0.999f || face.g < 0.999f || face.b < 0.999f)
                {
                    int matKey = text.GetInstanceID();
                    if (!_origTabMats.ContainsKey(matKey))
                    {
                        _origTabMats[matKey] = shared;
                    }

                    var instance = new Material(shared);
                    instance.name = shared.name + "_LethalMenuUITabText";
                    instance.SetColor("_FaceColor", Color.white);
                    text.fontSharedMaterial = instance;
                    text.SetMaterialDirty();
                }
            }

            // CanvasRenderer 的颜色是整层乘法，被别的脚本写成橙色时顶点色再白也没用，这里一并归白。
            if (text.canvasRenderer != null && text.canvasRenderer.GetColor() != Color.white)
            {
                text.canvasRenderer.SetColor(Color.white);
            }

            if (detail != null)
            {
                if (detail.Length > 0)
                {
                    detail.Append("; ");
                }

                Material renderMat = text.fontSharedMaterial;
                detail.Append(text.name).Append('=').Append(ColorText(text.color))
                      .Append(" 共享材质=").Append(renderMat != null ? renderMat.name : "<无>")
                      .Append(" 材质底=").Append(renderMat != null && renderMat.HasProperty("_FaceColor") ? ColorText(renderMat.GetColor("_FaceColor")) : "<无名>")
                      .Append(" 画布色=").Append(text.canvasRenderer != null ? ColorText(text.canvasRenderer.GetColor()) : "<无>");
            }
        }


        /// <summary>
        /// 把某个标签下递归收集到的 Image / RawImage 全部改成目标底色，返回改色层数。
        /// detail 非空时把每层的路径与实际颜色写进去，便于核对到底改了哪些对象。
        /// </summary>
        private static int RecolorTabGraphics(int index, Color background, System.Text.StringBuilder detail)
        {
            List<Graphic> list = TabGraphicList[index];
            if (list == null)
            {
                return 0;
            }

            Color target = background;
            target.a = 1f;

            int count = 0;
            for (int k = 0; k < list.Count; k++)
            {
                Graphic g = list[k];
                if (g == null)
                {
                    continue;
                }

                // 文字层单独改，这里只处理底图类绘制层。
                if (g is TextMeshProUGUI)
                {
                    continue;
                }

                // 改之前把模板层原色记一份：切回原版时整棵树一起还回去。
                RememberColor(g);

                if (g.color != target)
                {
                    g.color = target;
                }

                count++;
                if (detail != null)
                {
                    if (count > 1)
                    {
                        detail.Append(' ');
                    }

                    detail.Append(PathOf(g.transform)).Append('=').Append(ColorText(g.color));
                }
            }

            return count;
        }

        /// <summary>颜色转日志文本，便于核对改色是否真的落到对象上。</summary>
        private static string ColorText(Color c)
        {
            return "(" + c.r.ToString("F3") + "," + c.g.ToString("F3") + "," + c.b.ToString("F3") + "," + c.a.ToString("F3") + ")";
        }

        /// <summary>设置页层级导出（原 SettingsDump 的职责），改为直接复用 UiDump 的通用导出。</summary>
        private static void DumpSettings()
        {
            try
            {
                var cfg = LethalMenuUIPlugin.CfgDumpSettingsHierarchy;
                if (cfg == null || !cfg.Value || _panel == null)
                {
                    return;
                }

                // 刚摆完行，矩形坐标要等画布刷新才准；先强制刷新一次，导出的屏幕坐标才对得上。
                Canvas.ForceUpdateCanvases();
                UiDump.DumpTransform(_panel, LethalMenuUIPlugin.DumpDir, "SettingsPanel");
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 设置页层级导出失败: " + e.Message);
            }
        }

        // ---------------- 验收自检（selftest.txt 触发，正常游玩完全不生效） ----------------

        /// <summary>
        /// 插件目录下存在 selftest.txt 时，自动打开设置页 → 逐页切换 → 用游戏自身的
        /// ScreenCapture 出图，并把每页的标签/下划真实屏幕几何写进日志。
        /// 这条通道不依赖模拟点击与桌面截图，用于实机验收四页与选中下划线跟随。
        /// </summary>
        private static void DriveSelfTest()
        {
            if (!_selfTestLoaded)
            {
                LoadSelfTest();
            }

            if (_selfTestState < 0)
            {
                return;
            }

            try
            {
                // 阶段 0：把设置面板打开（没有自建根就一直重试）。
                if (_selfTestState == 0)
                {
                    if (_root != null)
                    {
                        _selfTestState = 1;
                        _selfTestPage = 0;
                        _selfTestWait = 30;
                        LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 验收自检：设置页已就绪，开始逐页切换与出图");
                        return;
                    }

                    // 只在主菜单里尝试：加载场景（InitSceneLaunchOptions 等）帧率高、面板还不存在，
                    // 以前在那里空转 900 帧就把自检放弃了，实机上永远等不到结果。
                    string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                    if (sceneName != "MainMenu")
                    {
                        _selfTestOpenTries = 0;
                        return;
                    }

                    _selfTestOpenTries++;
                    if (_selfTestOpenTries == 1 || _selfTestOpenTries % 20 == 0)
                    {
                        LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 验收自检：尝试打开设置面板，第 " + _selfTestOpenTries + " 次");
                        TryOpenSettingsPanel();
                    }

                    if (_selfTestOpenTries > 3000)
                    {
                        _selfTestState = -1;
                        LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 验收自检放弃：连续 " + _selfTestOpenTries + " 帧未能打开设置面板");
                    }

                    return;
                }

                // 阶段 1：切到第 N 页。
                if (_selfTestState == 1)
                {
                    if (_selfTestWait > 0)
                    {
                        _selfTestWait--;
                        return;
                    }

                    Show(AllPages[_selfTestPage]);
                    _selfTestState = 2;
                    _selfTestWait = 12;
                    return;
                }

                // 阶段 2：等布局稳定后出图并记录几何。
                if (_selfTestState == 2)
                {
                    if (_selfTestWait > 0)
                    {
                        _selfTestWait--;
                        return;
                    }

                    SettingsPage page = AllPages[_selfTestPage];
                    string file = System.IO.Path.Combine(
                        _selfTestDir,
                        string.Format("page{0}_{1}_{2}.png", _selfTestPage + 1, page, DateTime.Now.ToString("HHmmss")));
                    ScreenCapture.CaptureScreenshot(file);
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 验收自检：已请求截图 " + file);
                    LogSelfTestPage(_selfTestPage);

                    _selfTestPage++;
                    if (_selfTestPage >= AllPages.Length)
                    {
                        _selfTestState = 3;
                        _selfTestWait = 40;
                    }
                    else
                    {
                        _selfTestState = 1;
                        _selfTestWait = 8;
                    }

                    return;
                }

                // 阶段 3：收尾，把标记文件改名，避免下次启动重复自检。
                if (_selfTestState == 3 && _selfTestWait-- <= 0)
                {
                    FinishSelfTest();
                }
            }
            catch (Exception e)
            {
                _selfTestState = -1;
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 验收自检异常：" + e);
            }
        }

        private static void LoadSelfTest()
        {
            _selfTestLoaded = true;

            try
            {
                string dir = System.IO.Path.GetDirectoryName(typeof(SettingsUi).Assembly.Location);
                string marker = System.IO.Path.Combine(dir, SelfTestFileName);
                if (!System.IO.File.Exists(marker))
                {
                    return;
                }

                string target = System.IO.File.ReadAllText(marker).Trim();
                _selfTestDir = string.IsNullOrEmpty(target) ? dir : target;
                System.IO.Directory.CreateDirectory(_selfTestDir);
                _selfTestState = 0;
                _selfTestPage = 0;
                _selfTestOpenTries = 0;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 验收自检已装载，截图目录=" + _selfTestDir);
            }
            catch (Exception e)
            {
                _selfTestState = -1;
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 验收自检装载失败：" + e.Message);
            }
        }

        /// <summary>打开原版设置面板：优先走 MenuManager.EnableUIPanel，失败则直接激活面板对象。</summary>
        private static void TryOpenSettingsPanel()
        {
            try
            {
                Transform panel = null;
                foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>())
                {
                    if (t == null || t.name != "SettingsPanel" || !t.gameObject.scene.IsValid())
                    {
                        continue;
                    }

                    panel = t;
                    break;
                }

                if (panel == null)
                {
                    return;
                }

                if (panel.gameObject.activeInHierarchy)
                {
                    RequestBuild(panel);
                    return;
                }

                var mm = UnityEngine.Object.FindObjectOfType<MenuManager>();
                if (mm != null)
                {
                    var mi = typeof(MenuManager).GetMethod(
                        "EnableUIPanel",
                        System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.Public
                        | System.Reflection.BindingFlags.NonPublic);
                    if (mi != null)
                    {
                        mi.Invoke(mm, new object[] { panel.gameObject });
                        if (panel.gameObject.activeInHierarchy)
                        {
                            RequestBuild(panel);
                            return;
                        }
                    }
                }

                panel.gameObject.SetActive(true);
                RequestBuild(panel);
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 验收自检打开设置面板失败：" + e.Message);
            }
        }

        /// <summary>输出某一页的标签/下划线真实屏幕几何，用来验证下划线只在选中项、并跟随切页。</summary>
        private static void LogSelfTestPage(int index)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("[LethalMenuUI] 验收自检 第 ").Append(index + 1).Append("/4 页：")
                .Append(AllPages[index]).Append("，当前页=").Append(_current);

            for (int i = 0; i < AllPages.Length; i++)
            {
                sb.Append("；").Append(AllPages[i]);

                Vector2 tmin, tmax;
                bool hasTab = TryScreenRect(TabRtArr[i], out tmin, out tmax);
                sb.Append(hasTab
                    ? string.Format(" 标签中心x={0:F1} 区间=[{1:F0},{2:F0}]", (tmin.x + tmax.x) * 0.5f, tmin.x, tmax.x)
                    : " 标签缺");

                Image ul = TabUnderlineArr[i];
                if (ul == null)
                {
                    sb.Append(" 无下划线对象");
                    continue;
                }

                if (!ul.gameObject.activeSelf)
                {
                    sb.Append(" 下划线=关");
                    continue;
                }

                Vector2 umin, umax;
                if (TryScreenRect(ul.rectTransform, out umin, out umax))
                {
                    sb.Append(string.Format(
                        " 下划线=开 宽={0:F0}px 高={1:F1}px 中心x={2:F1} y=[{3:F0},{4:F0}]",
                        umax.x - umin.x, umax.y - umin.y, (umin.x + umax.x) * 0.5f, umin.y, umax.y));
                }
                else
                {
                    sb.Append(" 下划线=开(矩形不可测)");
                }
            }

            LethalMenuUIPlugin.L.LogInfo(sb.ToString());
        }

        private static void FinishSelfTest()
        {
            _selfTestState = -1;

            try
            {
                string dir = System.IO.Path.GetDirectoryName(typeof(SettingsUi).Assembly.Location);
                string marker = System.IO.Path.Combine(dir, SelfTestFileName);
                string done = System.IO.Path.Combine(dir, SelfTestDoneName);
                if (System.IO.File.Exists(done))
                {
                    System.IO.File.Delete(done);
                }

                if (System.IO.File.Exists(marker))
                {
                    System.IO.File.Move(marker, done);
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 验收自检收尾失败：" + e.Message);
            }

            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 验收自检完成：四页截图已写入 " + _selfTestDir);
        }
    }

    /// <summary>
    /// 底部按钮色块皮肤：默认米白底深字，指针悬停/按下时金色底白字，移出后回到默认。
    /// 只换颜色，不接管点击——按钮自身的 Button.onClick 原样保留。
    /// </summary>
    internal sealed class BottomButtonSkin : MonoBehaviour,
        UnityEngine.EventSystems.IPointerEnterHandler,
        UnityEngine.EventSystems.IPointerExitHandler,
        UnityEngine.EventSystems.IPointerDownHandler,
        UnityEngine.EventSystems.IPointerUpHandler
    {
        // 主题参数在本类里做一层薄包装：设置页的同名私有常量本类够不着。
        private static Color ActiveTextColor { get { return ThemeUi.Tokens.OnSurface; } }
        private static Color TransparentColor { get { return ThemeUi.Clear; } }
        private static float UnderlineHeight { get { return ThemeUi.TabUnderlineHeight; } }
        private static float UnderlineY { get { return ThemeUi.TabUnderlineY; } }
        private const float UnderlineMinWidth = 24f;

        private Image _bg;
        private TMP_Text _label;
        private List<TMP_Text> _hidden;
        private bool _hover;
        private Color _idleBg;
        private Color _activeBg;
        private Color _idleText;
        private Color _activeText;

        // Minimal 专用：原版按钮的过渡方式与自身底图颜色只记录一次，
        // 切回 Classic 时原样写回，另一套主题的悬停/按下外观一点不动。
        private Selectable _selectable;
        private Image[] _nativeBgs;
        private Color[] _nativeBgColors;
        private bool[] _nativeIsHighlight;
        private bool[] _nativeActive;
        private Selectable.Transition _nativeTransition;
        private bool _captured;
        private bool _minimalApplied;
        private int _nativeLogged;

        // Vanilla 专用：原版文字颜色只记一次，主题切回 Vanilla 时原样写回。
        private Color _nativeLabelColor;
        private bool _nativeLabelCaptured;

        // 选中横杠：与设置页顶部四标签同款（同色、同粗细、同纵向位置），
        // 只表达「当前项」，不再靠整块橙色底。
        private Image _underline;
        private RectTransform _underlineRt;

        public void Bind(Image bg, TMP_Text label, List<TMP_Text> hidden, Color idleBg, Color activeBg, Color idleText, Color activeText)
        {
            _bg = bg;
            _label = label;
            _hidden = hidden;
            _idleBg = idleBg;
            _activeBg = activeBg;
            _idleText = idleText;
            _activeText = activeText;
            CaptureNative();
            CreateUnderline();

            // Vanilla：原版不改变，绑定时就按快照还原，不写任何主题色。
            if (ThemeUi.Vanilla)
            {
                ApplyVanilla();
                return;
            }

            ApplyColors(false);
            ApplyTheme(true);
        }

        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
        {
            ApplyColors(true);
        }

        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData)
        {
            ApplyColors(false);
        }

        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData eventData)
        {
            ApplyColors(true);
        }

        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData eventData)
        {
            ApplyColors(_hover);
        }

        private void Update()
        {
            // Vanilla：原版不改变。连文字层都交回游戏原版（自建英文层与横杠全部收起），
            // 每帧幂等还原，防止原版脚本刷色或主题残留。
            if (ThemeUi.Vanilla)
            {
                ApplyVanilla();
                return;
            }

            // 原版面板可能每帧把模板文字层重新激活，这里幂等压回去。
            if (_hidden != null)
            {
                for (int i = 0; i < _hidden.Count; i++)
                {
                    TMP_Text t = _hidden[i];
                    if (t != null && t.gameObject.activeSelf)
                    {
                        t.gameObject.SetActive(false);
                    }
                }
            }

            // 从 Vanilla 切回来时自建文字层要重新露面。
            if (_label != null && !_label.gameObject.activeSelf)
            {
                _label.gameObject.SetActive(true);
            }

            // 主题切换立刻生效：Minimal 只留裸字与横杠，Classic 原样还原。
            ApplyTheme(false);

            if (!ThemeUi.Vanilla)
            {
                // Minimal：没有底块 → 去掉圆角，回到直角透明热区。
                if (ThemeUi.Minimal && _bg != null)
                {
                    ThemeUi.ApplySquare(_bg);
                }

                // 原版按钮会在初始化/选中后把自身底图重新刷成橙色（返回按钮尤其明显，
                // 它是面板默认选中项），所以这里每帧幂等地把原版底图压回全透明，
                // 而不是只靠主题切换那一次。只写有变化的项，常态零分配。
                if (_nativeBgs != null)
                {
                    for (int i = 0; i < _nativeBgs.Length; i++)
                    {
                        Image native = _nativeBgs[i];
                        if (native == null)
                        {
                            continue;
                        }

                        // 原版选中高亮块由它自己的脚本每帧刷橙色，改颜色会被覆盖回去，
                        // 这里直接把这块整层关掉；其余原版底图则压成透明。
                        if (_nativeIsHighlight != null && i < _nativeIsHighlight.Length && _nativeIsHighlight[i])
                        {
                            if (native.gameObject.activeSelf)
                            {
                                if (_nativeLogged < 3)
                                {
                                    _nativeLogged++;
                                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 底部按钮原版选中高亮块已关闭：" + native.name);
                                }

                                native.gameObject.SetActive(false);
                            }

                            continue;
                        }

                        if (native.color.a <= 0f)
                        {
                            continue;
                        }

                        if (_nativeLogged < 3)
                        {
                            _nativeLogged++;
                            Color c0 = native.color;
                            LethalMenuUIPlugin.L.LogInfo(
                                "[LethalMenuUI] 底部按钮原版底图再次上色，已压透明：" + native.name
                                + " 原色=RGBA(" + c0.r.ToString("F2") + ", " + c0.g.ToString("F2")
                                + ", " + c0.b.ToString("F2") + ", " + c0.a.ToString("F2") + ")");
                        }

                        native.color = ThemeUi.WithAlpha(native.color, 0f);
                    }
                }

                // Minimal：自建底图全透明，只剩裸字 + 横杠；
                // Classic：自建底图铺深红块（悬停提亮一档）+ 1px 橙色细边。
                if (_bg != null)
                {
                    Color want = ThemeUi.Minimal
                        ? TransparentColor
                        : (_hover ? _activeBg : _idleBg);
                    // 底色不再一帧硬切：按动效层的悬停时长做帧率无关的指数逼近，悬停/移出都有一小段过渡。
                    FadeBackground(want);

                    // 细边只在 Classic 有；Minimal 是「无边框」定义，必须显式摘掉。
                    // Classic 统一圆角九宫格，边线随悬停/选中亮度变化（与主菜单/ESC 同一规则）。
                    if (!ThemeUi.Minimal)
                    {
                        ThemeUi.ApplyRounded(_bg, RoundRadius.Md);
                    }
                    SettingsUi.SetSkinOutline(_bg, !ThemeUi.Minimal, ((_hover || IsSelected()) ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant));
                }

                if (_label != null && _label.color != ActiveTextColor)
                {
                    _label.color = ActiveTextColor;
                }

                // Minimal 的选中态只靠文字下方的橙色横杠表达（与顶部四标签同一套样式），
                // 不出现整块橙色底；Classic 靠色块与描边表达，横杠开关由 ThemeUi.ShowUnderline 统一决定。
                // 按钮尺寸、热区、点击全都没动。
                RefreshUnderline(_hover || IsSelected());
                return;
            }

            // 非悬停态每帧拉回默认配色，防止原版重建把这层颜色改掉。
            if (!_hover)
            {
                if (_bg != null && _bg.color != _idleBg)
                {
                    FadeBackground(_idleBg);
                }

                if (_label != null && _label.color != _idleText)
                {
                    _label.color = _idleText;
                }
            }
        }

        /// <summary>
        /// 底色向目标色收敛：主题态用指数逼近（与帧率无关，整套动效保持同一手感），
        /// 原版态必须一帧到位，否则原版颜色会被拖出一条不属于原版的过渡。
        /// </summary>
        private void FadeBackground(Color want)
        {
            if (_bg == null)
            {
                return;
            }

            if (ThemeUi.Vanilla)
            {
                if (_bg.color != want)
                {
                    _bg.color = want;
                }

                return;
            }

            float dt = Time.unscaledDeltaTime;
            float k = dt <= 0f ? 1f : 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, UiMotion.HoverDuration));
            Color next = UiMotion.LerpColor(_bg.color, want, k);

            // 指数逼近只会无限接近，差值落到位就直接锁定目标色，避免这里每帧都写一次颜色。
            if (Mathf.Abs(next.r - want.r) < 0.004f
                && Mathf.Abs(next.g - want.g) < 0.004f
                && Mathf.Abs(next.b - want.b) < 0.004f
                && Mathf.Abs(next.a - want.a) < 0.004f)
            {
                next = want;
            }

            if (next != _bg.color)
            {
                _bg.color = next;
            }
        }

        private void ApplyColors(bool hover)
        {
            _hover = hover;

            if (_bg != null)
            {
                // Minimal 定义是无底块，这里也不能让 hover 把主题色块刷出来；目标色交给过渡通道。
                FadeBackground(ThemeUi.Minimal ? TransparentColor : (hover ? _activeBg : _idleBg));
                if (!ThemeUi.Minimal)
                {
                    // 悬停/移出即时切换边框亮度，与底块同帧生效。
                    SettingsUi.SetSkinOutline(_bg, true, ((hover) ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant));
                }
            }

            if (_label != null)
            {
                _label.color = hover ? _activeText : _idleText;
            }
        }

        /// <summary>记下原版按钮的过渡方式与自身底图颜色，供切回 Classic 时原样还原。</summary>
        private void CaptureNative()
        {
            if (_captured) return;
            _captured = true;

            _selectable = GetComponent<Selectable>();
            if (_selectable != null)
            {
                _nativeTransition = _selectable.transition;
            }

            var list = new List<Image>();
            Image[] all = GetComponentsInChildren<Image>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Image img = all[i];
                if (img == null || img == _bg) continue;
                list.Add(img);
            }

            _nativeBgs = list.ToArray();
            _nativeBgColors = new Color[_nativeBgs.Length];
            _nativeIsHighlight = new bool[_nativeBgs.Length];
            _nativeActive = new bool[_nativeBgs.Length];
            for (int i = 0; i < _nativeBgs.Length; i++)
            {
                _nativeBgColors[i] = _nativeBgs[i].color;
                _nativeIsHighlight[i] = _nativeBgs[i].name.IndexOf("SelectionHighlight", System.StringComparison.OrdinalIgnoreCase) >= 0;
                _nativeActive[i] = _nativeBgs[i].gameObject.activeSelf;
            }

            // 原版字色也记一份：Vanilla 主题要求「原版不改变」，连字色都必须是原版的，
            // 而 Classic / Minimal 都会把文字改成主题色。
            if (_label != null)
            {
                _nativeLabelColor = _label.color;
                _nativeLabelCaptured = true;
            }
        }

        /// <summary>
        /// Vanilla 主题：把这只按钮还原成原版外观（幂等）。过渡方式、原版底图颜色与显隐、原版字色
        /// 全部按快照写回，本模组加的选中横杠收起。热区、尺寸、onClick 一律不动。
        /// </summary>
        private void ApplyVanilla()
        {
            if (!_captured) CaptureNative();

            if (_selectable != null)
            {
                _selectable.transition = _nativeTransition;
            }

            if (_nativeBgs != null && _nativeBgColors != null)
            {
                for (int i = 0; i < _nativeBgs.Length && i < _nativeBgColors.Length; i++)
                {
                    if (_nativeBgs[i] != null && _nativeBgs[i].color != _nativeBgColors[i])
                    {
                        _nativeBgs[i].color = _nativeBgColors[i];
                    }
                }
            }

            if (_nativeBgs != null && _nativeActive != null)
            {
                for (int i = 0; i < _nativeBgs.Length && i < _nativeActive.Length; i++)
                {
                    Image img = _nativeBgs[i];
                    if (img == null) continue;
                    if (img.gameObject.activeSelf != _nativeActive[i])
                    {
                        img.gameObject.SetActive(_nativeActive[i]);
                    }
                }
            }

            if (_label != null && _nativeLabelCaptured && _label.color != _nativeLabelColor)
            {
                _label.color = _nativeLabelColor;
            }

            // _bg 是本模组为 Classic / Minimal 准备的底板，原版没有这层，Vanilla 下保持全透明；
            // Classic 加的橙色细边也一并摘掉，防止还原后还留一圈橙框。
            if (_bg != null && _bg.color != TransparentColor)
            {
                _bg.color = TransparentColor;
            }

            if (_bg != null) ThemeUi.ApplySquare(_bg);
            SettingsUi.SetSkinOutline(_bg, false);

            // 文字层交回原版：自建英文层收起，原版模板文字重新显示（字色/字体/语言全归游戏）。
            if (_label != null && _label.gameObject.activeSelf)
            {
                _label.gameObject.SetActive(false);
            }

            if (_hidden != null)
            {
                for (int i = 0; i < _hidden.Count; i++)
                {
                    TMP_Text t = _hidden[i];
                    if (t != null && !t.gameObject.activeSelf)
                    {
                        t.gameObject.SetActive(true);
                    }
                }
            }

            HideUnderline();
        }

        /// <summary>建一根与顶部标签完全同款的横杠，挂在按钮中心正下方，不吃点击。</summary>
        private void CreateUnderline()
        {
            if (_underline != null) return;

            var go = new GameObject("LethalMenuUI.BottomUnderline", typeof(RectTransform), typeof(Image));
            _underlineRt = (RectTransform)go.transform;
            _underlineRt.SetParent(transform, false);
            _underlineRt.SetAsLastSibling();
            _underlineRt.anchorMin = new Vector2(0.5f, 0.5f);
            _underlineRt.anchorMax = new Vector2(0.5f, 0.5f);
            _underlineRt.pivot = new Vector2(0.5f, 0.5f);
            _underlineRt.localScale = Vector3.one;
            _underlineRt.sizeDelta = new Vector2(UnderlineMinWidth, UnderlineHeight);
            _underlineRt.anchoredPosition = new Vector2(0f, UnderlineY);

            _underline = go.GetComponent<Image>();
            _underline.sprite = null;
            _underline.type = Image.Type.Simple;
            _underline.raycastTarget = false;
            _underline.color = ThemeUi.Accent;
            go.SetActive(false);
        }

        /// <summary>
        /// 主题切换后立刻重放外观（构建时只应用过一次，不重放就会停在旧主题）。
        /// Vanilla 走还原，Classic / Minimal 强制 ApplyTheme 并重算横杠。
        /// </summary>
        internal void OnThemeChanged()
        {
            _minimalApplied = false;
            _nativeLogged = 0;

            if (ThemeUi.Vanilla)
            { ApplyVanilla(); return; }

            ApplyTheme(true);
            RefreshUnderline(_hover || IsSelected());
        }

        /// <summary>
        /// Minimal：关掉 ColorTint、把原版底图压成全透明，橙色整块就没有了；
        /// Classic：过渡与原底图颜色原样写回，横杠收起。
        /// </summary>
        private void ApplyTheme(bool force)
        {
            bool minimal = ThemeUi.Minimal;
            if (!force && minimal == _minimalApplied) return;
            _minimalApplied = minimal;

            if (minimal)
            {
                // 橙色整块就是 ColorTint 把原版底图染色染出来的，这里直接掐掉源头。
                if (_selectable != null && _selectable.transition != Selectable.Transition.None)
                {
                    _selectable.transition = Selectable.Transition.None;
                }

                if (_nativeBgs != null)
                {
                    for (int i = 0; i < _nativeBgs.Length; i++)
                    {
                        Image img = _nativeBgs[i];
                        if (img == null)
                        {
                            continue;
                        }

                        // 选中高亮块整层关掉（原版脚本每帧会给它刷橙色，改色无效）。
                        if (_nativeIsHighlight != null && i < _nativeIsHighlight.Length && _nativeIsHighlight[i])
                        {
                            if (img.gameObject.activeSelf)
                            {
                                img.gameObject.SetActive(false);
                            }

                            continue;
                        }

                        if (img.color.a > 0f)
                        {
                            img.color = ThemeUi.WithAlpha(img.color, 0f);
                        }
                    }
                }

                if (_bg != null && _bg.color != TransparentColor)
                {
                    _bg.color = TransparentColor;
                }

                if (_bg != null) ThemeUi.ApplySquare(_bg);

                if (_label != null && _label.color != ActiveTextColor)
                {
                    _label.color = ActiveTextColor;
                }

                SettingsUi.SetSkinOutline(_bg, false);
                return;
            }

            // ── Classic ──
            // 原版底图整层让位：Classic 的深红块与 1px 橙色细边一律由自建底图表达，
            // 这样常态/悬停的提亮完全在掌控里，也不会被原版 ColorTint 每帧刷回橙色。
            if (_selectable != null && _selectable.transition != Selectable.Transition.None)
            {
                _selectable.transition = Selectable.Transition.None;
            }

            if (_nativeBgs != null)
            {
                for (int i = 0; i < _nativeBgs.Length; i++)
                {
                    Image img = _nativeBgs[i];
                    if (img == null)
                    {
                        continue;
                    }

                    // 原版选中高亮块由它自己的脚本每帧刷橙色，改色无效，整层关掉。
                    if (_nativeIsHighlight != null && i < _nativeIsHighlight.Length && _nativeIsHighlight[i])
                    {
                        if (img.gameObject.activeSelf)
                        {
                            img.gameObject.SetActive(false);
                        }

                        continue;
                    }

                    if (img.color.a > 0f)
                    {
                        img.color = ThemeUi.WithAlpha(img.color, 0f);
                    }
                }
            }

            // 底色块：常态深红、悬停提亮一档；文字始终是主题橙。
            _idleBg = SettingsUi.ClassicBlockIdle;
            _activeBg = SettingsUi.ClassicBlockHover;
            _idleText = ActiveTextColor;
            _activeText = ActiveTextColor;

            if (_bg != null)
            {
                Color want = _hover ? _activeBg : _idleBg;
                if (_bg.color != want)
                {
                    _bg.color = want;
                }

                ThemeUi.ApplyRounded(_bg, RoundRadius.Md);
                SettingsUi.SetSkinOutline(_bg, true, ((_hover || IsSelected()) ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant));
            }

            if (_label != null && _label.color != ActiveTextColor)
            {
                _label.color = ActiveTextColor;
            }

            HideUnderline();
        }

        private bool IsSelected()
        {
            UnityEngine.EventSystems.EventSystem es = UnityEngine.EventSystems.EventSystem.current;
            return es != null && es.currentSelectedGameObject == gameObject;
        }

        /// <summary>横杠宽度跟文字实测宽度走，纵向贴文字下沿，样式与顶部标签一致。</summary>
        private void RefreshUnderline(bool active)
        {
            if (_underline == null) return;

            // 横线只在 Minimal 出现（与顶部四标签同一套开关）；Classic 用色块与边框表达选中，
            // Vanilla 连横线都不该有。
            if (!ThemeUi.ShowUnderline)
            {
                HideUnderline();
                return;
            }

            if (_underline.gameObject.activeSelf != active)
            {
                _underline.gameObject.SetActive(active);
            }

            if (!active) return;

            if (_underline.color != ThemeUi.Accent)
            {
                _underline.color = ThemeUi.Accent;
            }

            float width = UnderlineMinWidth;
            if (_label != null)
            {
                float pref = _label.preferredWidth;
                if (!float.IsNaN(pref) && !float.IsInfinity(pref) && pref > 1f)
                {
                    width = Mathf.Max(UnderlineMinWidth, pref - ThemeUi.Space2);
                }
            }

            var size = new Vector2(width, UnderlineHeight);
            if (_underlineRt.sizeDelta != size)
            {
                _underlineRt.sizeDelta = size;
            }

            var pos = new Vector2(0f, UnderlineY);
            if (_underlineRt.anchoredPosition != pos)
            {
                _underlineRt.anchoredPosition = pos;
            }
        }

        private void HideUnderline()
        {
            if (_underline != null && _underline.gameObject.activeSelf)
            {
                _underline.gameObject.SetActive(false);
            }
        }
    }
}
