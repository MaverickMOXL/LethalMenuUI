using System;
using System.Collections.Generic;
using UnityEngine;

namespace LethalMenuUI
{
    /// <summary>
    /// 界面主题。三套主题是同一套「外观槽位」的三种填法，除配色/底板/边框/选中指示外互不干涉：
    /// <list type="bullet">
    /// <item>Vanilla：原版不改变 —— 本模组一行外观都不写，颜色、底板、边框、字色、选中高亮全交给游戏原版。
    /// 布局类改造（按钮位置、横排、卡片化等）由各自开关决定，主题不参与。</item>
    /// <item>Classic：深红底色块 + 橙色细边框 + 橙色文字（原有风格，默认）。</item>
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
    /// 主题参数唯一来源。主菜单（MenuUi/BaconStyle）、设置页（SettingsUi）、ESC 面板（EscUi）都从这里取色和尺寸。
    /// 因此 BepInEx 配置里改了主题名之后，下一帧的幂等刷新就会套上新值，不需要重启游戏、也不需要重建 UI。
    /// </summary>
    internal static class ThemeUi
    {
        /// <summary>裸橙红，与设置页既有配色一致：RGB(254, 101, 22)。</summary>
        internal static readonly Color Accent = new Color(254f / 255f, 101f / 255f, 22f / 255f, 1f);

        /// <summary>未选中态的橙：同色降透明度，保持「同一根橙，只分亮暗」的观感。</summary>
        internal static readonly Color AccentIdle = new Color(254f / 255f, 101f / 255f, 22f / 255f, 0.5f);

        /// <summary>
        /// Minimal 下菜单文字专用橙：在 Accent 上提亮一档，保证裸橙字压在游戏画面上不糊；
        /// 下划线、指示条仍用 Accent，形成「字更亮、线更沉」的层次。Classic 不使用此色。
        /// </summary>
        internal static readonly Color AccentText = new Color(1f, 0.56f, 0.24f, 1f);

        /// <summary>空色：Image 设成它即「看不见但仍吃点击」，热区尺寸完全不变。</summary>
        internal static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

        // —— Classic 深红色板（唯一来源）——
        // 主菜单按钮、设置页标签/底部按钮、ESC 面板按钮三处界面全部取这一组值，所以
        // 「深红再暗一档」只需要改这里的数字，不用去三个文件里分别捞。
        //
        // 相对上一版（0.30 / 0.055 / 0.047）整体压暗：底色越沉，1px 橙边与橙字的对比越硬，
        // 远看是「暗红块 + 一圈橙线」，不像之前那样糊成一片发亮的红。
        // 三档之间仍然只差亮度，不换色相，保证悬停提亮是「同一根红往上走一格」。
        //
        // 实机两轮定值：0.155 时块几乎和压暗后的底板同色，按钮只剩橙边、块看不见；
        // 0.205 配上底板压到 0.18 才既有层次又整体比原版暗。
        internal static readonly Color ClassicBlockIdle = new Color(0.205f, 0.038f, 0.032f, 1f);
        internal static readonly Color ClassicBlockHover = new Color(0.320f, 0.062f, 0.052f, 1f);

        /// <summary>取不到控件自身原版 ColorTint 时的兜底色块，比常态色块再亮一丁点，保证仍看得出是深红。</summary>
        internal static readonly Color ClassicFillFallback = new Color(0.225f, 0.042f, 0.036f, 1f);

        /// <summary>Classic 底色块按悬停状态取值。</summary>
        internal static Color ClassicBlock(bool hover)
        {
            return hover ? ClassicBlockHover : ClassicBlockIdle;
        }

        // 字间距（TMP characterSpacing，单位 1/100 em）。
        // 曾经在 Minimal 下放宽到 12 / 8 想让排版松一点，但字距同样属于字形观感，
        // 中文字形是方块，拉开字距后整行会散掉，和原版一眼就能看出差别，所以两套主题都回到原版值。
        // 这两个常量保留下来只是为了让菜单 / 标签统一从这里取值，值必须与 Classic 原版一致。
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

