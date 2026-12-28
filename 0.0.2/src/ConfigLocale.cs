using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using BepInEx.Configuration;
using UnityEngine;

namespace LethalMenuUI
{
    /// <summary>
    /// LethalConfig 配置面板的元数据中英双语。
    ///
    /// 只负责「LethalConfig 面板里显示的分区名、配置项名称、说明文字、下拉候选值」这一层文案，
    /// 不碰游戏主菜单、设置页等任何游戏内界面文本。
    ///
    /// LethalConfig 会按 BepInEx 的 Config.Bind 自动生成配置项，显示用的
    /// Section/Name/Description 优先取自每个 ConfigItem 的 Options（Options 为空才回退到
    /// BepInEx 的键名与 ConfigDescription）。本类全程反射操作，不硬依赖 LethalConfig：
    /// 没装 LethalConfig 时所有方法直接空转，模组照常工作。
    /// </summary>
    internal static class ConfigLocale
    {
        /// <summary>[General] Language：Auto / Chinese / English。由 LethalMenuUIPlugin 绑定。</summary>
        internal static ConfigEntry<string> Cfg;

        // ---------------- 语言判定 ----------------

        private static bool _resolved;
        private static bool _isChinese;
        private static string _reason = "未判定";
        private static string _lastRaw;

        internal static bool IsChinese
        {
            get
            {
                EnsureResolved();
                return _isChinese;
            }
        }

        /// <summary>配置改动后调用：丢掉判定缓存，下一次取词重新按新配置判定。</summary>
        internal static void Invalidate()
        {
            _resolved = false;
            _lastRaw = null;
        }

        private static void EnsureResolved()
        {
            string raw = null;
            try
            {
                if (Cfg != null) raw = Cfg.Value;
            }
            catch (Exception)
            {
                raw = null;
            }

            if (_resolved && raw == _lastRaw) return;

            _lastRaw = raw;

            string mode = (raw ?? "Auto").Trim();
            if (mode.Equals("Chinese", StringComparison.OrdinalIgnoreCase))
            {
                _isChinese = true;
                _reason = "配置强制中文";
                _resolved = true;
                return;
            }

            if (mode.Equals("English", StringComparison.OrdinalIgnoreCase))
            {
                _isChinese = false;
                _reason = "配置强制英文";
                _resolved = true;
                return;
            }

            // Auto：游戏内本地化语言 → 系统区域语言 → 回退英文。
            string game = TryGameLocale();
            if (!string.IsNullOrEmpty(game))
            {
                _isChinese = IsChineseLocale(game);
                _reason = "游戏语言=" + game;
                _resolved = true;
                return;
            }

            string os = null;
            try
            {
                os = CultureInfo.CurrentUICulture.Name;
            }
            catch (Exception)
            {
                os = null;
            }

            _isChinese = IsChineseLocale(os);
            _reason = "系统语言=" + (string.IsNullOrEmpty(os) ? "<未知>" : os);
            _resolved = true;
        }

        private static bool IsChineseLocale(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;

            string n = name.Trim().ToLowerInvariant();
            if (n.Length == 0 || n == "auto" || n == "system") return false;

            if (n.Contains("zh") || n.Contains("chinese")) return true;
            if (n.Contains("chs") || n.Contains("cht")) return true;
            if (n.Contains("简体") || n.Contains("繁體") || n.Contains("中文")) return true;
            return false;
        }

        /// <summary>反射读游戏自身的本地化语言（不同版本字段名不一致，逐个试）。</summary>
        private static string TryGameLocale()
        {
            try
            {
                Type t = FindType("LocalizationManager");
                if (t == null) return null;

                string[] props = { "CurrentLanguage", "Language", "CurrentLanguageCode" };
                for (int i = 0; i < props.Length; i++)
                {
                    object v = GetStaticMember(t, props[i]);
                    if (v != null)
                    {
                        string s = v.ToString();
                        if (!string.IsNullOrEmpty(s)) return s;
                    }
                }
            }
            catch (Exception)
            {
                // 读不到就算了，交给下一级判定。
            }

            return null;
        }

        // ---------------- 词表 ----------------

        private sealed class Meta
        {
            public string NameZh;
            public string NameEn;
            public string DescZh;
            public string DescEn;
            public string[] ValuesZh;   // 下拉候选值（纯显示文案，不改底层真实值）
            public string[] ValuesEn;
        }

        private static readonly Dictionary<string, Meta> Table =
            new Dictionary<string, Meta>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, string> SectionZh =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, string> SectionEn =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static void Section(string section, string zh, string en)
        {
            SectionZh[section] = zh;
            SectionEn[section] = en;
        }

        private static void Add(string section, string key,
            string nameZh, string nameEn, string descZh, string descEn)
        {
            Table[section + "/" + key] = new Meta
            {
                NameZh = nameZh,
                NameEn = nameEn,
                DescZh = descZh,
                DescEn = descEn
            };
        }

