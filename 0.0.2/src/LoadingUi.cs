using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalMenuUI
{
    /// <summary>
    /// 进图前那句「正在载入……」（原版 Canvas/MenuContainer/LoadingScreen/LoadingTextContainer/LoadingText）
    /// 的双主题适配。
    ///
    /// 为什么不能直接改原节点：原版 LoadingText 带逐帧动画（透明度与位置每帧被脚本重写），
    /// 直接改 color / anchoredPosition 会被下一帧刷回去，实测无效。所以 Minimal 采取
    /// 「原提示条整层隐藏 + 自建提示条」的做法：自建条不受原脚本控制，位置、配色、底板都稳定。
    ///
    /// 0.0.2 起 Classic 与 Minimal 统一走自建提示条：屏幕纵向留白区（菜单列上方）居中显示，
    /// 下方一条极细主题橙线把「状态提示」与「可点菜单」分成两层；Classic 用暖白状态字，Minimal 用压暗橙字。
    /// 原版那条叠在菜单上的浅橙字不再显示；Vanilla 才还原原版提示条。
    /// 两种主题都不改文本内容与加载逻辑，只处理显示与配色。
    ///
    /// 配色与动效：自建条的字色统一取 ThemeUi.Tokens.LoadingText、下方细线取
    /// ThemeUi.Tokens.LoadingRule，宽度留白与线高走 ThemeUi 的 Space / StrokeWidth 令牌；
    /// 出现与收起不再用 SetActive 硬切，而是把「字色 alpha + 细线 alpha」交给
    /// UiMotion 状态过渡器按 EmphasizedDecelerate 淡入；收起时落位到透明后摘下过渡器。
    /// 原版提示条只在 Vanilla 下还原，且本类从不改它的颜色，因此切回 Vanilla 无需额外恢复动作。
    /// </summary>
    internal static class LoadingUi
    {
        private const float ScanInterval = 0.5f;
        private const float DressInterval = 0.1f;

        private const string ScreenName = "LoadingScreen";
        private const string ContainerName = "LoadingTextContainer";
        private const string TextName = "LoadingText";

        // 自建提示条落在屏幕中心往上 5% 屏高的位置：主菜单按钮列从 66% 屏高往下排，
        // 这里正好是按钮列上方的空白带，留给它的间距再拉大一档，避免和第一行菜单读成一句。
        private const float AnchorYRatio = -0.05f;

        private static float _nextScan;
        private static float _nextDress;

        private static Transform _screen;
        private static Transform _container;
        private static TMP_Text _text;
        private static Transform _host;

        private static GameObject _root;
        private static RectTransform _rootRt;
        private static Image _plate;
        private static TMP_Text _label;

        private static bool _nativeHidden;

        // 自建条的入场过渡器：字色与细线各一条颜色通道（alpha 内含在颜色里），
        // 由 UiMotion.Tick 统一推进；不再靠 SetActive 硬切显隐。
        private static StateTransition _labelState;
        private static StateTransition _plateState;
        private static Color _labelTint;
        private static Color _ruleTint;

        // 自建条当前是否已呈现（用于区分「首次进入可见」与「每 0.1s 的例行复算」）。
        private static bool _shown;

        // 退场淡出进行中：通道跑完前 root 先留着，由 StepExit 关掉。
        private static bool _exitPending;

        private static string _cachedText = "正在载入……";
        private static Color _snapColor;
        private static float _snapSpacing;
        private static float _snapFontSize;
        private static bool _snap;
        private static bool _logged;
        private static bool _preview;
        private static string _resolvedPath;
        private static string _diagSig;

        // 空闲收敛标记：原版载入屏没在显示时，收起自建条 + 还原原版容器只做一次，
        // 之后不再按 DressInterval 反复复算（以前这正是日志刷屏与每 0.1s hide/show 的来源）。
        private static bool _idleSettled;

        // 取色快照日志去重签名：同一组字色/字号只允许打一条。
        private static string _snapLogSig;

        // 全场景 TMP 诊断扫描默认关闭：Resources.FindObjectsOfTypeAll<TMP_Text>()
        // 会遍历整个场景（含未加载对象）并拼接字符串，菜单常驻时属于纯开销。
        private static readonly bool DiagEnabled = false;

        /// <summary>调试用：强制让自建载入条显示/隐藏，便于在主菜单静态画面里核对层级。</summary>
        internal static void TogglePreview()
        {
            _preview = !_preview;

            // 预览开关是即时生效的入口，必须让下一帧就重新走一次 Dress。
            _idleSettled = false;
            _nextDress = 0f;

            if (LethalMenuUIPlugin.L != null)
            {
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 载入提示预览=" + (_preview ? "开" : "关"));
            }
        }

        internal static void Tick()
        {
            float now = Time.unscaledTime;

            // 退场淡出：原版把载入屏藏掉之后本类会先播放一段淡出，由这里每帧收尾。
            // 必须放在所有空闲早退之前，否则一旦收敛成空闲态，淡出就再也没人推进，提示条会挂在屏幕上。
            if (_exitPending)
            {
                StepExit();
            }

            if (now >= _nextScan)
            {
                _nextScan = now + ScanInterval;

                // 性能：已经空闲收敛、且缓存的 LoadingScreen 仍然有效时，
                // 只读一次 activeInHierarchy；不再每 0.5 秒跑一次全场景 GameObject.Find / Canvas 遍历。
                if (_idleSettled && Alive())
                {
                    if (!_preview && _screen.gameObject.activeInHierarchy)
                    {
                        OnNativeShown(_screen);
                    }

                    return;
                }

                Scan();
            }

            if (!Alive())
            {
                return;
            }

            // 空闲（原版载入屏没在显示、也没开预览）时不再按 DressInterval 复算。
            // 旧逻辑是「缓存实例未激活就 Reset+Resolve」，而菜单场景里那份 LoadingScreen
            // 本来就常驻且未激活、属于正常空闲状态，于是每 0.5s 把 _snap 清一次，
            // 再被 Dress 重新 Capture 一次——日志里那 355 条「取色快照」就是这么来的，
            // 顺带每 0.1s 还把原版文本容器 hide/show 一遍。
            bool visible = _preview || _screen.gameObject.activeInHierarchy;
            if (!visible && _idleSettled)
            {
                return;
            }

            if (now < _nextDress)
            {
                return;
            }

            _nextDress = now + DressInterval;
            Dress();
        }

        /// <summary>
        /// 每 0.5s 只做一次轻量检查：当前有没有「正在显示」的载入屏。
        /// 有且不是缓存那份（LoadingScreen 不止一份）才重新解析；没有则视为空闲，保持现有缓存与快照不动。
        /// </summary>
        private static void Scan()
        {
            if (_preview)
            {
                return;
            }

            Transform active = FindActiveScreen();
            if (active != null)
            {
                if (!Alive() || !ReferenceEquals(active, _screen))
                {
                    // 直接按「正在显示的那一份」走事件路径：赋值、取快照、接管展示。
                    // 比先 Reset 再 Resolve 更准——Resolve 内部重新 Find 时可能又拿回未激活的常驻实例。
                    OnNativeShown(active);
                }

                return;
            }

            // 没有载入屏在显示：缓存还有效就什么都不做，避免重复取色与重复定位日志。
            if (Alive())
            {
                // 兜底诊断仍然可开，但默认关闭——正是这条全场景 TMP 扫描以前每 0.5s 跑一次。
                if (DiagEnabled)
                {
                    Diagnose();
                }

                return;
            }

            // 首次进入或节点已失效：静默解析一份常驻实例，只为拿到文本节点与快照来源。
            Reset();
            Resolve();
        }

        /// <summary>找当前真正在显示的 LoadingScreen（未激活的常驻实例不算）。</summary>
        private static Transform FindActiveScreen()
        {
            GameObject direct = GameObject.Find("Systems/UI/Canvas/MenuContainer/" + ScreenName);
            if (direct != null && direct.activeInHierarchy)
            {
                return direct.transform;
            }

            Canvas[] canvases = UnityEngine.Object.FindObjectsOfType<Canvas>();
            for (int i = 0; i < canvases.Length; i++)
            {
                Canvas canvas = canvases[i];
                if (canvas == null || !canvas.isActiveAndEnabled)
                {
                    continue;
                }

                Transform found = canvas.transform.Find("MenuContainer/" + ScreenName);
                if (found != null && found.gameObject.activeInHierarchy)
                {
                    return found;
                }
            }

            return null;
        }

        internal static void Reset()
        {
            // 重新解析前先把原版条放回去：否则换到另一份 LoadingScreen 后，
            // 被我们隐藏的那份会一直关着，Classic 观感与后续加载都会缺东西。
            HideRoot();
            if (_nativeHidden && _container != null)
            {
                _container.gameObject.SetActive(true);
            }

            _screen = null;
            _container = null;
            _text = null;
            _host = null;
            _nativeHidden = false;
            _snap = false;

            // 重新解析后需要重新做一次空闲收敛判断。
            _idleSettled = false;
        }

        private static bool Alive()
        {
            return _text != null && _container != null && _screen != null;
        }

        private static void Diagnose()
        {
            // 临时诊断：真实加载时到底哪一个节点画出了「正在载入……」，以及它此刻是否真的在渲染。
            // 只打与上一次不同的结果，避免刷屏；查清后随修复一起收敛掉。
            // 现在默认关闭：这条路径每次要遍历整个场景的 TMP_Text（含未加载对象）并拼接字符串，
            // 是菜单常驻时的纯开销；需要重新排查时把 DiagEnabled 改回 true 即可。
            if (!DiagEnabled)
            {
                return;
            }

            var texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
            string sig = "";
            int n = 0;
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text t = texts[i];
                if (t == null || string.IsNullOrEmpty(t.text) || t.text.IndexOf("载入", System.StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                n++;
                sig += "[" + PathOf(t.transform) + " '" + t.text.Replace("\n", " ") + "' hier=" + (t.gameObject.activeInHierarchy ? 1 : 0) + "]";
            }

            if (sig == _diagSig)
            {
                return;
            }

            _diagSig = sig;
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 载入文案节点 " + n + " 个 " + (sig.Length == 0 ? "(无)" : sig));
        }

        private static void Resolve()
        {
            GameObject screen = GameObject.Find("Systems/UI/Canvas/MenuContainer/" + ScreenName);
            if (screen == null)
            {
                Canvas[] canvases = UnityEngine.Object.FindObjectsOfType<Canvas>();
                for (int i = 0; i < canvases.Length; i++)
                {
                    Canvas canvas = canvases[i];
                    if (canvas == null || !canvas.isActiveAndEnabled)
                    {
                        continue;
                    }

                    Transform found = canvas.transform.Find("MenuContainer/" + ScreenName);
                    if (found != null)
                    {
                        screen = found.gameObject;
                        break;
                    }
                }
            }

            if (screen == null)
            {
                return;
            }

            Transform container = screen.transform.Find(ContainerName);
            if (container == null)
            {
                return;
            }

            Transform textTf = container.Find(TextName);
            TMP_Text text = textTf != null ? textTf.GetComponent<TMP_Text>() : container.GetComponentInChildren<TMP_Text>(true);
            if (text == null)
            {
                return;
            }

            _screen = screen.transform;
            _container = container;
            _text = text;
            _host = screen.transform.parent;
            _snap = false;

            // 挂在原版 LoadingScreen 上：它被游戏激活的一瞬间就会回调，不依赖我们的轮询能不能撞上那几百毫秒。
            if (screen.GetComponent<LoadingScreenWatcher>() == null)
            {
                screen.AddComponent<LoadingScreenWatcher>();
            }

            if (!_logged || _resolvedPath != PathOf(container))
            {
                _logged = true;
                _resolvedPath = PathOf(container);
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 载入提示已定位：" + _resolvedPath + " 文本=" + text.text);
            }
        }

        private static void Dress()
        {
            bool visible = _preview || _screen.gameObject.activeInHierarchy;

            if (!visible)
            {
                // 空闲收敛：收起自建条 + 把原版文本层放回去，只做一次；
                // 之后 Tick 会凭 _idleSettled 直接返回，不再每 0.1s 反复 hide/show。
                if (_idleSettled)
                {
                    return;
                }

                _idleSettled = true;

                // 空闲时补一次静态快照：此刻原版提示不在点号动画里，字号/字距/字色就是基准值，
                // 自建条后续沿用这套基准，观感与旧版一致；由 Capture 内部签名去重，只留一条日志。
                if (ThemeUi.Styled && !_snap && _text != null)
                {
                    Capture();
                }

                HideRoot();
                if (_nativeHidden && _container != null)
                {
                    _container.gameObject.SetActive(true);
                    _nativeHidden = false;
                }

                return;
            }

            _idleSettled = false;

            // 原版每条提示都是这个节点，文字会随点号动画变化，进入可见状态时抓一次最新文案。
            if (_text != null)
            {
                string current = _text.text;
                if (!string.IsNullOrEmpty(current))
                {
                    _cachedText = current;
                }
            }

            // 两套接管主题统一走自建提示条（Classic 暖白状态字 + 淡橙细线，Minimal 压暗橙字 + 更淡细线），
            // 不再出现「Classic 下这句还留在原版贴字」的割裂；Vanilla 才还原原版。
            if (ThemeUi.Styled)
            {
                if (!_snap)
                {
                    Capture();
                }

                ShowMinimal();
                return;
            }

            HideRoot();
            if (_nativeHidden && _container != null)
            {
                _container.gameObject.SetActive(true);
                _nativeHidden = false;
            }
        }

        private static void Capture()
        {
            _snapColor = _text.color;
            _snapSpacing = _text.characterSpacing;
            _snapFontSize = _text.fontSize;
            _snap = true;

            string sig = _snapColor.r.ToString("F2") + "," + _snapColor.g.ToString("F2") + ","
                + _snapColor.b.ToString("F2") + "," + _snapColor.a.ToString("F2") + ","
                + _snapFontSize.ToString("F1") + "," + _snapSpacing.ToString("F1");

            // 同一组快照只记一条日志：轮询与 LoadingScreenWatcher 都会触发 Capture，
            // 不去重时菜单常驻状态下这条日志会刷满整个 LogOutput.log。
            if (sig == _snapLogSig)
            {
                return;
            }

            _snapLogSig = sig;
            LethalMenuUIPlugin.L.LogInfo(
                "[LethalMenuUI] 载入提示取色快照：字色=RGBA(" + _snapColor.r.ToString("F2") + ", " + _snapColor.g.ToString("F2")
                + ", " + _snapColor.b.ToString("F2") + ", " + _snapColor.a.ToString("F2") + ")"
                + " 字号=" + _snapFontSize.ToString("F1"));
        }

        private static void ShowMinimal()
        {
            if (!_nativeHidden)
            {
                _container.gameObject.SetActive(false);
                _nativeHidden = true;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 载入提示：原版叠字条已隐藏，改用自建提示条");
            }

            EnsureRoot();

            if (_root == null)
            {
                return;
            }

            // 记下进入本次可见之前的状态：只有从「不可见」切到「可见」才播入场，
            // 之后每 0.1s 的例行复算不重复淡入，否则提示会一直闪。
            // 若上一次退场还没淡完就又出现，也算一次入场：从头淡入，别停在半透明。
            bool wasShown = _shown && _root.activeSelf && !_exitPending;

            _exitPending = false;

            if (!_root.activeSelf)
            {
                _root.SetActive(true);
            }

            if (_label != null && _label.text != _cachedText)
            {
                _label.text = _cachedText;
            }

            UpdateLayout();

            if (!wasShown)
            {
                PlayEnter();
            }

            _shown = true;
        }

        private static void HideRoot()
        {
            if (_root != null && _root.activeSelf)
            {
                // 不硬切：先把字与细线淡到透明，再由 StepExit 在通道跑完后关掉 root。
                if (ThemeUi.Styled)
                {
                    PlayExit();
                }
                else
                {
                    // 切回 Vanilla：自建条整条收起，并把主题色调过的字色 / 线色清回透明，
                    // 免得下次切回主题时残留上一次的令牌色。
                    DetachStates();
                    _exitPending = false;

                    if (_label != null)
                    {
                        _label.color = ThemeUi.Clear;
                    }

                    if (_plate != null)
                    {
                        _plate.color = ThemeUi.Clear;
                    }

                    _root.SetActive(false);
                }
            }

            _shown = false;
        }

        /// <summary>退场收尾：两条通道都停了才真正关掉 root；节点被销毁 / 主题切走时也要能把标记清干净。</summary>
        private static void StepExit()
        {
            bool busy = (_labelState != null && _labelState.Busy) || (_plateState != null && _plateState.Busy);
            if (busy && _root != null)
            {
                return;
            }

            DetachStates();
            _exitPending = false;

            if (_root != null)
            {
                _root.SetActive(false);
            }
        }

        private static StateTransition LabelState()
        {
            if (_labelState != null)
            {
                return _labelState;
            }

            _labelState = UiMotion.Attach(_label);
            return _labelState;
        }

        private static StateTransition PlateState()
        {
            if (_plateState != null)
            {
                return _plateState;
            }

            _plateState = UiMotion.Attach(_plate);
            return _plateState;
        }

        /// <summary>把两条过渡器停表并摘下：主题切换、隐藏、重新解析时都要收口，避免通道继续写色。</summary>
        private static void DetachStates()
        {
            if (_labelState != null)
            {
                _labelState.Finish();
                _labelState = null;
            }

            if (_plateState != null)
            {
                _plateState.Finish();
                _plateState = null;
            }
        }

        /// <summary>
        /// 入场：字色与细线从全透明淡到令牌色，字略快、细线略缓，读起来像「状态先浮出来、分隔线随后坐实」。
        /// 只动颜色 alpha，不动位置与字号，热区与文案保持原样。
        /// </summary>
        private static void PlayEnter()
        {
            if (!ThemeUi.Styled)
            {
                return;
            }

            _labelTint = ThemeUi.Tokens.LoadingText;
            _ruleTint = ThemeUi.Tokens.LoadingRule;

            if (_label != null)
            {
                // 先直接落到全透明（此时通道未运行，SetColor 会以 Graphic 当前色为起点），再交给过渡器推上去。
                _label.color = ThemeUi.WithAlpha(_labelTint, 0f);
                var label = LabelState();
                if (label != null)
                {
                    label.SetColor(_labelTint, UiMotion.DialogEnterDuration, MotionCurve.EmphasizedDecelerate);
                }
            }

            if (_plate != null)
            {
                _plate.color = ThemeUi.WithAlpha(_ruleTint, 0f);
                var plate = PlateState();
                if (plate != null)
                {
                    plate.SetColor(_ruleTint, UiMotion.DimInDuration, MotionCurve.StandardDecelerate);
                }
            }
        }

        /// <summary>
        /// 退场：字与细线一起淡到全透明，root 由 StepExit 在通道跑完后关掉。
        /// 只动 alpha，不动位置字号；淡出比淡入快一档（DialogExitDuration），和提示弹窗同一套节奏。
        /// </summary>
        private static void PlayExit()
        {
            if (!ThemeUi.Styled || _root == null)
            {
                return;
            }

            bool started = false;

            if (_label != null)
            {
                var label = LabelState();
                if (label != null)
                {
                    label.SetColor(ThemeUi.WithAlpha(_labelTint.a > 0f ? _labelTint : ThemeUi.Tokens.LoadingText, 0f),
                        UiMotion.DialogExitDuration, MotionCurve.EmphasizedAccelerate);
                    started = true;
                }
            }

            if (_plate != null)
            {
                var plate = PlateState();
                if (plate != null)
                {
                    plate.SetColor(ThemeUi.WithAlpha(_ruleTint.a > 0f ? _ruleTint : ThemeUi.Tokens.LoadingRule, 0f),
                        UiMotion.DialogExitDuration, MotionCurve.EmphasizedAccelerate);
                    started = true;
                }
            }

            if (started)
            {
                _exitPending = true;
            }
        }

        private static void EnsureRoot()
        {
            if (_root != null)
            {
                return;
            }

            // 走到这里说明旧的 root 已被整棵销毁：挂在它上面的过渡器绑的是已销毁的 Graphic，
            // 只能直接扔掉引用，绝不能 Finish（收口会去写一个已销毁对象的颜色）。
            _labelState = null;
            _plateState = null;
            _exitPending = false;

            Transform host = _host != null ? _host : _screen;
            if (host == null)
            {
                return;
            }

            var rootGo = new GameObject("LethalMenuUI.LoadingRoot", typeof(RectTransform));
            _rootRt = (RectTransform)rootGo.transform;
            _rootRt.SetParent(host, false);
            _rootRt.anchorMin = new Vector2(0.5f, 0.5f);
            _rootRt.anchorMax = new Vector2(0.5f, 0.5f);
            _rootRt.pivot = new Vector2(0.5f, 0.5f);
            _rootRt.localScale = Vector3.one;
            _rootRt.SetAsLastSibling();
            _root = rootGo;

            // 细分隔线：提示是"状态"、下面那列是"操作"，纯黑底上并不缺对比度，
            // 缺的是层级——所以不再用半透黑底板，只在提示下方垫一条极细橙线，把两层信息切开。
            var plateGo = new GameObject("Rule", typeof(RectTransform), typeof(Image));
            var plateRt = (RectTransform)plateGo.transform;
            plateRt.SetParent(_rootRt, false);
            plateRt.anchorMin = new Vector2(0.5f, 0.5f);
            plateRt.anchorMax = new Vector2(0.5f, 0.5f);
            plateRt.pivot = new Vector2(0.5f, 0.5f);
            plateRt.localScale = Vector3.one;
            plateRt.anchoredPosition = Vector2.zero;

            _plate = plateGo.GetComponent<Image>();
            // 细线是 1 像素级的分隔，不分级倒圆角，显式走方角语义，避免自动圆角把它吃成虚线。
            ThemeUi.ApplySquare(_plate);
            _plate.raycastTarget = false;
            _ruleTint = ThemeUi.Tokens.LoadingRule;
            // 初始透明：自建条创建后由 PlayEnter 淡入到令牌色，避免出现瞬间的硬边闪一帧。
            _plate.color = ThemeUi.WithAlpha(_ruleTint, 0f);

            var labelGo = new GameObject("Label", typeof(RectTransform));
            var labelRt = (RectTransform)labelGo.transform;
            labelRt.SetParent(_rootRt, false);
            labelRt.anchorMin = new Vector2(0.5f, 0.5f);
            labelRt.anchorMax = new Vector2(0.5f, 0.5f);
            labelRt.pivot = new Vector2(0.5f, 0.5f);
            labelRt.localScale = Vector3.one;
            labelRt.anchoredPosition = Vector2.zero;

            TMP_Text label = labelGo.AddComponent<TextMeshProUGUI>();
            label.font = _text.font;
            label.fontSharedMaterial = _text.fontSharedMaterial;
            label.text = _cachedText;
            label.alignment = TextAlignmentOptions.Center;
            // 只换字色表达「状态播报」的弱化，字距一律沿用原版（放宽容距会打散中文字形排布）。
            _labelTint = ThemeUi.Tokens.LoadingText;
            label.color = ThemeUi.WithAlpha(_labelTint, 0f);
            label.characterSpacing = _text.characterSpacing;
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            _label = label;

            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 载入提示：自建提示条已创建，宿主=" + PathOf(host));
        }

        private static void UpdateLayout()
        {
            if (_rootRt == null || _label == null)
            {
                return;
            }

            float height = 0f;
            if (_rootRt.parent is RectTransform)
            {
                height = ((RectTransform)_rootRt.parent).rect.height;
            }

            if (height <= 1f)
            {
                height = Screen.height;
            }

            var pos = new Vector2(0f, height * AnchorYRatio);
            if ((_rootRt.anchoredPosition - pos).sqrMagnitude > 0.01f)
            {
                _rootRt.anchoredPosition = pos;
            }

            // 字号保持原版：以前乘 0.72 缩小，等于改了字号——中文在小字号下笔画会粘连、观感发虚。
            // 现在只靠字色与下方细线表达层级，不动字形本身。
            float fontSize = _snapFontSize > 0.5f ? _snapFontSize : 18f;
            if (Mathf.Abs(_label.fontSize - fontSize) > 0.01f)
            {
                _label.fontSize = fontSize;
            }

            // 字色统一走主题令牌；入场淡入期间颜色归过渡器管，这里不抢写，否则会把 alpha 顶回 1。
            Color tint = ThemeUi.Tokens.LoadingText;
            if (_labelState == null || !_labelState.Busy)
            {
                if (_label.color != tint)
                {
                    _label.color = tint;
                }
            }

            float spacing = _text != null ? _text.characterSpacing : 0f;
            if (Mathf.Abs(_label.characterSpacing - spacing) > 0.01f)
            {
                _label.characterSpacing = spacing;
            }

            if (_plate != null)
            {
                float textWidth;
                try
                {
                    textWidth = _label.preferredWidth;
                }
                catch (Exception)
                {
                    textWidth = 0f;
                }

                if (float.IsNaN(textWidth) || float.IsInfinity(textWidth) || textWidth < 1f)
                {
                    textWidth = 200f;
                }

                // 宽度留白与线高走主题尺寸令牌：两端各留一档 Space8，线高用 Thin 发丝线。
                var size = new Vector2(textWidth + ThemeUi.Space8 * 2f, ThemeUi.StrokeWidthThin);
                var plateRt = (RectTransform)_plate.transform;
                if ((plateRt.sizeDelta - size).sqrMagnitude > 0.01f)
                {
                    plateRt.sizeDelta = size;
                }

                var rulePos = new Vector2(0f, -(fontSize * 1.15f));
                if ((plateRt.anchoredPosition - rulePos).sqrMagnitude > 0.01f)
                {
                    plateRt.anchoredPosition = rulePos;
                }
            }
        }

        private static string PathOf(Transform t)
        {
            if (t == null)
            {
                return "<空>";
            }

            string path = t.name;
            Transform p = t.parent;
            int guard = 0;
            while (p != null && guard++ < 12)
            {
                path = p.name + "/" + path;
                p = p.parent;
            }

            return path;
        }

        /// <summary>调试用：手动把原版载入屏开/关，复现游戏那次激活，检查自建条是否真的接管。</summary>
        internal static void ToggleNativeForDebug()
        {
            if (!Alive())
            {
                Resolve();
            }

            if (!Alive())
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 载入屏调试：还没定位到原版载入屏");
                return;
            }

            bool on = !_screen.gameObject.activeSelf;
            _screen.gameObject.SetActive(on);
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 载入屏调试：手动" + (on ? "激活" : "关闭") + "原版载入屏");
        }

        /// <summary>原版 LoadingScreen 被激活/关闭时由 LoadingScreenWatcher 回调。</summary>
        internal static void OnNativeShown(Transform screen)
        {
            if (screen == null)
            {
                return;
            }

            if (!ReferenceEquals(_screen, screen))
            {
                Transform container = screen.Find(ContainerName);
                if (container == null)
                {
                    return;
                }

                Transform textTf = container.Find(TextName);
                TMP_Text text = textTf != null ? textTf.GetComponent<TMP_Text>() : container.GetComponentInChildren<TMP_Text>(true);
                if (text == null)
                {
                    return;
                }

                _screen = screen;
                _container = container;
                _text = text;
                _host = screen.parent;
                _snap = false;
                _nativeHidden = false;
            }

            if (_text == null || _container == null)
            {
                return;
            }

            string current = _text.text;
            if (!string.IsNullOrEmpty(current))
            {
                _cachedText = current;
            }

            if (!ThemeUi.Styled)
            {
                return;
            }

            if (!_snap)
            {
                Capture();
            }

            _idleSettled = false;
            ShowMinimal();
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 载入提示：捕获到原版载入屏幕激活，交给主题自建提示条");
        }

        /// <summary>原版 LoadingScreen 关闭：收起自建条并把原版文本层放回去。</summary>
        internal static void OnNativeHidden()
        {
            // 事件路径已经把「收起自建条 + 还原原版容器」做完，标记为空闲已收敛，
            // 避免随后 Tick 再重复一遍同样的操作。
            _idleSettled = true;
            HideRoot();
            if (_nativeHidden && _container != null)
            {
                _container.gameObject.SetActive(true);
                _nativeHidden = false;
            }
        }
    }

    /// <summary>
    /// 轮询撞不上原版载入屏那几百毫秒的显示窗口，所以在 LoadingScreen 上挂这个组件：
    /// 游戏把它 SetActive(true) 的同一帧就回调，比任何按时间间隔的扫描都稳。
    /// </summary>
    internal sealed class LoadingScreenWatcher : MonoBehaviour
    {
        private void OnEnable()
        {
            LoadingUi.OnNativeShown(transform);
        }

        private void OnDisable()
        {
            LoadingUi.OnNativeHidden();
        }
    }
}