        // 关于「裸橙字压在彩色画面上发飘」：上一版是靠给字形边缘加一层极细暗描边（outlineWidth=0.30）
        // 来解决的，但 TMP 描边写的是材质层的 SDF 外扩，属于改变字形：中文笔画密集，外扩后笔画
        // 之间的空隙被填平，观感就是「变粗 + 发虚 + 像发光」。现在这条路整体废弃，
        // 可读性只允许用字色对比度解决（见 ControlTipTextColor / AccentText），
        // 历史版本留下的描边由 FontGuard.RestoreEdge 恢复成原版 0。
        //
        // 右上角按钮指引（行走 / 冲刺 / 扫描 / 动作菜单 / 随机动作）是"提示"不是"操作"：原版半透明压在
        // 亮天花板或白墙上直接糊掉。Minimal 下只把字色改为接近纯白，底色块、位置、字号、字距、
        // 字重、字体资源、描边一律不动。
        internal static readonly Color ControlTipTextColor = new Color(1f, 1f, 1f, 1f);

        // 载入提示是"状态"不是"操作"，权重必须明显低于菜单项：橙色降到六成透，
        // 底下再垫一条极细横线，把"状态区"和"操作区"从视觉上切成两层。
        // 注意：这里只调颜色。字号缩放（曾经 0.72 倍）和字距放宽（曾经 18）都属于字形改动，已全部回退。
        internal static readonly Color LoadingTextColor = new Color(254f / 255f, 101f / 255f, 22f / 255f, 0.52f);
        internal static readonly Color LoadingRuleColor = new Color(254f / 255f, 101f / 255f, 22f / 255f, 0.22f);

        private static string _lastLoggedName = string.Empty;

        // ================= 主题解析缓存 =================
        // 之前 Current 每次访问都要读一次 ConfigEntry、Trim 一次、再做三次不区分大小写的字符串比较。
        // 而 DressAll / RefreshTabs / RefreshBottomSkins 每轮重活都会对每个控件问一次主题，
        // 一轮下来几百上千次解析，全花在同一件事上。现在只解析一次并缓存，
        // 只有 RealTime 模式收到配置变更时才失效重算。
        private static bool _cacheReady;
        private static ModeTheme _cached;

        // 生效模式同样只读一次配置。运行中改模式不生效（避免「实时改固定」这种自相矛盾的状态），
        // 想换模式跟换主题一样重启一次即可。
        private static bool _modeReady;
        private static bool _modeFixed;

        /// <summary>
        /// 主题生效模式是否「固定」：
        /// 固定 = 启动时读到的主题就是本次游戏的最终主题，运行中怎么改配置界面都不动，
        /// 要换主题必须重开游戏。代价是要大退，收益是全程零切换重排、绝不会看到旧的配色残留。
        /// </summary>
        internal static bool FixedMode
        {
            get
            {
                if (_modeReady) return _modeFixed;
                var entry = LethalMenuUIPlugin.CfgThemeMode;
                // 配置项还没 Bind 完就先按默认（实时）走，但绝不把它写进缓存：
                // 早期访问一旦把 _modeReady 顶住，Fixed 配置会被当成 RealTime 跑一整局，
                // 反过来 RealTime 也可能被锁成 Fixed，两种模式都失真。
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

        /// <summary>
        /// RealTime 模式下配置变更时调用：丢掉缓存，下一次访问重新读配置，界面当帧就能切过去。
        /// Fixed 模式下刻意什么都不做——主题已锁定，配置改了也不响，界面保持原样直到重启。
        /// </summary>
        internal static void InvalidateCache()
        {
            if (FixedMode)
            {
                return;
            }

            _cacheReady = false;
        }

        /// <summary>当前主题。配置值非法（手改 cfg 写错）时退化到 Classic，绝不让界面因为配置就崩。</summary>
        internal static ModeTheme Current
        {
            get
            {
                if (_cacheReady) return _cached;
                // 同上：配置项尚未 Bind 时给默认值但不落缓存，否则 Fixed 模式会把
                // 一个「不是启动时读到的那套主题」当成最终主题锁死到重开游戏。
                if (LethalMenuUIPlugin.CfgTheme == null) return ModeTheme.Classic;
                _cached = ParseTheme();
                _cacheReady = true;
                return _cached;
            }
        }

        internal static bool Minimal { get { return Current == ModeTheme.Minimal; } }

        internal static bool Vanilla { get { return Current == ModeTheme.Vanilla; } }

        /// <summary>
        /// 是否允许本模组接管外观。Vanilla 下所有模块的外观入口都必须在写第一笔之前早退，
        /// 只剩「还原原版」那一条路径可走；Classic / Minimal 各自按槽位表取色。
        /// </summary>
        internal static bool Styled { get { return Current != ModeTheme.Vanilla; } }

        /// <summary>
        /// 是否允许本模组接管布局。Vanilla 的准确定义是「不做改变」——
        /// 不只是颜色底板不写，按钮排布、行距、折叠、去箭头、页面淡入、船员列表卡片化这些
        /// 会动到原版界面的改动，在 Vanilla 下一律不执行，交回游戏原版自己的布局。
        /// </summary>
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
                        return "Classic（深红底色块 + 橙色细边框 + 橙色文字，原有风格）";
                }
            }
        }