        private static void Values(string section, string key, string[] zh, string[] en)
        {
            Meta m;
            if (Table.TryGetValue(section + "/" + key, out m))
            {
                m.ValuesZh = zh;
                m.ValuesEn = en;
            }
        }

        static ConfigLocale()
        {
            // ---- 分区名 ----
            Section("Theme", "主题", "Theme");
            Section("General", "通用", "General");
            Section("Layout", "布局", "Layout");
            Section("ButtonText", "按钮文字", "Button text");
            Section("SettingsUI", "设置页", "Settings page");
            Section("Debug", "调试", "Debug");

            // ---- 主题 ----
            Add("Theme", "Current",
                "当前主题", "Current theme",
                "界面主题，改完立即生效（不用重启）。原版 = 一律不改变原版外观，本模组不写任何颜色、底板、边框、"
                + "字色与选中高亮（布局类改造仍由各自的开关决定）；经典 = 统一暖炭黑面板 + 余烬橙细边 + 圆角 + 高亮橙字；"
                + "极简 = 纯黑底、裸橙红大字、无底色块、无边框，选中项文字下方一条同色粗横线。"
                + "三套主题共用同一套设计令牌（配色 / 圆角 / 边线亮度 / 文字层级），同时作用于主菜单按钮与克隆按钮、"
                + "设置页分类标签与底部按钮、ESC 面板与船员卡片、提示弹窗、离开确认弹窗、载入提示与按键指引。",
                "UI theme, takes effect immediately (no restart). Vanilla = nothing is restyled: this mod writes no colour, "
                + "plate, border, text colour or selection highlight at all (layout options still work on their own); "
                + "Classic = unified warm charcoal panels with a thin ember-orange border, rounded corners and bright orange "
                + "text; Minimal = pure black background, bare orange red large text, no plates and no border, with a thick "
                + "same colour underline under the selected item. All three themes share one set of design tokens (palette, "
                + "corner radius, border brightness, text hierarchy) and apply to the main menu buttons and cloned buttons, the "
                + "settings tabs and bottom bar, the ESC panel and crew cards, the notice popup, the leave confirm dialog, the "
                + "loading hint and the control tips.");
            Values("Theme", "Current",
                new[] { "原版", "经典", "极简" },
                new[] { "Vanilla", "Classic", "Minimal" });

            // ---- 通用 ----
            Add("General", "Language",
                "语言", "Language",
                "本模组的文字语言，改完立即生效（不用重启）。只作用于本模组在配置面板里显示的分区名、"
                + "配置项名称、说明与下拉候选值，不会改动游戏界面文字。"
                + "自动 = 自动判断，判定顺序：游戏内本地化语言 → 系统区域语言 → 回退英文；"
                + "中文 = 强制中文；英文 = 强制英文。",
                "Text language of this mod, takes effect immediately (no restart). It only affects the section names, "
                + "option names, descriptions and drop-down candidates that this mod shows inside the config panel; game "
                + "UI text is never modified. Auto = detect automatically (in-game localisation, then system locale, then "
                + "English); Chinese = force Chinese; English = force English.");
            Values("General", "Language",
                new[] { "自动", "中文", "英文" },
                new[] { "Auto", "Chinese", "English" });

            // ---- 布局 ----
            Add("Layout", "MainMenuButtons",
                "主菜单按钮排版", "Main menu button layout",
                "主菜单左下角按钮改为底部居中竖排，并套用 BaconTranslations 的按钮样式。",
                "Move the main menu buttons from the lower left into a centred vertical column at the bottom, using the "
                + "BaconTranslations button style.");

            Add("Layout", "CenterLaunchOptions",
                "启动界面选项居中", "Centre launch options",
                "启动界面的标题与线上/局域网按钮水平居中。",
                "Horizontally centre the title and the Online / LAN buttons on the launch screen.");

            Add("Layout", "BottomOffset",
                "底部偏移", "Bottom offset",
                "最下方按钮中心距容器底部的像素距离。",
                "Distance in pixels from the bottom of the container to the centre of the lowest button.");

            Add("Layout", "RowSpacing",
                "行距", "Row spacing",
                "按钮竖向排列的行距（像素）。",
                "Vertical spacing between the buttons, in pixels.");

            Add("Layout", "ButtonFontSize",
                "按钮字号", "Button font size",
                "按钮文字字号，0 表示沿用原字号。",
                "Font size of the button text. 0 keeps the original size.");

            Add("Layout", "ButtonWidth",
                "按钮宽度", "Button width",
                "把主菜单按钮的宽度统一成这个像素值，避免文字被窄框挤成竖排。",
                "Unified width of the main menu buttons in pixels, so the text is not squeezed into a vertical column by "
                + "a narrow frame.");

            Add("Layout", "ButtonHeight",
                "按钮高度", "Button height",
                "把主菜单按钮的高度统一成这个像素值，超过行距时会自动压到行距减 4，防止相邻按钮文字重叠。",
                "Unified height of the main menu buttons in pixels. Values larger than the row spacing are clamped to row "
                + "spacing minus 4 to keep neighbouring labels from overlapping.");

            Add("Layout", "StripArrowPrefix",
                "去掉箭头前缀", "Strip arrow prefix",
                "去掉按钮文字前的 \"> \" 标记。",
                "Remove the leading \"> \" marker from the button text.");

            Add("Layout", "FoldExtraButtons",
                "折叠额外按钮", "Fold extra buttons",
                "别的模组克隆出来的按钮（如 LethalConfig）不排进主列，改由退出按钮右边的小三角展开或收起。",
                "Buttons cloned by other mods (such as LethalConfig) stay out of the main column and are expanded or "
                + "collapsed by the small arrow to the right of the Quit button.");

            Add("Layout", "LaunchModeHorizontal",
                "启动模式水平排列", "Horizontal launch modes",
                "启动界面的「线上模式 / 局域网」改成水平排一行：左边线上、右边局域网；"
                + "(推荐) 标签挪到线上按钮正下方，避免文字互相压住。",
                "Put the Online / LAN buttons on one horizontal row: Online on the left, LAN on the right; the "
                + "(Recommended) label moves right under the Online button so the texts stop overlapping.");

            Add("Layout", "LaunchModeGap",
                "启动模式间距", "Launch mode gap",
                "水平排列时两个模式按钮之间的横向间距（像素）。",
                "Horizontal spacing between the two launch mode buttons when they are laid out in a row, in pixels.");

            Add("Layout", "AnnouncementOnTop",
                "公告置顶", "Announcement on top",
                "主菜单弹出游戏公告（Welcome to Version XX 那一段）时，把公告排到最上层并抬升主菜单画布层级，"
                + "避免被别的模组的水印盖住。",
                "When the game announcement (the \"Welcome to Version XX\" block) shows up on the main menu, put it on the "
                + "top layer and lift the main menu canvas so other mods' watermarks cannot cover it.");

            Add("Layout", "PageFadeDuration",
                "子页面淡入时长", "Page fade in duration",
                "子页面关闭、按钮排重新出现时的淡入时长（秒），0 表示直接出现、只保留上浮动画。",
                "Fade in time in seconds when a sub page closes and the button column comes back. 0 shows it instantly "
                + "with only the rise animation.");

            Add("Layout", "PageFadeOutDuration",
                "子页面淡出时长", "Page fade out duration",
                "点按钮进子页面时，按钮排让开所需时长（秒）。这个时长与子页面出场是重叠的，"
                + "调大就会出现两个界面糊在一起，0 表示立刻消失。",
                "Time in seconds for the button column to get out of the way when a sub page opens. It overlaps with the "
                + "sub page entrance, so a large value makes both screens smear together; 0 hides it instantly.");

            // ---- 按钮文字 ----
            Add("ButtonText", "Host",
                "主机按钮文字", "Host button text",
                "主菜单「Host」按钮上的文字。留空（默认）就用游戏原文。改完立刻生效，不用重启。",
                "Text on the main menu \"Host\" button. Empty (default) keeps the original game text. Takes effect "
                + "immediately, no restart needed.");

            Add("ButtonText", "JoinACrew",
                "加入队伍按钮文字", "Join a crew button text",
                "主菜单「Join a crew」按钮上的文字。留空就用游戏原文。",
                "Text on the main menu \"Join a crew\" button. Empty keeps the original game text.");

            Add("ButtonText", "StartLAN",
                "局域网按钮文字", "Start LAN button text",
                "主菜单「Start LAN」按钮上的文字。留空就用游戏原文。",
                "Text on the main menu \"Start LAN\" button. Empty keeps the original game text.");

            Add("ButtonText", "Settings",
                "设置按钮文字", "Settings button text",
                "主菜单「Settings」按钮上的文字。留空就用游戏原文。",
                "Text on the main menu \"Settings\" button. Empty keeps the original game text.");

            Add("ButtonText", "Credits",
                "制作人员按钮文字", "Credits button text",
                "主菜单「Credits」按钮上的文字。留空就用游戏原文。",
                "Text on the main menu \"Credits\" button. Empty keeps the original game text.");

            Add("ButtonText", "Quit",
                "退出按钮文字", "Quit button text",
                "主菜单「Quit」按钮上的文字。留空就用游戏原文。想彻底不显示文字就填一个空格。",
                "Text on the main menu \"Quit\" button. Empty keeps the original game text. Use a single space to hide "
                + "the text completely.");

            // ---- 设置页 ----
            Add("SettingsUI", "EnableSettingUi",
                "启用设置页改造", "Enable settings page rebuild",
                "把设置页改成「顶部分类 + 分页内容 + 底部按钮」的四页布局。关掉就完全回到游戏原版设置页。",
                "Rebuild the settings page into four tabs with a top tab bar, paged content and a bottom button row. "
                + "Turn it off to get the vanilla settings page back.");

            Add("SettingsUI", "DumpSettingsHierarchy",
                "导出设置页层级", "Dump settings hierarchy",
                "调试用：每次切换设置页分类时，把设置面板的完整 UI 层级导出到 dumps 目录（SettingsPanel.txt）。"
                + "发布环境请保持关闭。",
                "Debug: export the full UI hierarchy of the settings panel to the dumps folder (SettingsPanel.txt) "
                + "whenever the settings tab changes. Keep it off in normal play.");

            Add("SettingsUI", "TabTitles",
                "分类标签文字", "Tab titles",
                "四个分类按钮上的文字，按顺序用 / 分隔，必须正好四段。"
                + "留空（默认）用内置标题（音频设置/图像显示/控制设置/辅助功能）。",
                "Text of the four tab buttons, in order and separated by /; exactly four parts are required. "
                + "Empty (default) uses the built-in titles (Audio / Graphics / Controls / Accessibility).");

            Add("SettingsUI", "MicSectionTitle",
                "麦克风分组标题", "Microphone section title",
                "麦克风折叠分组的标题。留空（默认）用内置标题（麦克风设置）。"
                + "分组成员只取原版面板里额外存在的麦克风行；原版没有这类行时整个分组不显示。",
                "Title of the collapsible microphone group. Empty (default) uses the built in title (Microphone). "
                + "Members come from the extra microphone rows in the vanilla panel; when there are none the whole group "
                + "is hidden.");

            // ---- 调试 ----
            Add("Debug", "DumpUiTree",
                "导出 UI 层级", "Dump UI tree",
                "调试用：把启动界面/主菜单的 UI 层级与屏幕坐标导出到插件目录下的 dumps 文件夹。发布环境请保持关闭。",
                "Debug: export the UI hierarchy and screen coordinates of the launch screen and main menu into the dumps "
                + "folder next to the plugin. Keep it off in normal play.");

            Add("Debug", "CommandFileHook",
                "指令文件监听", "Command file hook",
                "调试用：监听 dumps 目录下的 cmd.txt，按行执行 click:按钮名 等指令（可远程触发按钮点击）。"
                + "发布环境请保持关闭。",
                "Debug: watch cmd.txt inside the dumps folder and run directives such as click:ButtonName line by line "
                + "(remote button clicks). Keep it off in normal play.");

            Add("Debug", "ProbeAdvanceToMainMenu",
                "探针：进入主菜单", "Probe: advance to main menu",
                "调试用：抓完启动界面后自动切到主菜单场景，便于一次性抓两处布局。需同时开启「导出 UI 层级」。",
                "Debug: switch to the main menu scene automatically after capturing the launch screen, so both layouts "
                + "can be captured in one run. Requires \"Dump UI tree\" to be enabled.");

            Add("Debug", "ProbeAutoMenu",
                "探针：自动走线上模式", "Probe: auto select online",
                "调试用：抓完启动界面后自动选择线上模式进入主菜单，便于抓取主菜单布局。需同时开启「导出 UI 层级」。",
                "Debug: pick Online automatically after capturing the launch screen to reach the main menu. Requires "
                + "\"Dump UI tree\" to be enabled.");

            Add("Debug", "PerfLog",
                "性能日志", "Performance log",
                "调试用：每过「性能采样间隔」秒在日志里打一行性能摘要（平均/最大帧耗时、本插件自身耗时、"
                + "托管分配、GC 次数、重刷次数）。发布环境请保持关闭。",
                "Debug: print a performance summary to the log every PerfInterval seconds (average and peak frame time, "
                + "own overhead, managed allocations, GC count, refresh count). Keep it off in normal play.");

            Add("Debug", "PerfInterval",
                "性能采样间隔", "Performance sample interval",
                "性能摘要的采样窗口（秒，建议 5~30）。",
                "Sampling window for the performance summary, in seconds (5 to 30 recommended).");

            // 测试用持久开关：打开后每 5 秒自动显示一次主菜单公告。
            Add("Debug", "AutoShowNewsEvery5Seconds",
                "每隔五秒显示一次公告", "Show announcement every 5 seconds",
                "调试用：打开后立刻生效，每 5 秒自动显示一次主菜单公告面板，关掉开关马上停止。"
                + "这是持久开关，状态会写进配置文件，关游戏重开按原来的值生效。"
                + "它和「显示公告」按钮互不影响，手动按钮照常点一次显示一次。",
                "Debug: when on, the main menu announcement panel is shown automatically every 5 seconds; "
                + "it takes effect immediately and stops as soon as the switch is turned off. This switch is "
                + "persistent - the value is saved in the config file and restored on the next launch. It does "
                + "not interfere with the Show announcement button, which still shows the panel once per click.");

            // 说明：原来的 Debug/ForceShowNews 布尔开关已经改成按钮型配置项（见 NewsForce.cs）。
            // 按钮项不是 BepInEx 的 ConfigEntry，没有 section/key 可供这里查表，它的名称、说明、按钮文字
            // 由 NewsForce 自己按语言维护，所以这里不再保留该条目。
        }

