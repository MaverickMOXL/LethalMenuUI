using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace LethalMenuUI
{
    [BepInPlugin(Guid, "LethalMenuUI", Version)]
    // 软依赖：BaconTranslations 存在时直接读取它的配色常量；不存在也不影响本模组正常工作。
    [BepInDependency("bacontranslations", BepInDependency.DependencyFlags.SoftDependency)]
    public class LethalMenuUIPlugin : BaseUnityPlugin
    {
        public const string Guid = "LethalMenuUI";
        public const string Version = "0.0.2";

        internal static ManualLogSource L;
        internal static ConfigEntry<bool> CfgDumpUi;
        internal static ConfigEntry<bool> CfgCmdHook;
        internal static ConfigEntry<bool> CfgProbeAdvance;
        internal static ConfigEntry<bool> CfgProbeAutoMenu;

        // 界面主题：Classic 是本模组原有风格，Minimal 是「纯黑裸橙字 + 选中下划线」。默认 Classic，原样保留。
        internal static ConfigEntry<string> CfgTheme;
        internal static ConfigEntry<string> CfgThemeMode;

        // 界面语言：本模组自带中英双语文本表，不依赖任何外部汉化模组。默认 Auto（按游戏/系统语言自动选）。
        internal static ConfigEntry<string> CfgLanguage;

        internal static ConfigEntry<bool> CfgLayout;
        internal static ConfigEntry<bool> CfgCenterLaunch;
        internal static ConfigEntry<float> CfgBottom;
        internal static ConfigEntry<float> CfgRowSpacing;
        internal static ConfigEntry<float> CfgFontSize;
        internal static ConfigEntry<float> CfgButtonWidth;
        internal static ConfigEntry<float> CfgButtonHeight;
        internal static ConfigEntry<bool> CfgStripArrow;
        internal static ConfigEntry<bool> CfgFoldExtra;
        internal static ConfigEntry<bool> CfgLaunchHorizontal;
        internal static ConfigEntry<float> CfgLaunchGap;
        internal static ConfigEntry<bool> CfgAnnounceTop;
        internal static ConfigEntry<bool> CfgEscBottomRow;
        internal static ConfigEntry<float> CfgEscRowGap;
        internal static ConfigEntry<float> CfgEscRowBottom;
        internal static ConfigEntry<bool> CfgEscCompactLabel;
        internal static ConfigEntry<bool> CfgEscConfirmRow;
        internal static ConfigEntry<float> CfgEscConfirmGap;
        internal static ConfigEntry<bool> CfgEscHideFrame;
        internal static ConfigEntry<bool> CfgEscCrewAlways;

        // 测试用持久开关：每 5 秒自动显示一次主菜单公告。和「显示公告」按钮不同，它会把状态写进配置文件，
        // 关游戏重开按原来的值生效。定时逻辑在 NewsForce.TickAutoNews()。
        internal static ConfigEntry<bool> CfgAutoNews;

        // 主菜单按钮显示文字的自定义项。留空 = 沿用游戏原版文字，填了就顶掉原版文字。
        internal static ConfigEntry<string> CfgTextHost;
        internal static ConfigEntry<string> CfgTextJoin;
        internal static ConfigEntry<string> CfgTextLan;
        internal static ConfigEntry<string> CfgTextSettings;
        internal static ConfigEntry<string> CfgTextCredits;
        internal static ConfigEntry<string> CfgTextQuit;
        internal static ConfigEntry<float> CfgFade;
        internal static ConfigEntry<float> CfgFadeOut;

        // 设置页分页 UI。所有行都取自原版 SettingsPanel 已有的 SettingsOption 行，本模组不造行。
        internal static ConfigEntry<bool> CfgEnableSettingUi;
        internal static ConfigEntry<bool> CfgDumpSettingsHierarchy;
        internal static ConfigEntry<string> CfgTabTitles;
        internal static ConfigEntry<string> CfgMicSectionTitle;
        internal static string DumpDir;

        /// <summary>
        /// 诊断日志总开关：开发者选项 DumpUiTree 打开时才算「在调试」。
        /// 心跳、健康检查这类周期性日志只在这个开关打开时输出，
        /// 正常游玩（全部开发者选项关闭）时日志里只剩启动与真正的异常，不再每分钟一条心跳。
        /// </summary>
        internal static bool DiagLog
        {
            get { return CfgDumpUi != null && CfgDumpUi.Value; }
        }
        internal static LethalMenuUIRunner Runner;

        // 补丁实例留一份引用：SettingsPatches 的自检发现补丁被别的模组顶掉时要重新挂载。
        internal static HarmonyLib.Harmony HarmonyInst;

        /// <summary>
        /// 旧版插件 GUID 是 AITeamDM.ModeUI，而 BepInEx 的配置文件名就是 GUID（AITeamDM.ModeUI.cfg）。
        /// 改名成 LethalMenuUI 之后 BepInEx 只认 LethalMenuUI.cfg，不搬一次的话老用户的语言、主题、
        /// 排版数值全部"失忆"回默认。只在新配置还不存在时搬，且绝不覆盖已有新配置。
        /// </summary>
        private static void MigrateLegacyConfig()
        {
            try
            {
                string cfgDir = Paths.ConfigPath;
                if (string.IsNullOrEmpty(cfgDir) || !Directory.Exists(cfgDir)) return;

                string newCfg = Path.Combine(cfgDir, Guid + ".cfg");
                if (File.Exists(newCfg)) return;

                string[] legacy = { "AITeamDM.ModeUI.cfg", "ModeUI.cfg" };
                for (int i = 0; i < legacy.Length; i++)
                {
                    string oldCfg = Path.Combine(cfgDir, legacy[i]);
                    if (!File.Exists(oldCfg)) continue;
                    File.Move(oldCfg, newCfg);
                    if (L != null) L.LogInfo("[LethalMenuUI] 旧配置 " + legacy[i] + " 已迁移为 " + Guid + ".cfg");
                    return;
                }
            }
            catch (Exception e)
            {
                // 迁移失败不该拖住启动：最坏结果是回到默认设置，玩家自己再调一次即可。
                if (L != null) L.LogWarning("[LethalMenuUI] 旧配置迁移失败，设置将使用默认值：" + e.Message);
            }
        }

        private void Awake()
        {
            L = Logger;
            MigrateLegacyConfig();
            CfgDumpUi = Config.Bind("Debug", "DumpUiTree", false,
                "调试用：把启动界面/主菜单的 UI 层级与屏幕坐标导出到插件目录下的 dumps 文件夹。发布环境请保持关闭。");
            CfgCmdHook = Config.Bind("Debug", "CommandFileHook", false,
                "调试用：监听 dumps 目录下的 cmd.txt，按行执行 click:按钮名 等指令（可远程触发按钮点击）。发布环境请保持关闭。");
            CfgProbeAdvance = Config.Bind("Debug", "ProbeAdvanceToMainMenu", false,
                "调试用：抓完启动界面后自动切到主菜单场景，便于一次性抓两处布局。需同时开启 DumpUiTree。");
            CfgProbeAutoMenu = Config.Bind("Debug", "ProbeAutoMenu", false,
                "调试用：抓完启动界面后自动选择线上模式进入主菜单，便于抓取主菜单布局。需同时开启 DumpUiTree。");

            CfgTheme = Config.Bind("Theme", "Current", "Classic",
                new ConfigDescription(
                    "界面主题，改完立即生效（不用重启）。三套主题共用同一套设计令牌（配色 / 圆角 / 边线亮度 / 文字层级）："
                    + "Vanilla = 原版不改变，本模组不写任何外观，配色与底板全部保持游戏原版；"
                    + "Classic = 统一暖炭黑面板 + 余烬橙细边 + 圆角 + 高亮橙字（默认，覆盖主菜单/ESC/设置页/提示与确认弹窗/船员卡片/载入提示）；"
                    + "Minimal = 纯黑底、裸橙红大字、无底色块、无边框，选中项文字下方一条同色粗横线。"
                    + "主题只决定外观，布局类开关（按钮位置、横排、卡片化等）仍各自独立生效。",
                    new AcceptableValueList<string>("Vanilla", "Classic", "Minimal")));
            CfgTheme.SettingChanged += (sender, args) =>
            {
                // 固定模式：主题在启动时就已经锁定，这里只管留一条日志说明「要重开游戏」，
                // 一根界面都不碰——这正是 Fixed 模式的价值：运行中永远不会有切换重排。
                if (ThemeUi.FixedMode)
                {
                    if (L != null)
                    {
                        L.LogInfo("[LethalMenuUI] 主题配置已改为 " + CfgTheme.Value
                            + "，当前为 Fixed（固定）模式，本次游戏不切换，重开游戏后生效；想把主题热切请把 [Theme] Mode 改成 RealTime。");
                    }

                    return;
                }

                // 实时模式：先丢掉主题解析缓存，下一次访问才会读到新值（否则界面还在用旧主题）。
                ThemeUi.InvalidateCache();
                // 主菜单与设置页都是每帧幂等刷新颜色/字距/下划线，配置一变下一帧就会套用新主题，
                // 这里只负责把「现在用的是哪套主题」写进日志。
                ThemeUi.LogIfChanged("配置变更");
                // 主题切换是唯一需要立刻重刷的时刻，标脏让主菜单/设置页在下一帧重建外观。
                MenuUi.MarkThemeDirty();
                SettingsUi.MarkThemeDirty();
                // ESC 菜单原来没接这条脏标记，只能等它自己 0.5 秒一次的场景慢扫 + 0.1 秒排版节拍，
                // 所以从设置页改完主题回到 ESC 会有 0.2~0.4 秒还是旧配色，看着像卡了一下。
                EscUi.MarkThemeDirty();
                NoticeUi.MarkThemeDirty();
                LeaveConfirmUi.MarkThemeDirty();
            };

            // 主题生效模式：默认 RealTime（改完立刻看到变化），Fixed 则启动锁定、必须重开游戏。
            // 两种模式下外观完全一致，差别只在「什么时候允许界面按新主题重建」。
            CfgThemeMode = Config.Bind("Theme", "Mode", "RealTime",
                new ConfigDescription(
                    "主题生效方式。RealTime = 实时（默认）：改完下一次刷新立刻套用新主题，不用大退游戏；"
                    + "Fixed = 固定：启动时读到的主题就是本次游戏的主题，运行中改配置不生效，界面也不会有任何切换重排，"
                    + "换主题必须重开游戏。想彻底规避「切主题瞬间的重排/闪烁」就选 Fixed。",
                    new AcceptableValueList<string>("RealTime", "Fixed")));

            CfgLanguage = Config.Bind("General", "Language", "English",
                new ConfigDescription(
                    "本模组在配置面板里显示的文字语言，改完立即生效（不用重启）。只影响配置面板中的分区名、"
                    + "配置项名称、说明与下拉候选值，不改动游戏界面文字。"
                    + "默认 English = 一律英文；Chinese = 强制中文；Auto = 跟随游戏语言自动判断。",
                    new AcceptableValueList<string>("Auto", "Chinese", "English")));

            // 旧版本的默认值是 Auto，在中文系统上会直接显示中文。用户要求「默认英文」，
            // 这里做一次性迁移：只把仍停在旧默认 Auto 的配置改成 English，用户自己选过的不动。
            // 用配置目录下的一个小标记文件记「迁移已做过」，不往配置面板里塞内部开关项。
            string langStamp = Path.Combine(Paths.ConfigPath, "LethalMenuUI.langmigrated");
            if (!File.Exists(langStamp))
            {
                if (string.Equals(CfgLanguage.Value, "Auto", StringComparison.OrdinalIgnoreCase))
                {
                    CfgLanguage.Value = "English";
                }

                try
                {
                    File.WriteAllText(langStamp, "default=English");
                }
                catch (Exception ex)
                {
                    L.LogWarning("[LethalMenuUI] 写语言迁移标记失败: " + ex.Message);
                }

                Config.Save();
            }

            CfgLanguage.SettingChanged += (sender, args) =>
            {
                // 语言变了：丢掉语言判定缓存，配置面板下一次重绘就按新语言取词。
                ConfigLocale.Invalidate();
                ConfigLocale.LogSummary();
            };

            // 语言判定拿配置的入口在这里一次性接上。
            ConfigLocale.Cfg = CfgLanguage;

            // ==== 性能探针（默认关闭；做优化前后对比时打开 Debug.PerfLog）====
            PerfProbe.CfgPerfLog = Config.Bind("Debug", "PerfLog", false,
                "调试用：每过 PerfInterval 秒在日志里打一行性能摘要（平均/最大帧耗时、本插件自身耗时、托管分配、GC 次数、重刷次数）。发布环境请保持关闭。");
            PerfProbe.CfgPerfInterval = Config.Bind("Debug", "PerfInterval", 10f,
                "性能摘要的采样窗口（秒，建议 5~30）。");
            PerfProbe.CfgPerfLog.SettingChanged += delegate { PerfProbe.Apply(); };
            PerfProbe.CfgPerfInterval.SettingChanged += delegate { PerfProbe.Apply(); };
            PerfProbe.Apply();

            CfgLayout = Config.Bind("Layout", "MainMenuButtons", true,
                "主菜单左下角按钮改为底部居中竖排，并套用 BaconTranslations 的按钮样式。");
            CfgCenterLaunch = Config.Bind("Layout", "CenterLaunchOptions", true,
                "启动界面的标题与线上/局域网按钮水平居中。");
            CfgBottom = Config.Bind("Layout", "BottomOffset", 46f,
                "最下方按钮中心距容器底部的像素距离。");
            CfgRowSpacing = Config.Bind("Layout", "RowSpacing", 34f,
                "按钮竖向排列的行距（像素）。");
            CfgFontSize = Config.Bind("Layout", "ButtonFontSize", 0f,
                "按钮文字字号，0 表示沿用原字号。");
            CfgButtonWidth = Config.Bind("Layout", "ButtonWidth", 240f,
                "把主菜单按钮的宽度统一成这个像素值，避免文字被窄框挤成竖排。");
            CfgButtonHeight = Config.Bind("Layout", "ButtonHeight", 28f,
                "把主菜单按钮的高度统一成这个像素值，超过行距时会自动压到行距-4，防止相邻按钮文字重叠。");
            CfgStripArrow = Config.Bind("Layout", "StripArrowPrefix", true,
                "去掉按钮文字前的 \"> \" 标记。");
            CfgFoldExtra = Config.Bind("Layout", "FoldExtraButtons", true,
                "别的模组克隆出来的按钮（如 LethalConfig）不排进主列，改由 Quit 右边的小三角展开/收起。");
            CfgLaunchHorizontal = Config.Bind("Layout", "LaunchModeHorizontal", true,
                "启动界面的「线上模式 / 局域网」改成水平排一行：左边线上、右边局域网；(推荐) 标签挪到线上按钮正下方，避免文字互相压住。");
            CfgLaunchGap = Config.Bind("Layout", "LaunchModeGap", 40f,
                "水平排列时两个模式按钮之间的横向间距（像素）。");
            CfgAnnounceTop = Config.Bind("Layout", "AnnouncementOnTop", true,
                "主菜单弹出游戏公告（Welcome to Version XX 那一段）时，把公告排到最上层并抬升主菜单画布层级，避免被别的模组的水印盖住。");
            // 测试用：每 5 秒自动显示一次公告。默认关闭；开着的时候会把 true 写进配置文件，
            // 关游戏重开还是开着（这是持久开关，跟「显示公告」按钮那种点一次算一次的不一样）。
            CfgAutoNews = Config.Bind("Debug", "AutoShowNewsEvery5Seconds", false,
                "Debug: show the main menu announcement panel automatically every 5 seconds. Takes effect "
                + "immediately and stops the moment it is turned off. Unlike the Show announcement button, this "
                + "switch is saved in the config file and is restored on the next launch.");
            CfgAutoNews.SettingChanged += delegate { NewsForce.OnAutoNewsChanged(); };
            // [Debug] ForceShowNews 已从布尔开关改成 LethalConfig 按钮型配置项（点一次显示一次公告，不保存状态）。
            // 按钮项的注册、中英文案与点击处理都在 NewsForce.cs，这里不再 Config.Bind，
            // 否则 LethalConfig 会给它自动生成一个没用的开关，界面上就出现「开关 + 按钮」两份。
            // 老版本的配置文件里还留着 Debug/ForceShowNews 这个键，绑定点没了它就是个死键，
            // 顺手从文件里删掉，免得以后有人手改这一行还以为能强制显示公告。
            try
            {
                var deadKey = new BepInEx.Configuration.ConfigDefinition("Debug", "ForceShowNews");
                Config.Remove(deadKey);
                // BepInEx 会把「配置文件里有、但没人 Bind 的键」收进 OrphanedEntries 并原样写回，
                // 只调 Remove 删不掉它，必须把孤儿条目也摘掉再保存，文件里的死键才会真正消失。
                if (RemoveOrphanEntry(deadKey))
                {
                    Config.Save();
                    if (L != null) L.LogInfo("[LethalMenuUI] 已从配置文件清除失效的键 Debug/ForceShowNews。");
                }
            }
            catch (Exception e)
            {
                if (L != null) L.LogWarning("[LethalMenuUI] 清理旧的 Debug/ForceShowNews 键失败: " + e.Message);
            }

            // 这一组是给 LethalConfig 用的：装了 LethalConfig 时它会自动把本模组的每个配置项
            // 渲染成输入框，所以这里只声明配置、不写任何 LethalConfig 的代码，也不硬依赖它。
            CfgTextHost = Config.Bind("ButtonText", "Host", "",
                "主菜单「Host」按钮上的文字。留空（默认）就用游戏原文。改完立刻生效，不用重启。");
            CfgTextJoin = Config.Bind("ButtonText", "JoinACrew", "",
                "主菜单「Join a crew」按钮上的文字。留空就用游戏原文。");
            CfgTextLan = Config.Bind("ButtonText", "StartLAN", "",
                "主菜单「Start LAN」按钮上的文字。留空就用游戏原文。");
            CfgTextSettings = Config.Bind("ButtonText", "Settings", "",
                "主菜单「Settings」按钮上的文字。留空就用游戏原文。");
            CfgTextCredits = Config.Bind("ButtonText", "Credits", "",
                "主菜单「Credits」按钮上的文字。留空就用游戏原文。");
            CfgTextQuit = Config.Bind("ButtonText", "Quit", "",
                "主菜单「Quit」按钮上的文字。留空就用游戏原文。想彻底不显示文字就填一个空格。");
            CfgFade = Config.Bind("Layout", "PageFadeDuration", 0.12f,
                "子页面关闭、按钮排重新出现时的淡入时长（秒），0 表示直接出现、只保留上浮动画。");
            CfgFadeOut = Config.Bind("Layout", "PageFadeOutDuration", 0.05f,
                "点按钮进子页面时，按钮排让开所需时长（秒）。这个时长与子页面出场是重叠的，调大就会出现两个界面糊在一起，0 表示立刻消失。");

            // 游戏内 ESC 暂停菜单（QuickMenu）的两项纯视觉配置：
            // 只调按钮的显示位置与一张背景贴图，点击热区、矩形区域、原版逻辑与限制一律不动。
            CfgEscBottomRow = Config.Bind("EscMenu", "BottomRowButtons", true,
                "ESC 主菜单选项改成底部横排（与设置页底部按钮同一套样式）：原来从上到下的顺序改为从左到右，"
                + "继续游戏在最左、退出游戏在最右。只改显示位置，按钮热区随按钮一起走，点击功能不变。");
            CfgEscRowGap = Config.Bind("EscMenu", "BottomRowGap", 36f,
                "底部横排时相邻两个选项之间的横向间距（像素）。");
            CfgEscRowBottom = Config.Bind("EscMenu", "BottomRowOffset", 26f,
                "底部横排时选项中心距 ESC 菜单底边的像素距离。");
            CfgEscCompactLabel = Config.Bind("EscMenu", "CompactRowLabels", true,
                "底部横排时把过长的选项文字收短（例如「邀请好友加入」收成「邀请好友」、英文 Invite Players 收成 Invite），"
                + "避免相邻选项的文字互相挤压重叠。只改显示文字，点击功能不变。关掉就一律沿用原版文字。");
            CfgEscConfirmRow = Config.Bind("EscMenu", "ConfirmRowButtons", true,
                "离开对局的确认弹窗：提示语水平居中，确认/取消两个按钮由上下改成左右排列。"
                + "只改显示位置与文字对齐，按钮点击、快捷键与原版判定完全不动。关掉即恢复原版上下竖排。");
            CfgEscConfirmGap = Config.Bind("EscMenu", "ConfirmRowGap", 40f,
                "确认弹窗左右排列时，两个按钮之间的横向间距（像素）。");
            CfgEscHideFrame = Config.Bind("EscMenu", "HidePlayerListFrameLines", true,
                "视觉上隐藏 ESC 右侧船员列表的黑色边框细线：只把那张边框贴图换成无边框的纯色底板，"
                + "矩形大小、位置、层级、鼠标命中与所有限制完全保持原样。关掉即恢复原版框线。");

            CfgEscCrewAlways = Config.Bind("EscMenu", "CrewListAlwaysVisible", false,
                "船员/好友列表是否常驻显示。默认关（和原版一致）：只有房间里除自己以外还有玩家时，"
                + "ESC 界面才出现这块列表。打开后单人也会一直显示，方便核对列表与卡片的排版。"
                + "只改这一块的显隐，玩家数据、按钮功能与房间逻辑完全不动。");

            CfgEnableSettingUi = Config.Bind("SettingsUI", "EnableSettingUi", true,
                "把设置页改成「顶部分类 + 分页内容 + 底部按钮」的四页布局。关掉就完全回到游戏原版设置页。");
            CfgDumpSettingsHierarchy = Config.Bind("SettingsUI", "DumpSettingsHierarchy", false,
                "调试用：每次切换设置页分类时，把设置面板的完整 UI 层级导出到 dumps 目录（SettingsPanel.txt）。发布环境请保持关闭。");
            CfgTabTitles = Config.Bind("SettingsUI", "TabTitles", "",
                "四个分类按钮上的文字，按顺序用 / 分隔，必须正好四段。留空（默认）用内置文案"
                + "（音频设置/图像显示/控制设置/辅助功能）。");
            CfgMicSectionTitle = Config.Bind("SettingsUI", "MicSectionTitle", "",
                "麦克风折叠分组的标题。留空（默认）用内置文案（麦克风设置）。"
                + "分组成员只取原版面板里额外存在的麦克风行；原版没有这类行时整个分组不显示。");

            try
            {
                DumpDir = Path.Combine(Path.GetDirectoryName(Info.Location) ?? ".", "dumps");
                Directory.CreateDirectory(DumpDir);
            }
            catch (Exception e)
            {
                L.LogWarning("创建 dumps 目录失败: " + e.Message);
                DumpDir = Path.GetTempPath();
            }

            // Runner 生命周期兜底：已存在则直接接管，不存在则新建隐藏常驻宿主。
            Runner = LethalMenuUIRunner.EnsureInstance("Plugin.Awake");

            try
            {
                HarmonyInst = new HarmonyLib.Harmony(Guid);
                HarmonyInst.PatchAll();
                QuickMenuOpenPatchHook.Install(HarmonyInst);
                L.LogInfo("[LethalMenuUI] Harmony 补丁已挂载");
                LogPatchedMethods();
            }
            catch (Exception e)
            {
                L.LogError("Harmony 补丁挂载失败: " + e);
            }

            // 失眠效果：独立玩法模块，配置挂在 [Insomnia] 段，默认关闭，不影响现有 UI 行为。
            try
            {
                Insomnia.Install(this);
            }
            catch (Exception e)
            {
                L.LogError("失眠效果模块初始化失败: " + e);
            }

            // 实验玩法：killbind（低概率自我处决）与 selfkick（低概率强制退出房间），配置挂在 [Gamble] 段，默认关闭。
            try
            {
                Gamble.Install(this);
            }
            catch (Exception e)
            {
                L.LogError("实验玩法模块初始化失败: " + e);
            }

            L.LogInfo($"LethalMenuUI {Version} 已加载，dump 目录: {DumpDir}");

            // 启动即明确报告本次跑的是哪套主题，方便实机验证时从日志直接判定。
            L.LogInfo("[LethalMenuUI] 主题生效模式: " + ThemeUi.ModeName
                + (ThemeUi.FixedMode ? "（启动锁定，换主题需重开游戏；运行中不会有任何切换重排）" : "（改完下一次刷新即时生效，不用大退）"));
            ThemeUi.LogAlways("插件启动");

            // 启动就把语言判定依据写进日志，实机验证时直接看这一行。
            ConfigLocale.LogSummary();

            // 实机排查用：明确打出真正被加载的 DLL 路径与文件写入时间，
            // 避免「磁盘上是新 DLL、进程里跑的是旧 DLL」这类误判。
            try
            {
                string asmPath = typeof(LethalMenuUIPlugin).Assembly.Location;
                L.LogInfo($"[LethalMenuUI] 加载的程序集: {asmPath}，写入时间: {File.GetLastWriteTime(asmPath):yyyy-MM-dd HH:mm:ss}");
            }
            catch (Exception e)
            {
                L.LogWarning("[LethalMenuUI] 打印程序集路径失败: " + e.Message);
            }
        }

        /// <summary>
        /// 退出 / 卸载时把运行期缓存清干净。Steam 头像只活在内存里，这里主动销毁贴图，
        /// 玩家关掉游戏后不残留任何头像资源。
        /// </summary>
        private void OnDestroy()
        {
            try
            {
                SteamAvatar.Shutdown();
            }
            catch (Exception e)
            {
                L.LogWarning("[LethalMenuUI] 清理 Steam 头像缓存失败: " + e.Message);
            }

            try
            {
                PlayerCardUi.Reset();
            }
            catch
            {
                // 退出阶段 UI 可能已经销毁，忽略即可。
            }
        }

        /// <summary>
        /// 把本插件实际挂上去的补丁方法逐条打出来。之前只有一句「已挂载」，
        /// 出问题时无法判断某个补丁到底有没有真的加到目标方法上，这里补上证据。
        /// </summary>
        private static void LogPatchedMethods()
        {
            try
            {
                int mine = 0;
                foreach (var method in HarmonyInst.GetPatchedMethods())
                {
                    HarmonyLib.Patches info = HarmonyLib.Harmony.GetPatchInfo(method);
                    if (info == null)
                    {
                        continue;
                    }

                    bool hasMine = false;
                    var owners = new List<string>();
                    foreach (var p in info.Prefixes)
                    {
                        owners.Add("Prefix:" + p.owner);
                        hasMine |= p.owner == Guid;
                    }

                    foreach (var p in info.Postfixes)
                    {
                        owners.Add("Postfix:" + p.owner);
                        hasMine |= p.owner == Guid;
                    }

                    foreach (var p in info.Transpilers)
                    {
                        owners.Add("Transpiler:" + p.owner);
                        hasMine |= p.owner == Guid;
                    }

                    foreach (var p in info.Finalizers)
                    {
                        hasMine |= p.owner == Guid;
                    }

                    if (!hasMine)
                    {
                        continue;
                    }

                    mine++;
                    L.LogInfo($"[LethalMenuUI] 已挂补丁 {method.DeclaringType?.Name}.{method.Name} <= {string.Join(", ", owners)}");
                }

                L.LogInfo($"[LethalMenuUI] 本插件命中的补丁方法共 {mine} 个");
            }
            catch (Exception e)
            {
                L.LogWarning("[LethalMenuUI] 输出补丁清单失败: " + e.Message);
            }
        }

        // BepInEx 把「配置文件里存在、但没有 Bind 过的键」放在内部孤儿表里，且保存时原样写回。
        // 这个表在 ConfigFile 上是非公开成员，用反射拿 IDictionary 再删，避免为了一个死键去改写整份配置。
        private bool RemoveOrphanEntry(BepInEx.Configuration.ConfigDefinition def)
        {
            var t = typeof(BepInEx.Configuration.ConfigFile);
            var flags = System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.Public
                        | System.Reflection.BindingFlags.NonPublic;
            object table = null;
            var f = t.GetField("OrphanedEntries", flags) ?? t.GetField("_orphanedEntries", flags);
            if (f != null) table = f.GetValue(Config);
            if (table == null)
            {
                var p = t.GetProperty("OrphanedEntries", flags);
                if (p != null) table = p.GetValue(Config, null);
            }

            var dict = table as System.Collections.IDictionary;
            if (dict == null || !dict.Contains(def))
            {
                return false;
            }

            dict.Remove(def);
            return true;
        }
    }
}
