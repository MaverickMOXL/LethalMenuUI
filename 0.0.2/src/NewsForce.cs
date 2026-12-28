using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace LethalMenuUI
{
    /// <summary>
    /// [Debug] 强制显示公告 —— 按钮型配置项。
    ///
    /// 改造前它是 BepInEx 的布尔开关（Config.Bind("Debug","ForceShowNews")）：开着就等于每帧都要求公告面板显示，
    /// 状态还会被写进配置文件，于是「验证一次公告」这件事被做成了持久开关，关游戏重开还亮着。
    /// 现在改成 LethalConfig 的按钮型配置项（GenericButtonConfigItem）：
    ///   · 点一下 → 只投递一次"显示公告"的请求 → MenuUi 下一帧拉起公告面板一次；
    ///   · 不保存任何状态，不写入配置文件，面板不用重启游戏就能接着点；
    ///   · 按钮文案与说明跟其它配置项一样中英双语，语言由 [General] Language 决定。
    /// 全部通过反射接 LethalConfig，没装 LethalConfig 时整类空转，不影响插件其它功能。
    /// </summary>
    internal static class NewsForce
    {
        // ---------------- 文案（中英双语） ----------------
        internal const string NameZh = "显示公告";
        internal const string NameEn = "Show announcement";
        internal const string DescZh = "调试用：点一下立刻显示一次主菜单公告面板，用来核对公告的层级、滚动和主题外观。"
                                     + "这个按钮不保存状态，点几次就显示几次，配置里不会留下开关。";
        internal const string DescEn = "Debug: click to show the main menu announcement panel once, so you can check its "
                                     + "layer order, scrolling and theme look. The button keeps no state - each click shows "
                                     + "the panel once and nothing is written to the config.";
        internal const string ButtonZh = "立即显示一次公告";
        internal const string ButtonEn = "Show announcement now";

        private const string SectionKey = "Debug";

        // ---------------- 运行状态 ----------------
        /// <summary>按钮被点击的次数（含命令行通道触发的次数）。</summary>
        internal static int Clicks { get; private set; }

        /// <summary>公告面板实际被按钮拉起来的次数。</summary>
        internal static int Shown { get; private set; }

        private static int _pending;

        /// <summary>还有没被消费的显示请求。</summary>
        internal static bool HasPending { get { return _pending > 0; } }

        /// <summary>取走一次显示请求（返回 true 表示这次真的该显示一次）。</summary>
        internal static bool TakePending()
        {
            if (_pending <= 0) return false;
            _pending--;
            return true;
        }

        /// <summary>公告面板已经因为按钮请求显示出来了。</summary>
        internal static void NoteShown()
        {
            Shown++;
            Log("按钮触发 #" + Clicks + " -> 公告显示 #" + Shown);
        }

        /// <summary>点一次算一次：只置一个待处理标记，真正的显示交给主菜单下一帧去做。</summary>
        internal static void RequestShow(string source)
        {
            Clicks++;
            _pending++;
            Log("收到显示请求（来源=" + (string.IsNullOrEmpty(source) ? "按钮" : source) + "），累计点击 #" + Clicks
                + "，待处理请求 " + _pending + " 个。");
        }

        /// <summary>按钮的点击回调。LethalConfig 的 GenericButtonHandler 是无参无返回值的委托，签名必须对上。</summary>
        private static void OnClick()
        {
            RequestShow("面板按钮");
        }

        // ---------------- 每隔五秒自动显示一次公告（测试用持久开关） ----------------

        /// <summary>自动显示的间隔（秒）。</summary>
        internal const float AutoInterval = 5f;

        /// <summary>上一轮定时器是否开着，用来识别开关的边沿（刚打开 / 刚关闭）。</summary>
        private static bool _autoWasOn;

        /// <summary>开关刚被关掉、还欠一条"已关闭、定时停止"诊断日志。</summary>
        private static bool _autoClosePending;

        /// <summary>定时器下一次该触发的时刻（Time.realtimeSinceStartup）。</summary>
        private static float _nextAuto;

        /// <summary>本次开启以来定时器自动弹出的次数（不含手动按钮的次数）。</summary>
        internal static int AutoShown { get; private set; }

        /// <summary>
        /// 由 Tick() 每帧调用：读 [Debug] AutoShowNewsEvery5Seconds 的当前值。
        /// 开 → 每 AutoInterval 秒投一次显示请求；关 → 立刻停表，不再投递。
        /// 只在主菜单建好、公告面板找得到的时候才走表：在别处空转会把请求堆在队列里，
        /// 一进主菜单就连着弹好几次，看起来像定时器失控。
        /// </summary>
        private static void TickAutoNews()
        {
            var cfg = LethalMenuUIPlugin.CfgAutoNews;
            bool on = cfg != null && cfg.Value;

            if (!on)
            {
                // _autoClosePending 是给"配置变化回调先于本帧 Tick 到达"这条路径留的：
                // 关开关时 OnAutoNewsChanged() 已经把 _autoWasOn 抹成 false，
                // 只看它的话这里会以为"本来就没开"，那条关闭诊断日志就永远打不出来。
                if (_autoWasOn || _autoClosePending)
                {
                    _autoWasOn = false;
                    _autoClosePending = false;
                    Log("定时显示公告：已关闭，定时停止（本次开启期间自动显示 " + AutoShown + " 次）。");
                }
                return;
            }

            if (!_autoWasOn)
            {
                // 刚打开：先立刻弹一次，让"启用即生效"看得见，之后按 5 秒走表。
                _autoWasOn = true;
                _autoClosePending = false;
                AutoShown = 0;
                _nextAuto = Time.realtimeSinceStartup;
                Log("定时显示公告：已开启，每 " + AutoInterval.ToString("F0") + " 秒自动显示一次公告。");
            }

            if (Time.realtimeSinceStartup < _nextAuto) return;

            // 先看表、后问面板：NewsReady 要沿子页缓存走一遍，每帧都问没有意义。
            // 面板没就绪时表不推进，等于把这次触发挂起，面板一出现就立刻弹 —— 和原来逐帧检查等价。
            if (!MenuUi.NewsReady) return;

            _nextAuto = Time.realtimeSinceStartup + AutoInterval;
            RequestShowByTimer();
        }

        /// <summary>定时器投递：单独计数，不占手动按钮的 Clicks / Shown。</summary>
        private static void RequestShowByTimer()
        {
            AutoShown++;
            _pending++;
            Log("定时器触发 #" + AutoShown + " -> 投递一次显示请求（待处理 " + _pending + " 个，间隔 "
                + AutoInterval.ToString("F0") + " 秒）。");
        }

        /// <summary>
        /// 配置面板里这个开关一变就调：把表重置成"下一帧立刻弹"。
        /// 打开不用等满 5 秒，关闭则下一个 Tick 就把表停掉，两头都不用重启游戏。
        /// </summary>
        internal static void OnAutoNewsChanged()
        {
            if (_autoWasOn)
            {
                // 开关刚被关掉：马上停表，同时记下"还欠一条关闭日志"。
                // 这个回调比下一帧 Tick 先到，如果把状态直接抹平，Tick 就再也看不出
                // "刚才还开着"，那条"已关闭、定时停止"的日志会永远丢。
                _autoClosePending = true;
            }

            _autoWasOn = false;
            _nextAuto = 0f;
        }

        // ---------------- LethalConfig 接入 ----------------
        private static bool _registered;
        private static float _nextTry;
        private static int _tries;
        private static object _item;
        private static object _options;
        private static bool _appliedZh;

        private static Type _managerType;
        private static Type _itemType;
        private static Type _controllerType;

        /// <summary>由 LethalMenuUIRunner 每帧调用：负责在 LethalConfig 就绪后把按钮项注册进去，并跟随语言刷新文案。</summary>
        internal static void Tick()
        {
            if (!_registered)
            {
                if (Time.realtimeSinceStartup < _nextTry) return;
                _nextTry = Time.realtimeSinceStartup + 2f;
                TryRegister();
            }

            if (_registered) RefreshText();

            // 测试用持久开关：每 5 秒自动显示一次公告。跟上面那套按钮项无关，开关没开时这一步什么都不做。
            TickAutoNews();
        }

        private static void TryRegister()
        {
            if (_managerType == null) _managerType = FindType("LethalConfig.LethalConfigManager");
            if (_itemType == null) _itemType = FindType("LethalConfig.ConfigItems.GenericButtonConfigItem");
            Type handlerType = HandlerTypeOf(_itemType);

            if (_managerType == null || _itemType == null || handlerType == null)
            {
                // 没装 LethalConfig：静默空转，别在日志里刷屏。
                _tries++;
                if (_tries == 3) Log("未发现 LethalConfig 的按钮型配置项类型，按钮化配置项跳过（不影响游戏内公告本身）。");
                return;
            }

            try
            {
                MethodInfo callback = typeof(NewsForce).GetMethod("OnClick",
                    BindingFlags.Static | BindingFlags.NonPublic);
                if (callback == null) return;

                Delegate handler = Delegate.CreateDelegate(handlerType, callback);
                string section = ConfigLocale.SectionFor(SectionKey);
                bool zh = ConfigLocale.IsChinese;

                _item = Activator.CreateInstance(_itemType, new object[]
                {
                    section,
                    zh ? NameZh : NameEn,
                    zh ? DescZh : DescEn,
                    zh ? ButtonZh : ButtonEn,
                    handler
                });
                if (_item == null) return;

                _appliedZh = zh;
                _options = GetMember(_item, "Options");
                RegisterIntoManager();

                // AddConfigItem 正常返回就算注册成功。不要再用"引用是否还在列表里"反推：
                // LethalConfig 内部会把项包装一层再存，引用比较必然不命中，接着每 2 秒重试一次，
                // 面板里就会堆出一串同名按钮。列表核对只留作诊断信息。
                _registered = true;
                bool inList = ListContains(_item);
                Log("按钮型配置项已注册：[Debug] " + (zh ? NameZh : NameEn)
                    + "，按钮文字 = " + (zh ? ButtonZh : ButtonEn)
                    + (inList ? "（列表核对命中）" : "（列表核对未命中，按注册成功处理）"));
                ApplyText(zh);
            }
            catch (Exception e)
            {
                _tries++;
                if (_tries <= 3) Log("注册按钮型配置项失败：" + e.Message);
            }
        }

        /// <summary>优先用 AddConfigItem(configItem, assembly) 把按钮项挂到本模组名下；没有这个重载就退回单参数版本。</summary>
        private static void RegisterIntoManager()
        {
            MethodInfo twoArg = null;
            MethodInfo oneArg = null;
            MethodInfo[] all = _managerType.GetMethods(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < all.Length; i++)
            {
                MethodInfo m = all[i];
                if (m.Name != "AddConfigItem") continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length == 2 && twoArg == null) twoArg = m;
                else if (ps.Length == 1 && oneArg == null) oneArg = m;
            }

            if (twoArg != null)
            {
                twoArg.Invoke(null, new object[] { _item, typeof(NewsForce).Assembly });
                return;
            }

            if (oneArg != null) oneArg.Invoke(null, new object[] { _item });
        }

        /// <summary>语言变了就把按钮项的名称/说明/分区/按钮文字换掉；面板开着的话顺带刷一下按钮上的字。</summary>
        private static void RefreshText()
        {
            bool zh = ConfigLocale.IsChinese;
            bool langChanged = zh != _appliedZh;
            if (langChanged)
            {
                _appliedZh = zh;
                ApplyText(zh);
                RefreshOpenButton();
            }
        }

        private static void ApplyText(bool zh)
        {
            if (_options == null) _options = GetMember(_item, "Options");

            SetMember(_options, "Name", zh ? NameZh : NameEn);
            SetMember(_options, "Description", zh ? DescZh : DescEn);
            SetMember(_options, "Section", ConfigLocale.SectionFor(SectionKey));
            SetMember(_options, "ButtonText", zh ? ButtonZh : ButtonEn);

            // 少数版本的基类会把 Options 里的值再拷一份到 ConfigItem 自己的属性上，两处都写一遍更保险。
            SetMember(_item, "Name", zh ? NameZh : NameEn);
            SetMember(_item, "Description", zh ? DescZh : DescEn);
            SetMember(_item, "Section", ConfigLocale.SectionFor(SectionKey));
        }

        /// <summary>面板正好开着时（GenericButtonController 在场上），不用重开面板也能看到新文案。</summary>
        private static void RefreshOpenButton()
        {
            if (_controllerType == null) _controllerType = FindType("LethalConfig.MonoBehaviours.Components.GenericButtonController");
            if (_controllerType == null) return;

            try
            {
                Array all = UnityEngine.Object.FindObjectsOfType(_controllerType);
                if (all == null) return;
                for (int i = 0; i < all.Length; i++)
                {
                    object ctrl = all.GetValue(i);
                    if (ctrl == null) continue;
                    object item = GetMember(ctrl, "ConfigItem");
                    if (!ReferenceEquals(item, _item)) continue;

                    MethodInfo update = _controllerType.GetMethod("UpdateAppearance",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (update != null) update.Invoke(ctrl, null);
                }
            }
            catch (Exception)
            {
                // 面板刷新失败不影响功能，下次开面板自然就对了。
            }
        }

        /// <summary>按钮项是否真的躺在 LethalConfig 的 Mods 列表里（注册成功与否只看这个）。</summary>
        private static bool ListContains(object item)
        {
            try
            {
                IDictionary dict = GetStaticMember(_managerType, "Mods") as IDictionary;
                if (dict == null) return false;
                foreach (DictionaryEntry pair in dict)
                {
                    string key = pair.Key as string;
                    if (string.IsNullOrEmpty(key)) continue;
                    if (key.IndexOf(LethalMenuUIPlugin.Guid, StringComparison.OrdinalIgnoreCase) < 0
                        && key.IndexOf("LethalMenuUI", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    IEnumerable items = GetMember(pair.Value, "ConfigItems") as IEnumerable;
                    if (items == null) continue;
                    foreach (object it in items)
                    {
                        if (ReferenceEquals(it, item)) return true;
                    }
                }
            }
            catch (Exception)
            {
            }

            return false;
        }

        /// <summary>诊断用：把 LethalConfig 里本模组的配置项摊开，确认按钮项只注册了一份。</summary>
        private static string DumpModItems()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== LethalConfig " + LethalMenuUIPlugin.Guid + " 配置项 ===");
            try
            {
                IDictionary dict = GetStaticMember(_managerType, "Mods") as IDictionary;
                if (dict == null)
                {
                    sb.AppendLine("Mods 读取失败");
                    return sb.ToString();
                }

                foreach (DictionaryEntry pair in dict)
                {
                    string key = pair.Key as string;
                    if (string.IsNullOrEmpty(key)) continue;
                    if (key.IndexOf(LethalMenuUIPlugin.Guid, StringComparison.OrdinalIgnoreCase) < 0
                        && key.IndexOf("LethalMenuUI", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    IEnumerable items = GetMember(pair.Value, "ConfigItems") as IEnumerable;
                    int count = 0;
                    var buttonNames = new List<string>();
                    if (items != null)
                    {
                        foreach (object it in items)
                        {
                            count++;
                            if (it == null) continue;
                            object opts = GetMember(it, "Options");
                            object btn = GetMember(opts, "ButtonText");
                            if (btn != null) buttonNames.Add(Convert.ToString(btn));
                        }
                    }

                    sb.AppendLine("mod=" + key + " items=" + count + " buttons=" + buttonNames.Count);
                    for (int i = 0; i < buttonNames.Count; i++) sb.AppendLine("  button[" + i + "] " + buttonNames[i]);
                }
            }
            catch (Exception e)
            {
                sb.AppendLine("dump 异常: " + e.Message);
            }

            return sb.ToString();
        }

        /// <summary>诊断用：把按钮项的当前元数据摊平，验证中英文案到底写进去没有。</summary>
        internal static string DumpState()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== 按钮型配置项 [Debug] 显示公告 ===");
            sb.AppendLine("registered = " + _registered + " | clicks = " + Clicks + " | shown = " + Shown + " | pending = " + _pending);
            sb.AppendLine("language = " + (ConfigLocale.IsChinese ? "Chinese" : "English"));

            object opts = _options ?? GetMember(_item, "Options");
            sb.AppendLine("section = " + GetMember(opts, "Section"));
            sb.AppendLine("name = " + GetMember(opts, "Name"));
            sb.AppendLine("description = " + GetMember(opts, "Description"));
            sb.AppendLine("buttonText = " + GetMember(opts, "ButtonText"));
            sb.AppendLine("inList = " + (_item != null && ListContains(_item)));
            sb.AppendLine("autoNews = " + (LethalMenuUIPlugin.CfgAutoNews != null && LethalMenuUIPlugin.CfgAutoNews.Value)
                          + " | autoShown = " + AutoShown
                          + " | autoInterval = " + AutoInterval.ToString("F0") + "s");
            sb.AppendLine(DumpModItems());
            return sb.ToString();
        }

        // ---------------- 反射小工具 ----------------
        /// <summary>
        /// 取按钮项构造函数的最后一个参数类型，那就是它的点击回调委托。
        /// 比按名字猜委托类型可靠：LethalConfig 里这个委托叫 GenericButtonHandler，但命名空间版本间变过。
        /// </summary>
        private static Type HandlerTypeOf(Type itemType)
        {
            if (itemType != null)
            {
                try
                {
                    ConstructorInfo[] ctors = itemType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
                    for (int i = 0; i < ctors.Length; i++)
                    {
                        ParameterInfo[] ps = ctors[i].GetParameters();
                        if (ps.Length < 5) continue;
                        Type last = ps[ps.Length - 1].ParameterType;
                        if (last != null && typeof(Delegate).IsAssignableFrom(last)) return last;
                    }
                }
                catch (Exception)
                {
                }
            }

            return FindType("LethalConfig.ConfigItems.Options.GenericButtonHandler")
                   ?? FindType("GenericButtonHandler")
                   ?? FindTypeBySimpleName("GenericButtonHandler");
        }

        private static Type FindTypeBySimpleName(string simpleName)
        {
            try
            {
                Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < all.Length; i++)
                {
                    Type[] types;
                    try
                    {
                        types = all[i].GetTypes();
                    }
                    catch (ReflectionTypeLoadException e)
                    {
                        types = e.Types;
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    if (types == null) continue;
                    for (int j = 0; j < types.Length; j++)
                    {
                        Type t = types[j];
                        if (t != null && t.Name == simpleName) return t;
                    }
                }
            }
            catch (Exception)
            {
            }

            return null;
        }

        private static Type FindType(string fullName)
        {
            try
            {
                Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < all.Length; i++)
                {
                    Type t = all[i].GetType(fullName, false);
                    if (t != null) return t;
                }
            }
            catch (Exception)
            {
            }

            return null;
        }

        private static object GetMember(object obj, string name)
        {
            if (obj == null) return null;
            try
            {
                Type t = obj.GetType();
                PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (p != null && p.CanRead) return p.GetValue(obj, null);

                FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null) return f.GetValue(obj);
            }
            catch (Exception)
            {
            }

            return null;
        }

        private static object GetStaticMember(Type t, string name)
        {
            if (t == null) return null;
            try
            {
                PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
                if (p != null && p.CanRead) return p.GetValue(null, null);

                FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.Static);
                if (f != null) return f.GetValue(null);
            }
            catch (Exception)
            {
            }

            return null;
        }

        private static void SetMember(object obj, string name, object value)
        {
            if (obj == null || value == null) return;
            try
            {
                Type t = obj.GetType();
                PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (p != null && p.CanWrite)
                {
                    p.SetValue(obj, value, null);
                    return;
                }

                FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null) f.SetValue(obj, value);
            }
            catch (Exception)
            {
            }
        }

        private static void Log(string msg)
        {
            if (LethalMenuUIPlugin.L != null) LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] NewsForce: " + msg);
        }
    }
}