        // ---------------- 反射工具 ----------------

        private static Type _managerType;
        private static Type _dropDownCtrlType;
        private static float _nextTypeScan;

        /// <summary>按全名找类型，找不到返回 null（当前程序集优先，再扫已加载程序集）。</summary>
        private static Type FindType(string fullName)
        {
            try
            {
                Type own = typeof(ConfigLocale).Assembly.GetType(fullName, false);
                if (own != null) return own;

                Type direct = Type.GetType(fullName + ", LethalConfig", false);
                if (direct != null) return direct;

                Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < all.Length; i++)
                {
                    try
                    {
                        Type t = all[i].GetType(fullName, false);
                        if (t != null) return t;
                    }
                    catch (Exception)
                    {
                        // 个别程序集探测会抛，忽略。
                    }
                }
            }
            catch (Exception)
            {
                // 探测失败当作不存在。
            }

            return null;
        }

        private static PropertyInfo FindProperty(Type t, string name)
        {
            while (t != null)
            {
                try
                {
                    PropertyInfo p = t.GetProperty(name,
                        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (p != null) return p;
                }
                catch (Exception)
                {
                    // 忽略，继续找基类。
                }

                t = t.BaseType;
            }

            return null;
        }

        private static FieldInfo FindField(Type t, string name)
        {
            while (t != null)
            {
                try
                {
                    FieldInfo f = t.GetField(name,
                        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (f != null) return f;
                }
                catch (Exception)
                {
                    // 忽略，继续找基类。
                }

                t = t.BaseType;
            }

            return null;
        }

        private static object GetMember(object obj, string name)
        {
            if (obj == null) return null;

            Type t = obj.GetType();
            try
            {
                PropertyInfo p = FindProperty(t, name);
                if (p != null && p.GetIndexParameters().Length == 0) return p.GetValue(obj, null);

                FieldInfo f = FindField(t, name);
                if (f != null) return f.GetValue(obj);
            }
            catch (Exception)
            {
                return null;
            }

            return null;
        }

        private static object GetStaticMember(Type t, string name)
        {
            if (t == null) return null;

            try
            {
                PropertyInfo p = FindProperty(t, name);
                if (p != null && p.GetIndexParameters().Length == 0) return p.GetValue(null, null);

                FieldInfo f = FindField(t, name);
                if (f != null) return f.GetValue(null);
            }
            catch (Exception)
            {
                return null;
            }

            return null;
        }

        private static void SetMember(object obj, string name, object value)
        {
            if (obj == null) return;

            Type t = obj.GetType();
            try
            {
                PropertyInfo p = FindProperty(t, name);
                if (p != null && p.CanWrite && p.GetIndexParameters().Length == 0)
                {
                    p.SetValue(obj, value, null);
                    return;
                }

                FieldInfo f = FindField(t, name);
                if (f != null) f.SetValue(obj, value);
            }
            catch (Exception)
            {
                // 单个字段写失败不影响其余项。
            }
        }

        // ---------------- 应用 ----------------

        private static float _nextItemPass;
        private static float _nextDropdownPass;
        private static bool _loggedMissing;
        private static int _appliedCount;

        private static object[] _controllers;

        /// <summary>由常驻驱动每帧调用，内部自带节流。</summary>
        internal static void Tick()
        {
            float now = Time.realtimeSinceStartup;

            if (now >= _nextItemPass)
            {
                _nextItemPass = now + 2f;
                ApplyItemMeta();
            }

            if (now >= _nextDropdownPass)
            {
                // 面板打开后下拉控件才存在，节流短一点，保证一打开就是对应语言。
                _nextDropdownPass = now + 0.5f;
                ApplyDropDownTexts();
            }
        }

        /// <summary>把分区名/配置项名/说明按当前语言写进 LethalConfig 的 ConfigItem。</summary>
        private static bool ApplyItemMeta()
        {
            float now = Time.realtimeSinceStartup;
            if (_managerType == null && now >= _nextTypeScan)
            {
                _nextTypeScan = now + 5f;
                _managerType = FindType("LethalConfig.LethalConfigManager");
            }

            if (_managerType == null) return false;

            EnsureResolved();

            object mods = GetStaticMember(_managerType, "Mods");
            IDictionary dict = mods as IDictionary;
            if (dict == null) return false;

            int hit = 0;
            List<string> unknown = null;

            foreach (DictionaryEntry pair in dict)
            {
                // 只处理本模组，避免把别的模组同名键（如 General/Language）一起改掉。
                if (!IsOurMod(pair.Key)) continue;

                object mod = pair.Value;
                if (mod == null) continue;

                LocalizeModDescription(mod);

                IEnumerable items = GetMember(mod, "ConfigItems") as IEnumerable;
                if (items == null) continue;

                foreach (object item in items)
                {
                    if (item == null) continue;

                    string section = GetMember(item, "UnderlyingSection") as string;
                    string key = GetMember(item, "UnderlyingName") as string;
                    if (string.IsNullOrEmpty(section) || string.IsNullOrEmpty(key)) continue;

                    Meta meta;
                    if (!Table.TryGetValue(section + "/" + key, out meta))
                    {
                        // 只记录本模组自己的配置项，别的模组的项不关心。
                        if (IsOurSection(section))
                        {
                            if (unknown == null) unknown = new List<string>();
                            if (unknown.Count < 16) unknown.Add(section + "/" + key);
                        }

                        continue;
                    }

                    object options = GetMember(item, "Options");
                    if (options == null) continue;

                    string wantName = _isChinese ? meta.NameZh : meta.NameEn;
                    string wantDesc = _isChinese ? meta.DescZh : meta.DescEn;
                    string wantSection = SectionOf(section);

                    if (!Equals(GetMember(options, "Name"), wantName)) SetMember(options, "Name", wantName);
                    if (!Equals(GetMember(options, "Description"), wantDesc)) SetMember(options, "Description", wantDesc);
                    if (!Equals(GetMember(options, "Section"), wantSection)) SetMember(options, "Section", wantSection);

                    hit++;
                }
            }

            if (hit > 0)
            {
                _appliedCount = hit;
                _loggedMissing = false;
                return true;
            }

            if (unknown != null && !_loggedMissing)
            {
                _loggedMissing = true;
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 配置面板本地化未命中任何配置项，实际键名：" + string.Join(", ", unknown.ToArray()));
            }

            return false;
        }

        private static bool IsOurSection(string section)
        {
            return SectionZh.ContainsKey(section);
        }

        private const string ModDescZh =
            "LethalMenuUI：重做游戏主菜单与设置页的布局、主题外观与性能。" +
            "本页分区名、配置项名称、说明与下拉候选值跟随 [General] Language 切换中英文，只影响本配置页，不改游戏界面文字。";

        private const string ModDescEn =
            "LethalMenuUI: reworks the layout, theme and performance of the main menu and settings page. " +
            "Section names, option names, descriptions and dropdown labels on this page follow [General] Language; only this config page is affected, in-game UI text is untouched.";

        /// <summary>
        /// LethalConfig 会给未直接调用其 API 的模组自动写一句英文的模组介绍，
        /// 中文模式下会变成中英混排，这里按当前语言把它改成对应文案。
        /// </summary>
        private static bool _modDescUnsupported;

        private static void LocalizeModDescription(object mod)
        {
            if (_modDescUnsupported) return;
            try
            {
                EnsureResolved();
                string want = _isChinese ? ModDescZh : ModDescEn;
                string cur = GetMember(mod, "Description") as string;
                if (!string.IsNullOrEmpty(cur) && cur == want) return;

                bool ok = false;

                if (FindProperty(mod.GetType(), "Description") != null || FindField(mod.GetType(), "Description") != null)
                {
                    SetMember(mod, "Description", want);
                    ok = true;
                }

                if (!ok && _managerType != null)
                {
                    MethodInfo m = _managerType.GetMethod("SetModDescription", BindingFlags.Public | BindingFlags.Static);
                    if (m != null)
                    {
                        ParameterInfo[] ps = m.GetParameters();
                        if (ps.Length == 2 && ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(string))
                        {
                            m.Invoke(null, new object[] { LethalMenuUIPlugin.Guid, want });
                            ok = true;
                        }
                    }
                }

                // 当前 LethalConfig 版本的模组对象没有可写描述，写不进去就不必每轮重试。
                if (!ok) _modDescUnsupported = true;
            }
            catch
            {
                _modDescUnsupported = true;
            }
        }

        /// <summary>LethalConfig 的 Mods 字典键就是模组 GUID/名字，只认本模组。</summary>
        private static bool IsOurMod(object key)
        {
            var s = key as string;
            if (string.IsNullOrEmpty(s)) return false;
            if (s.IndexOf(LethalMenuUIPlugin.Guid, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return s.IndexOf("LethalMenuUI", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>缓存本模组的 ConfigItem 引用，供下拉文案阶段排除其他模组的同名项。</summary>
        private static List<object> _ownItems;

        private static bool IsOwnItem(object item)
        {
            if (item == null) return false;
            if (_ownItems == null) EnsureOwnItems();
            // 缓存没建立起来时不拦截，避免下拉文案整批失效。
            if (_ownItems == null || _ownItems.Count == 0) return true;
            return _ownItems.Contains(item);
        }

        private static void EnsureOwnItems()
        {
            Type mt = _managerType != null ? _managerType : FindType("LethalConfig.LethalConfigManager");
            if (mt == null) return;

            var list = new List<object>();
            try
            {
                IDictionary dict = GetStaticMember(mt, "Mods") as IDictionary;
                if (dict == null) return;
                foreach (DictionaryEntry pair in dict)
                {
                    if (!IsOurMod(pair.Key)) continue;
                    IEnumerable items = GetMember(pair.Value, "ConfigItems") as IEnumerable;
                    if (items == null) continue;
                    foreach (object it in items)
                    {
                        if (it != null) list.Add(it);
                    }
                }
            }
            catch (Exception)
            {
                return;
            }

            if (list.Count > 0) _ownItems = list;
        }

        /// <summary>
        /// 把内部的分区键翻成当前语言的分区名。
        /// 自动生成的配置项走 ApplyItemMeta 覆盖分区名；按钮型配置项（NewsForce）没有 ConfigEntry，
        /// 只能自己把分区名写进 Options.Section，需要跟自动项落在同一个分区，所以从这里取。
        /// </summary>
        internal static string SectionFor(string section)
        {
            EnsureResolved();
            return SectionOf(section);
        }

        private static string SectionOf(string section)
        {
            string name;
            if (_isChinese)
            {
                if (SectionZh.TryGetValue(section, out name)) return name;
            }
            else
            {
                if (SectionEn.TryGetValue(section, out name)) return name;
            }

            return section;
        }

        /// <summary>
        /// 下拉候选值只改「显示文字」，绝不改 LethalConfig 内部的索引→真实值映射，
        /// 否则选中「经典」会把配置写成「经典」而不是 Classic。
        /// </summary>
        private static void ApplyDropDownTexts()
        {
            float now = Time.realtimeSinceStartup;

            if (_dropDownCtrlType == null && now >= _nextTypeScan)
            {
                _nextTypeScan = now + 5f;
                _dropDownCtrlType = FindType("LethalConfig.MonoBehaviours.Components.TextDropDownController");
            }

            if (_dropDownCtrlType == null) return;

            EnsureResolved();

            if (_controllers == null || _controllers.Length == 0 || AnyDestroyed(_controllers))
            {
                try
                {
                    _controllers = UnityEngine.Object.FindObjectsOfType(_dropDownCtrlType);
                }
                catch (Exception)
                {
                    _controllers = null;
                }
            }

            if (_controllers == null || _controllers.Length == 0) return;

            for (int i = 0; i < _controllers.Length; i++)
            {
                object ctrl = _controllers[i];
                if (ctrl == null) continue;

                object item = GetMember(ctrl, "ConfigItem");
                if (item == null) continue;
                if (!IsOwnItem(item)) continue;

                string section = GetMember(item, "UnderlyingSection") as string;
                string key = GetMember(item, "UnderlyingName") as string;
                if (string.IsNullOrEmpty(section) || string.IsNullOrEmpty(key)) continue;

                Meta meta;
                if (!Table.TryGetValue(section + "/" + key, out meta)) continue;

                string[] want = _isChinese ? meta.ValuesZh : meta.ValuesEn;
                if (want == null) continue;

                RenderDropDown(ctrl, want);
            }
        }

        private static bool AnyDestroyed(object[] objs)
        {
            for (int i = 0; i < objs.Length; i++)
            {
                if (objs[i] == null) return true;
            }

            return false;
        }

        private static void RenderDropDown(object ctrl, string[] want)
        {
            object ddObj = GetMember(ctrl, "dropdownComponent");
            var dropdown = ddObj as TMPro.TMP_Dropdown;
            if (dropdown == null) return;

            List<TMPro.TMP_Dropdown.OptionData> options;
            try
            {
                options = dropdown.options;
            }
            catch (Exception)
            {
                return;
            }

            if (options == null || options.Count != want.Length) return;

            bool changed = false;
            for (int i = 0; i < options.Count; i++)
            {
                var opt = options[i];
                if (opt == null) continue;
                if (!string.Equals(opt.text, want[i], StringComparison.Ordinal))
                {
                    opt.text = want[i];
                    changed = true;
                }
            }

            if (!changed) return;

            try
            {
                dropdown.RefreshShownValue();
            }
            catch (Exception)
            {
                // 刷新失败不影响配置读写。
            }

            // 语言换了以后，已展开的候选列表也要跟着换。
            try
            {
                var template = dropdown.template;
                if (template != null && template.gameObject.activeInHierarchy)
                {
                    dropdown.Hide();
                    dropdown.Show();
                }
            }
            catch (Exception)
            {
                // 面板没展开时这里什么都不用做。
            }
        }

        // ---------------- 日志 ----------------

        internal static void LogSummary()
        {
            EnsureResolved();
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 配置面板语言: " + (_isChinese ? "中文" : "English")
                + "，判定依据: " + _reason
                + "，已覆盖配置项: " + _appliedCount);
        }

        /// <summary>把 LethalConfig 里当前所有配置项的元数据 dump 成文本，供实机核对语言是否统一。</summary>
        internal static string DumpAll()
        {
            EnsureResolved();

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("语言 = " + (_isChinese ? "中文" : "English") + " | 判定依据 = " + _reason
                + " | LethalConfig 已覆盖项 = " + _appliedCount);
            sb.AppendLine("exported at " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

            if (_managerType == null) _managerType = FindType("LethalConfig.LethalConfigManager");
            if (_managerType == null)
            {
                sb.AppendLine("LethalConfig 未找到，无法 dump。");
                return sb.ToString();
            }

            var dict = GetStaticMember(_managerType, "Mods") as IDictionary;
            if (dict == null)
            {
                sb.AppendLine("Mods 字典不可用，无法 dump。");
                return sb.ToString();
            }

            sb.AppendLine("mod 数量 = " + dict.Count);
            foreach (DictionaryEntry pair in dict)
            {
                sb.AppendLine();
                sb.AppendLine("## mod: " + pair.Key + " (" + (pair.Value == null ? "null" : pair.Value.GetType().Name) + ")");
                if (pair.Value != null)
                {
                    sb.AppendLine("  ModDescription=" + GetMember(pair.Value, "Description"));
                }

                var items = GetMember(pair.Value, "ConfigItems") as IEnumerable;
                if (items == null)
                {
                    sb.AppendLine("  (无 ConfigItems)");
                    continue;
                }

                int n = 0;
                foreach (object item in items)
                {
                    if (item == null) continue;
                    n++;

                    string section = GetMember(item, "UnderlyingSection") as string;
                    string key = GetMember(item, "UnderlyingName") as string;
                    object options = GetMember(item, "Options");

                    sb.AppendLine("  - [" + n + "] " + section + " / " + key
                        + " | type=" + item.GetType().Name
                        + " | Name=" + (options == null ? "-" : GetMember(options, "Name"))
                        + " | Section=" + (options == null ? "-" : GetMember(options, "Section"))
                        + " | Description=" + (options == null ? "-" : GetMember(options, "Description")));
                }

                sb.AppendLine("  合计 " + n + " 项");
            }

            // 下拉候选值当前的显示文本，用来核对下拉文案是否与面板同语言。
            sb.AppendLine();
            sb.AppendLine("## 下拉显示文本");
            Type ctrlType = _dropDownCtrlType != null
                ? _dropDownCtrlType
                : FindType("LethalConfig.MonoBehaviours.Components.TextDropDownController");
            if (ctrlType == null)
            {
                sb.AppendLine("  (类型未解析) 含 DropDown 的类型候选:");
                try
                {
                    foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        Type[] all;
                        try
                        {
                            all = asm.GetTypes();
                        }
                        catch (Exception)
                        {
                            continue;
                        }

                        for (int t = 0; t < all.Length; t++)
                        {
                            string tn = all[t].Name;
                            if (tn.IndexOf("DropDown", StringComparison.OrdinalIgnoreCase) >= 0
                                || tn.IndexOf("Dropdown", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                sb.AppendLine("    " + all[t].FullName + " @ " + asm.GetName().Name);
                            }
                        }
                    }
                }
                catch (Exception)
                {
                    sb.AppendLine("    (枚举失败)");
                }
            }
            if (ctrlType != null)
            {
                try
                {
                    UnityEngine.Object[] ctrls = UnityEngine.Resources.FindObjectsOfTypeAll(ctrlType);
                    if (ctrls == null || ctrls.Length == 0)
                    {
                        ctrls = UnityEngine.Object.FindObjectsOfType(ctrlType);
                    }

                    sb.AppendLine("  控件数 = " + (ctrls == null ? 0 : ctrls.Length)
                        + " | 常驻缓存 = " + (_controllers == null ? 0 : _controllers.Length));
                    if (ctrls != null)
                    {
                        for (int c = 0; c < ctrls.Length; c++)
                        {
                            object ctrl = ctrls[c];
                            if (ctrl == null) continue;

                            object item = GetMember(ctrl, "ConfigItem");
                            var dropdown = GetMember(ctrl, "dropdownComponent") as TMPro.TMP_Dropdown;
                            if (dropdown == null)
                            {
                                if (c == 0)
                                {
                                    var names = new List<string>();
                                    var bf = System.Reflection.BindingFlags.Public
                                        | System.Reflection.BindingFlags.NonPublic
                                        | System.Reflection.BindingFlags.Instance;
                                    foreach (var f in ctrlType.GetFields(bf)) names.Add("f:" + f.Name);
                                    foreach (var pr in ctrlType.GetProperties(bf)) names.Add("p:" + pr.Name);
                                    sb.AppendLine("  [成员] " + string.Join(", ", names.ToArray()));
                                }

                                continue;
                            }

                            var texts = new List<string>();
                            for (int k = 0; k < dropdown.options.Count; k++)
                            {
                                var opt = dropdown.options[k];
                                texts.Add(opt == null ? "-" : opt.text);
                            }

                            sb.AppendLine("  - " + (GetMember(item, "UnderlyingSection") as string) + " / "
                                + (GetMember(item, "UnderlyingName") as string) + " : "
                                + string.Join(" | ", texts.ToArray())
                                + " | 当前显示 = " + (dropdown.captionText == null ? "-" : dropdown.captionText.text));
                        }
                    }
                }
                catch (Exception)
                {
                    sb.AppendLine("  (下拉控件枚举失败)");
                }
            }

            return sb.ToString();
        }
    }
}