        /// <summary>主菜单文字字距：两套主题都取原版 0，不因主题改变字形排布。</summary>
        internal static float MenuCharacterSpacing { get { return MenuSpacingOriginal; } }

        /// <summary>设置页标签字距：两套主题都取原版 3。</summary>
        internal static float TabCharacterSpacing { get { return TabSpacingClassic; } }

        internal static float TabUnderlineHeight { get { return Minimal ? TabUnderlineHeightMinimal : TabUnderlineHeightClassic; } }

        internal static float TabUnderlineY { get { return Minimal ? TabUnderlineYMinimal : TabUnderlineYClassic; } }

        /// <summary>设置页标签文字色：两套主题都是同一根橙，只是 Minimal 直接复用 Accent 常量。</summary>
        internal static Color TabActiveText { get { return Accent; } }

        internal static Color TabIdleText { get { return AccentIdle; } }

        /// <summary>主题变化时打一条日志（内容包含主题名与外观描述）；名字没变就不打，避免刷屏。</summary>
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

        /// <summary>强制打一条主题日志，用于启动时明确报告「这次跑的是哪套主题」。</summary>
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
    /// Classic 不给它套深红底橙框，Minimal 也不把底板/描边刷成全透明 —— 两套主题下都保持游戏原版外观。
    ///
    /// 目前只有一项：公告面板 NewsPanel（游戏自带）。按名字沿父链逐级匹配，
    /// 所以面板内部的所有子节点（压暗背景、深红底块、橙色细边框、插图、标题正文、「继续进行」按钮）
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

        // 父链深度上限：主菜单层级不到 10 层，32 足够，绝不会因为异常层级结构死循环。
        private const int MaxDepth = 32;

        private static bool _logged;

        // 判定结果缓存：主题重活每 0.25 秒就要对每个按钮的整条父链取一次 name，
        // 而 Transform.name 每取一次都会分配一个新字符串。按实例 ID 记住结论后，
        // 同一个节点只在第一次判定时付一次字符串代价，之后是纯字典查表。
        private static readonly Dictionary<int, bool> VerdictCache = new Dictionary<int, bool>(128);

        /// <summary>节点被销毁重建后清空判定缓存（Rebind 时调用），避免实例 ID 复用造成误判。</summary>
        internal static void InvalidateCache()
        {
            if (VerdictCache.Count > 0) VerdictCache.Clear();
        }

        /// <summary>名字是否属于黑名单根。</summary>
        private static bool IsRootName(string name)
        {
            for (int i = 0; i < RootNames.Length; i++)
            {
                if (string.Equals(name, RootNames[i], StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        /// <summary>节点自身或任一祖先命中黑名单 → true（该节点不参与主题改写）。</summary>
        internal static bool IsExcluded(Transform t)
        {
            if (t == null) return false;

            int id = t.GetInstanceID();
            bool hit;
            if (VerdictCache.TryGetValue(id, out hit)) return hit;

            // 上限保护：场景里反复重建的临时节点不会把这本账撑大。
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

        /// <summary>主题首次应用时打一条名单日志（只打一次，方便实机核对到底排除了什么）。</summary>
        internal static void LogOnce()
        {
            if (_logged) return;
            _logged = true;
            if (LethalMenuUIPlugin.L != null)
            {
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 主题排除名单: " + string.Join(", ", RootNames)
                    + "（公告面板及其全部子节点不参与主题改写，始终保持原版深红底 / 橙框 / 橙字）");
            }
        }
    }
}
