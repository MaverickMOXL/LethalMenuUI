using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LethalMenuUI
{
    /// <summary>
    /// 进游戏后的 ESC 暂停菜单（原版 QuickMenuManager 那套：标题「船员：」+ 继续游戏 / 邀请好友 /
    /// 基础设置 / 模组配置 / 退出游戏）的主题适配。
    ///
    /// 阶段二：发现之后按主题着色。Classic 逐项还原原版快照，Minimal 与主菜单/设置页统一
    /// （底块与描边全透明、裸橙红大字、去掉 "&gt; " 前缀、选中项用文字下方横线表达）。
    /// 位置、热区、点击功能、层级、ESC 开关行为全部不动：横线是按钮的子物体且关闭 raycast，
    /// 只改颜色/字号/字距/文本前缀，不碰任何 RectTransform 布局。
    /// 发现走「定时一次」而不是每帧全场景扫描，且找到就持有引用，只在引用失效时才重新查找。
    /// </summary>
    internal static class EscUi
    {
        // 发现节流：0.5s 一次，只在没持有活引用时才真的去场景里找。
        private const float ScanInterval = 0.5f;
        // ESC 关着的时候用更快的节流去找它：不然按下 ESC 后要等最多 0.5 秒才发现菜单已经开出来，
        // 这段时间画面还是原版排版，看起来就是"先闪一下原版再跳成新版"。
        private const float FastScanInterval = 0.05f;
        private const float DressInterval = 0.1f;
        private const int MaxDumpNodes = 4000;

        private static float _nextScan;
        private static float _nextDress;
        // 上一轮 Dress 写出去的内容指纹（值类型，零 GC），一致就整轮跳过，见 DressStamp。
        private static DressStamp _dressStamp;
        private static bool _hasDressStamp;
        private static Transform _root;

        // 「船员列表常驻显示」用到的 PlayerList 节点缓存，根节点换人时作废重找。
        private static Transform _crewListCache;

        // 「离开对局」确认弹窗（QuickMenu/ConfirmLeaveGame）的节点缓存。
        private static Transform _confirmCache;

        // 上一帧看到的主题名：Tick 中间有 0.5 秒的场景扫描闸门，必须每帧比一次才知道主题刚变了。
        private static string _seenTheme;

        // 上一帧确认弹窗是开着还是关着，以及刚打开时还要抢跑几帧把排版做稳。
        private static bool _confirmWasOpen;
        private static int _confirmFastFrames;

        // 弹窗把 PlayerList 藏起来之前，它本来是开着的吗？关掉弹窗要按这个还原。
        private static bool _crewListBeforeConfirm;

        // 设置子页打开时同样得把名单让出来，这两个字段记录「是不是我们藏的」以及「藏之前它开着没」。
        private static bool _crewListBeforeSettings;
        private static bool _crewListSettingsWasActive;

        // 原版 ESC 左下角常驻的那行「Master volume: xx%」提示，位置正好压在船员卡片上。
        // 卡片里的滑条已经把这件事讲清楚了，接管模式下把它收起来；回 Vanilla 时按记录还原。
        private static Transform _nativeVolumeLabel;
        private static bool _nativeVolumeWasActive;
        private static readonly List<Button> _buttons = new List<Button>();
        private static readonly HashSet<int> _dressed = new HashSet<int>();

        // Minimal 选中横线的尺寸与下沿偏移，全部从间距令牌推导，避免又冒出魔法数字。
        private const float UnderlineWidth = ThemeUi.Space8 + ThemeUi.Space8 + ThemeUi.Space3;
        private const float UnderlineOffset = -(ThemeUi.Space5 + ThemeUi.Space1);

        // 主题快照：Classic 用这些原值逐项还原，保证切回 Classic 与从未装过模组时一致。
        private sealed class Snap
        {
            public Image Bg;
            public Color BgColor;
            public bool BgEnabled;
            public Sprite BgSprite;
            public Image.Type BgType;
            public Outline Stroke;
            public Color StrokeColor;
            public bool StrokeEnabled;
            public Vector2 StrokeDistance;
            public bool StrokeUseAlpha;
            public TextMeshProUGUI Label;
            public Color LabelColor;
            public float LabelFontSize;
            public float LabelSpacing;
            public string LabelText;
            public Image Highlight;
            public Color HighlightColor;

            // Classic 的深红底色块要压住原版 ColorTint 的乘色，只能把 Transition 关掉，
            // 所以这两项也必须进快照，否则切回 Vanilla 时按钮会「颜色对、悬停没反应」。
            public Selectable.Transition Transition;
            public ColorBlock Colors;
        }

        private static readonly Dictionary<Button, Snap> _snaps = new Dictionary<Button, Snap>();
        private static readonly Dictionary<Button, Image> _underlines = new Dictionary<Button, Image>();

        // 主按钮底块的悬停过渡：悬停换行时颜色不再一帧跳到位，而是从当前值插值过去。
        // 只挂在本模块自己写色的按钮上，Vanilla 还原前先收口并摘表。
        private static readonly Dictionary<Button, StateTransition> _btnStates =
            new Dictionary<Button, StateTransition>();

        // Classic 的橙边是本模组自己挂上去的 Outline；原版按钮本来没有，切回 Vanilla 必须连组件一起删，
        // 只把 effectColor 设透明会留下一个空 Outline，别的模组抓到它就会以为这里有描边。
        private static readonly HashSet<Button> _addedStroke = new HashSet<Button>();

        // 船员列表里那些踢人 / 静音图标按钮不套深红块：它们本来就是小图标，
        // 染成一块红反而糊住头像与状态灯。这里缓存一次判定结果，避免每 0.1s 逐个向上找父节点。
        private static readonly Dictionary<Button, bool> _inPlayerList = new Dictionary<Button, bool>();
        private static readonly List<Image> _bg = new List<Image>();
        private static readonly Dictionary<Image, Color> _bgColor = new Dictionary<Image, Color>();
        private static Image _backdrop;
        private static Color _backdropColor;
        private static TextMeshProUGUI _header;
        private static Color _headerColor;
        private static string _appliedTheme;
        private static bool _backdropLogged;

        // 背景块的原始贴图与绘制模式也要快照：0.0.2 起 ESC 面板底板走分级圆角，
        // 切回 Vanilla 只还颜色是不够的，原版九宫格的 sprite/type 必须一起还回去。
        private static readonly Dictionary<Image, Sprite> _bgSprite = new Dictionary<Image, Sprite>();
        private static readonly Dictionary<Image, Image.Type> _bgType = new Dictionary<Image, Image.Type>();

        // 面板淡入：ESC 展开的那一帧把底板颜色压到 alpha=0，再用 UiMotion 的强调减速曲线平滑升到目标色。
        // 一个 Graphic 配一个状态过渡器；通道跑完 UiMotion 自己摘表，这里只留引用。
        private static readonly Dictionary<Image, StateTransition> _bgStates = new Dictionary<Image, StateTransition>();
        private static bool _escOpen;

        // 船员列表（PlayerList）子树：玩家进出会动态增删节点，所以按实例缓存一次子图，
        // 每个节点首次见到时记录原色（Key 用 Image 引用），之后每周期按主题写目标色或还原原色。
        private const int PlKindKeep = 0;
        private const int PlKindPanel = 1;
        private const int PlKindSlotName = 2;
        private const int PlKindAccentIcon = 3;
        private const int PlKindSliderTrack = 4;

        // 列表里的分隔线（原版部分层级会挂一条极细的 Line / Divider 贴图）：只换成分隔令牌色，
        // 找不到这类节点就当它不存在，绝不为了「看起来有分隔」新建节点。
        private const int PlKindDivider = 5;

        private static Transform _playerList;
        private static int _playerListChildren = -1;
        private static float _nextPlayerListRebuild;
        private static readonly List<Image> _plImages = new List<Image>();
        private static readonly Dictionary<Image, Color> _plOrigin = new Dictionary<Image, Color>();
        private static readonly Dictionary<Image, int> _plKind = new Dictionary<Image, int>();
        private static string _plAppliedTheme;

        // 列表子图的原始贴图/绘制模式快照：名条底板走分级圆角，还原主题时要连贴图一起还。
        private static readonly Dictionary<Image, Sprite> _plSprite = new Dictionary<Image, Sprite>();
        private static readonly Dictionary<Image, Image.Type> _plType = new Dictionary<Image, Image.Type>();

        // 名条悬停：指针换行时给旧行、新行各推一次目标色，中间由状态过渡器插值，不逐帧写色。
        private static readonly Dictionary<Image, StateTransition> _plSlotStates = new Dictionary<Image, StateTransition>();
        private static Image _plHoverSlot;

        // ESC 面板配色全部收在 ThemeUi 令牌里（EscBackdrop / EscFrame / ListPanel / ListSlot / ListTrack）：
        // 之前这里的 Minimal 与 Classic 各有一组写死的黑/褐常量，和主菜单、设置页的取色是两套账；
        // 0.0.2 起统一从 ThemeUi 取，主题切换即时生效，也保证「一根橙、三档底」在全模组一致。

        // 子图重建节流：正常情况下靠「实例变化 / 子节点数量变化 / 引用失效」立刻重建，
        // 1s 一次的全量兜底只用于极端情况（列表内部换了容器但子节点数量恰好不变）。
        private const float PlayerListRescanInterval = 1f;

        /// <summary>选中横条相对文字左右各多出的余量（像素）：留一点视觉呼吸，又不至于明显长于文字。</summary>
        // 主 ESC 面板的 5~6 个按钮：原版会在 hover 时逐帧把文字改成黑色、把字号放大，
        // 所以 Minimal 的字色/字号必须在渲染前压一次，节流刷新压不住。只处理这一小撮对象。
        private static readonly List<Button> _mainButtons = new List<Button>();
        private static readonly List<TextMeshProUGUI> _mainLabels = new List<TextMeshProUGUI>();
        private static readonly List<Image> _mainHighlights = new List<Image>();

        /// <summary>主面板按钮的「原始竖排顺序」（收集时按世界坐标从上到下算一次，之后不再变）。</summary>
        private static readonly List<Button> _mainRowOrder = new List<Button>();

        /// <summary>横排前每个按钮的 RectTransform 原值，用于切回 Classic 或关配置时逐项还原。</summary>
        private sealed class RectSnap
        {
            public Vector2 AnchorMin;
            public Vector2 AnchorMax;
            public Vector2 Pivot;
            public Vector2 Pos;
            public Vector2 Size;
            public bool Valid;
        }

        private static readonly Dictionary<Button, RectSnap> _mainRects = new Dictionary<Button, RectSnap>();
        private static bool _mainRowApplied;

        /// <summary>按钮文字标签的原始尺寸：横排时会把标签放宽到能放下整段文字，切走时要还回去。</summary>
        private static readonly Dictionary<TextMeshProUGUI, Vector2> _mainLabelSizes = new Dictionary<TextMeshProUGUI, Vector2>();

        // 横排时文字块的字号/自适应状态快照：还原竖排时要一起还回去，否则回到竖排字仍是缩过的。
        private static readonly Dictionary<TextMeshProUGUI, Vector4> _mainLabelFonts = new Dictionary<TextMeshProUGUI, Vector4>();

        /// <summary>横排前各按钮文字的原对齐方式，切回竖排时还原。</summary>
        private static readonly Dictionary<TextMeshProUGUI, TextAlignmentOptions> _mainLabelAlts =
            new Dictionary<TextMeshProUGUI, TextAlignmentOptions>();

        /// <summary>船员列表底板原始贴图（DialogueBoxSimple 那圈黑丝线）与绘制模式，用于还原。</summary>
        private static Sprite _plPanelSprite;
        private static Image.Type _plPanelType;
        private static bool _plPanelSpriteCaptured;
        private static bool _plPanelSpriteHidden;

        private static readonly Dictionary<Image, Vector2> _lineSize = new Dictionary<Image, Vector2>();
        private static readonly Dictionary<Image, Vector2> _linePos = new Dictionary<Image, Vector2>();
        private static bool _renderHooked;
        private static Canvas _renderCanvas;


        private static Type _qmType;
        private static bool _qmTypeResolved;

        internal static Transform Root { get { return _root; } }
        internal static int ButtonCount { get { return _buttons.Count; } }

        /// <summary>
        /// 主题被改掉了：把两个节流闸门一起清零，下一次 Tick 立刻按新主题重刷。
        /// 只标脏不检查是不够的 —— Tick 里有一道 0.5 秒的场景慢扫闸门，Dress 内部还有 0.1 秒节拍，
        /// 两道叠起来就是用户看到的「切主题要等 0.2~0.4 秒才变色」。
        /// </summary>
        internal static void MarkThemeDirty()
        {
            _nextScan = 0f;
            _nextDress = 0f;
            _hasDressStamp = false;
        }

        internal static void Tick()
        {
            HookRender();

            // 主题一变必须当帧生效，不能等 0.5 秒慢扫（配置回调也会调 MarkThemeDirty，这里再兜一层）。
            var themeNow = ThemeUi.CurrentName;
            if (!string.Equals(themeNow, _seenTheme, StringComparison.Ordinal))
            {
                _seenTheme = themeNow;
                MarkThemeDirty();
            }

            // 确认弹窗是原版 SetActive 出来的，出现的那一帧必须马上接管排版，
            // 否则会先露一帧原版排版、0.1 秒后才被我们搬成横排双按钮，看起来就像连弹了两个界面。
            // 打开时抢跑几帧把排版做稳，之后回到正常节拍。
            bool confirmOpen = ConfirmLeaveOpen();
            if (confirmOpen != _confirmWasOpen)
            {
                _confirmWasOpen = confirmOpen;
                _confirmFastFrames = confirmOpen ? 6 : 0;
                MarkThemeDirty();
            }
            else if (_confirmFastFrames > 0)
            {
                _confirmFastFrames--;
                MarkThemeDirty();
            }

            MaintainCrewListVisibility();

            // 每帧的轻活：Steam 头像取数 + 船员列表滚轮滚动。
            // 不能等 0.1s 的排版节拍，否则滚一下轮子要等好几帧才动，手感很拖。
            // 性能：只在 ESC 真正展开时才驱动——ESC 关着的时候这块每帧空转（输入轮询、头像同步）纯属白费。
            if (_root != null && _root.gameObject.activeInHierarchy)
            {
                PlayerCardUi.Frame();

                // 展开瞬间的面板淡入：只在「关→开」这一帧起手，之后由 UiMotion 每帧推进，不再逐帧写色。
                TickPanelFade();

                // 名条悬停同样只每帧判定一次指针落在哪一行，颜色交给状态过渡器插值。
                TickPlayerListHover();
            }
            else
            {
                // 面板整棵不在了：标记为关闭，下次展开重新起一次淡入。
                _escOpen = false;
            }

            if (Time.unscaledTime < _nextScan)
            {
                return;
            }

            // 没拿到根节点（ESC 关着）时用 50ms 的快节流，打开的一瞬间就能被发现并排版；
            // 拿到根节点之后布局已经稳定，回到 0.5s 慢扫，省开销。
            _nextScan = Time.unscaledTime + (_root == null ? FastScanInterval : ScanInterval);

            var root = Resolve();
            if (root == null)
            {
                if (_root != null)
                {
                    Reset();
                }

                return;
            }

            if (!ReferenceEquals(root, _root))
            {
                _root = root;
                Rebind();
            }
            Dress();
        }

        /// <summary>
        /// 船员列表常驻显示（配置项 EscMenu/CrewListAlwaysVisible）。
        /// 原版只有在房间里除自己以外还有玩家时，才把 ESC 里的 PlayerList 打开；
        /// 单人时那块界面根本不存在，想核对排版只能改代码。
        /// 开关打开后，每帧把这块维持成可见；关闭时完全不插手，一切照原版。
        /// </summary>
        private static void MaintainCrewListVisibility()
        {
            if (_root == null || !_root.gameObject.activeInHierarchy) return;

            if (_crewListCache == null || !_crewListCache.IsChildOf(_root))
            {
                _crewListCache = _root.Find("PlayerList");
            }

            if (_crewListCache == null) return;

            // 「确认离开对局」弹窗开着的时候，玩家名单整块必须消失。
            // 原版只是把弹窗叠在列表上面，卡片会从弹窗四周漏出来，
            // 我们自己给卡片加的 KICK / MUTE 按钮还会和弹窗按钮糊在同一片区域，看着像弹窗按钮写错了字。
            if (ConfirmLeaveOpen())
            {
                if (_crewListCache.gameObject.activeSelf)
                {
                    _crewListBeforeConfirm = true;
                    _crewListCache.gameObject.SetActive(false);
                }

                return;
            }

            // 弹窗关掉了：先把列表还原成弹窗打开前的样子，
            // 之后是否继续常驻显示，才轮到配置项说话。
            if (_crewListBeforeConfirm)
            {
                _crewListBeforeConfirm = false;
                _crewListCache.gameObject.SetActive(true);
            }

            // 设置子页（原版 SettingsPanel）打开时，房间列表同样整块让位：
            // 设置面板是盖在 ESC 根面板上的另一块界面，PlayerList 不在它的显隐体系里，
            // 卡片会从设置页背后透出来，看着就是「设置页面有画面重叠」。
            // 回到 ESC 主界面才按打开前的状态还回去；Vanilla 不插手，照原版走。
            if (!ThemeUi.Vanilla && SettingsUi.PanelVisible)
            {
                if (!_crewListBeforeSettings)
                {
                    _crewListBeforeSettings = true;
                    _crewListSettingsWasActive = _crewListCache.gameObject.activeSelf;
                }

                if (_crewListCache.gameObject.activeSelf)
                {
                    _crewListCache.gameObject.SetActive(false);
                }

                return;
            }

            if (_crewListBeforeSettings)
            {
                _crewListBeforeSettings = false;
                if (_crewListSettingsWasActive)
                {
                    _crewListCache.gameObject.SetActive(true);
                }

                _crewListSettingsWasActive = false;
            }

            var cfg = LethalMenuUIPlugin.CfgEscCrewAlways;
            if (cfg == null || !cfg.Value) return;

            if (!_crewListCache.gameObject.activeSelf)
            {
                _crewListCache.gameObject.SetActive(true);
            }
        }

        /// <summary>
        /// 原版 ESC 左下角那行「Master volume: xx%」提示会不会压到卡片上，取决于分辨率与语言；
        /// 干脆在接管模式下把它收起来，回 Vanilla 时再按记录还原。
        /// 只在首次（或根节点更换后）扫一次全场景文本，之后每次节拍只读一个 activeSelf。
        /// </summary>
        private static void HushNativeVolumeText()
        {
            if (_root == null) return;

            if (_nativeVolumeLabel == null || !_nativeVolumeLabel.IsChildOf(_root))
            {
                _nativeVolumeLabel = FindNativeVolumeLabel();
                _nativeVolumeWasActive = _nativeVolumeLabel != null && _nativeVolumeLabel.gameObject.activeSelf;
            }

            if (_nativeVolumeLabel == null) return;

            if (ThemeUi.Vanilla)
            {
                if (_nativeVolumeLabel.gameObject.activeSelf != _nativeVolumeWasActive)
                {
                    _nativeVolumeLabel.gameObject.SetActive(_nativeVolumeWasActive);
                }

                return;
            }

            if (_nativeVolumeLabel.gameObject.activeSelf)
            {
                _nativeVolumeLabel.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 在原版 ESC 树里找那行以「Master volume」开头的提示文本。
        /// 卡片里我们自己的滑块标签带 LethalMenuUI 前缀，必须排除，否则会把自己的文字藏了。
        /// </summary>
        private static Transform FindNativeVolumeLabel()
        {
            if (_root == null) return null;

            var texts = _root.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                var text = texts[i];
                if (text == null) continue;

                var s = text.text;
                if (string.IsNullOrEmpty(s)) continue;
                if (s.IndexOf("Master volume", StringComparison.OrdinalIgnoreCase) < 0) continue;

                var parent = text.transform.parent;
                if (parent != null && parent.name.StartsWith("LethalMenuUI", StringComparison.Ordinal)) continue;

                return text.transform;
            }

            return null;
        }

        /// <summary>
        /// ESC 里那张「Would you like to leave the …」确认弹窗是否正开着。
        /// 节点路径固定是 QuickMenu 根下的 ConfirmLeaveGame，缓存后每帧只读 activeInHierarchy。
        /// </summary>
        private static bool ConfirmLeaveOpen()
        {
            if (_root == null) return false;

            if (_confirmCache == null || !_confirmCache.IsChildOf(_root))
            {
                _confirmCache = _root.Find("ConfirmLeaveGame");
            }

            return _confirmCache != null && _confirmCache.gameObject.activeInHierarchy;
        }

        /// <summary>
        /// 给 Harmony 补丁用的"打开即排版"入口：ESC 被原版开启的那一刻就同步一次布局，
        /// 这样第一帧上屏就是新样式，不会出现原版位置的一帧残影。
        /// 内部做完整防护，任何异常只记日志，绝不向游戏抛。
        /// </summary>
        internal static void ApplyOnOpen()
        {
            try
            {
                var root = Resolve();
                if (root == null) return;

                if (!ReferenceEquals(root, _root))
                {
                    _root = root;
                    Rebind();
                }

                // 打开瞬间必须强制重刷一次：ESC 关闭时根节点就已经被定位（QuickMenu 常驻在场景里），
                // 那时按钮全部 inactiveInHierarchy，ApplyMainButtonRow 会因「没有可见按钮」提前返回；
                // 而指纹（不含 active 状态）之后一直不变，导致底部横排在真正打开后永远不生效。
                _nextDress = 0f;
                _hasDressStamp = false;
                Dress();
                _nextScan = Time.unscaledTime + ScanInterval;
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] ESC 打开即时排版失败: " + e.Message);
            }
        }

        private static void Reset()
        {
            // 万一是在确认弹窗开着的时候被打断（切场景、重开 ESC），先把被我们藏起来的名单还回去，
            // 否则原版下次打开 ESC 会看到一片空白列表。
            if (_crewListBeforeConfirm && _crewListCache != null)
            {
                _crewListCache.gameObject.SetActive(true);
            }

            _crewListBeforeConfirm = false;

            // 设置子页藏名单同理：退出 ESC / 切场景前还回去，别让原版下次打开是一片空列表。
            if (_crewListBeforeSettings && _crewListCache != null && _crewListSettingsWasActive)
            {
                _crewListCache.gameObject.SetActive(true);
            }

            _crewListBeforeSettings = false;
            _crewListSettingsWasActive = false;

            // 确认弹窗同理：它藏的是原版那两颗按钮，退出 ESC 也要还回去。
            LeaveConfirmUi.Restore();
            _root = null;
            _crewListCache = null;
            _confirmCache = null;
            _nativeVolumeLabel = null;
            _buttons.Clear();
            _dressed.Clear();
            _snaps.Clear();
            _underlines.Clear();
            _bg.Clear();
            _bgColor.Clear();
            _bgSprite.Clear();
            _bgType.Clear();
            // 淡入通道的终点是「主题目标色」，ESC 已经关了，直接收口到目标值再摘引用，
            // 不能让过渡器继续给即将被还原的底板写色。
            FinishBgStates();
            // 按钮底块的悬停通道同理：ESC 关了，先推到终点再摘表，别让过渡器追着旧底图写色。
            FinishBtnStates();
            _escOpen = false;
            _backdrop = null;
            _header = null;
            _appliedTheme = null;
            // 只丢缓存的子图引用与原色表里的失效条目：节点可能只是被 SetActive(false)，
            // 下次打开还是同一批对象，原色必须留着，否则会把 Minimal 目标色当成原版记下来。
            ReleasePlayerList();
            _mainRects.Clear();
            _mainLabelSizes.Clear();
            _mainLabelFonts.Clear();
            _mainLabelAlts.Clear();
            _mainRowApplied = false;
            _mainButtons.Clear();
            _mainLabels.Clear();
            _mainHighlights.Clear();
            _mainRowOrder.Clear();
            _lineSize.Clear();
            _linePos.Clear();
        }

        /// <summary>找 ESC 暂停菜单的根节点。持有活引用期间不重复扫描。</summary>
        private static Transform Resolve()
        {
            if (_root != null)
            {
                return _root;
            }

            var root = FindByQuickMenuManager();
            if (root != null)
            {
                return root;
            }

            return FindByCanvasName();
        }

        /// <summary>优先按游戏自己的 QuickMenuManager 字段拿容器，最准，不依赖节点名字。</summary>
        private static Transform FindByQuickMenuManager()
        {
            var type = QuickMenuType();
            if (type == null)
            {
                return null;
            }

            UnityEngine.Object found = null;
            try
            {
                found = UnityEngine.Object.FindObjectOfType(type);
            }
            catch (Exception)
            {
                return null;
            }

            if (found == null)
            {
                return null;
            }

            // 常见容器字段名优先；都没有就退回实例自己的 GameObject，dump 时再人工确认。
            string[] keys = { "menuContainer", "quickMenu", "menu", "container", "menuUI", "pauseMenu" };
            for (int i = 0; i < keys.Length; i++)
            {
                var t = ReadTransformField(found, keys[i]);
                if (t != null)
                {
                    return t;
                }
            }

            var self = found as Component;
            return self != null ? self.transform : null;
        }

        private static Transform FindByCanvasName()
        {
            Canvas[] canvases;
            try
            {
                canvases = UnityEngine.Object.FindObjectsOfType<Canvas>(true);
            }
            catch (Exception)
            {
                return null;
            }

            for (int i = 0; i < canvases.Length; i++)
            {
                var c = canvases[i];
                if (c == null)
                {
                    continue;
                }

                string n = c.name;
                if (n.IndexOf("QuickMenu", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return c.transform;
                }
            }

            return null;
        }

        private static Type QuickMenuType()
        {
            if (_qmTypeResolved)
            {
                return _qmType;
            }

            _qmTypeResolved = true;
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (Exception)
                {
                    continue;
                }

                for (int j = 0; j < types.Length; j++)
                {
                    string full = types[j].FullName;
                    if (full != null && full.IndexOf("QuickMenuManager", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _qmType = types[j];
                        return _qmType;
                    }
                }
            }

            return _qmType;
        }

        private static Transform ReadTransformField(object obj, string fieldName)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo f = null;
            try
            {
                f = obj.GetType().GetField(fieldName, flags);
            }
            catch (Exception)
            {
                return null;
            }

            if (f == null)
            {
                return null;
            }

            object v;
            try
            {
                v = f.GetValue(obj);
            }
            catch (Exception)
            {
                return null;
            }

            if (v is GameObject go)
            {
                return go.transform;
            }

            var c = v as Component;
            return c != null ? c.transform : null;
        }

        private static void Rebind()
        {
            // 换根节点前先把上一批按钮摆回原版竖排，避免旧对象残留在横排位置。
            RestoreMainButtonRects();
            _mainRects.Clear();
            _mainLabelSizes.Clear();
            _mainLabelFonts.Clear();
            _mainLabelAlts.Clear();
            _mainRowApplied = false;

            _buttons.Clear();
            _dressed.Clear();
            _snaps.Clear();
            _underlines.Clear();
            // _addedStroke 刻意不清：它记录的是"这层描边是我挂的"，
            // 按钮对象若被原版重建，旧引用自然失效；若只是重扫同一批按钮，清掉反而会让橙边再也删不掉。
            _inPlayerList.Clear();
            _appliedTheme = null;
            if (_root == null)
            {
                return;
            }

            var all = _root.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null)
                {
                    _buttons.Add(all[i]);
                }
            }

            CaptureBackgrounds();
            CollectMainButtons();

            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] ESC 菜单已定位: " + PathOf(_root) + "，按钮 " + _buttons.Count + " 个，背景块 " + _bg.Count + " 个，主题=" + ThemeUi.CurrentName);
        }

        // ===================== 主题适配 =====================

        /// <summary>
        /// 背景块采集：只取 ESC 主面板那几块看得见的底图/描边框，
        /// 逐个记录原色。Minimal 下把 alpha 压到 0（RGB 保留，便于还原），
        /// 不 disable 组件、不碰 RectTransform，所以层级、热区、点击与 ESC 开关行为都不变。
        /// </summary>
        private static void CaptureBackgrounds()
        {
            _bg.Clear();
            _bgColor.Clear();
            _bgSprite.Clear();
            _bgType.Clear();
            _bgStates.Clear();
            _escOpen = false;
            _backdrop = null;
            _header = null;

            if (_root == null)
            {
                return;
            }

            var headerT = _root.Find("PlayerList/Image/Header");
            if (headerT != null)
            {
                _header = headerT.GetComponent<TextMeshProUGUI>();
                if (_header != null)
                {
                    _headerColor = _header.color;
                }
            }

            AddBg("Panel");
            AddBg("Panel (2)");
            AddBg("MainButtons");
            AddBg("MainButtons/Panel (1)");
            // 注意：PlayerList/Image 不再进统一背景块（那里 Minimal 是一律压成 alpha=0），
            // 船员列表底板改由 ApplyPlayerList 单独处理：Minimal 用半透明黑托底，Classic 还原原色。

            // 原版 Panel (2) 就是覆盖整个 ESC 菜单的半透明深红底板。
            // Minimal 下把它改成不透明纯黑（纯黑底），Classic 下还原原色。
            var bd = _root.Find("Panel (2)");
            if (bd != null)
            {
                _backdrop = bd.GetComponent<Image>();
                if (_backdrop != null)
                {
                    _backdropColor = _backdrop.color;
                }
            }
        }

        private static void AddBg(string path)
        {
            if (_root == null)
            {
                return;
            }

            var t = _root.Find(path);
            if (t == null)
            {
                return;
            }

            var img = t.GetComponent<Image>();
            if (img == null || _bgColor.ContainsKey(img))
            {
                return;
            }

            _bg.Add(img);
            _bgColor[img] = img.color;

            // 贴图与绘制模式同样只在第一次见到时记：之后我们自己会把它换成圆角九宫格。
            _bgSprite[img] = img.sprite;
            _bgType[img] = img.type;
        }

        private static Snap SnapOf(Button b)
        {
            Snap s;
            if (_snaps.TryGetValue(b, out s) && s != null)
            {
                return s;
            }

            s = new Snap();
            s.Transition = b.transition;
            s.Colors = b.colors;

            var img = b.targetGraphic as Image;
            if (img != null)
            {
                s.Bg = img;
                s.BgColor = img.color;
                s.BgEnabled = img.enabled;
                s.BgSprite = img.sprite;
                s.BgType = img.type;
            }

            var stroke = b.GetComponent<Outline>();
            if (stroke != null)
            {
                s.Stroke = stroke;
                s.StrokeColor = stroke.effectColor;
                s.StrokeEnabled = stroke.enabled;
                s.StrokeDistance = stroke.effectDistance;
                s.StrokeUseAlpha = stroke.useGraphicAlpha;
            }

            s.Label = b.GetComponentInChildren<TextMeshProUGUI>(true);
            if (s.Label != null)
            {
                s.LabelColor = s.Label.color;
                s.LabelFontSize = s.Label.fontSize;
                s.LabelSpacing = s.Label.characterSpacing;
                s.LabelText = s.Label.text;
            }

            var hl = b.transform.Find("SelectionHighlight");
            if (hl != null)
            {
                s.Highlight = hl.GetComponent<Image>();
                if (s.Highlight != null)
                {
                    s.HighlightColor = s.Highlight.color;
                }
            }

            _snaps[b] = s;
            return s;
        }

        /// <summary>
        /// 每 0.1s 幂等刷新一次（只碰已缓存的那几个按钮与背景块，不做全场景扫描）。
        /// Classic 且从未被本模块改过时直接返回，等于完全不介入原版表现。
        /// </summary>
        private static void Dress()
        {
            if (_root == null || _buttons.Count == 0)
            {
                return;
            }

            if (Time.unscaledTime < _nextDress)
            {
                return;
            }

            _nextDress = Time.unscaledTime + DressInterval;

            // 离开对局的确认弹窗是同一套 ESC UI 的一部分，但它的显隐与原版逻辑无关，
            // 这里按同一节拍单独刷一次（内部自己判配置、自己幂等）。
            LeaveConfirmUi.Tick();

            // 原版那行音量提示会和卡片叠在一起，接管模式下收起来。
            HushNativeVolumeText();

            // 船员列表平铺化：跟主题无关，Classic 也要铺，所以放在下面 Classic 早退之前。
            // 但 Styled 主题在下面主题刷新之后还会再刷一次（配色必须跟到主题之后），
            // 同一个 0.1 秒节拍里把整张列表连做两遍纯属浪费，所以这里只留给 Vanilla 走。
            if (!ThemeUi.Styled)
            {
                PlayerCardUi.Tick(PlayerListRoot());
            }

            bool minimal = ThemeUi.Minimal;
            bool styled = ThemeUi.Styled;

            // 主题刚从 Minimal 切回 Classic 时，船员列表单独在这里先还一次原色，避免残留 Minimal 配色。
            if (!minimal && _plAppliedTheme == "Minimal")
            {
                ApplyPlayerList(false);
            }

            // Vanilla：把原版外观还原一次就收手，之后不再介入。
            // 早先这里的闸门是「Classic 且未介入就 return」，Classic 整块原版直出；
            // 现在 Classic 也要接管配色（深红块 + 橙边），所以只有 Vanilla 才允许提前退出。
            if (!styled && _appliedTheme == "Vanilla")
            {
                return;
            }

            // Classic 同样要每 0.1s 压一次：原版 hover 会当场改写按钮字色与字号，
            // 不持续压回的话，鼠标一划过深红块上的橙字就退回原版黑字。
            var pick = minimal ? PickUnderlineTarget() : null;
            var hover = minimal ? null : PointerButton();

            // 0.1 秒一轮的重刷是「静止也抖」的元凶：主题、按钮数、悬停与选中目标只要没变，
            // 这一轮写出去的值必然和上一轮一模一样，而 UGUI 被写一次就给 Canvas 打脏，
            // 帧末重建网格 + TMP 重新光栅化，肉眼就是 1~2 像素的抖。所以先算指纹，
            // 一样就整轮跳过；卡片自己的数据（静音、说话电平）随时会变，那部分不跳过。
            // 0.0.2：指纹从「每次 string.Concat 拼一串」改成值类型结构体逐字段比较（零 GC），
            // 并把「根节点是否激活」纳入指纹（打开/关闭 ESC 都会立刻触发一次重刷）。
            DressStamp stamp = MakeDressStamp(minimal, pick, hover);
            if (!_hasDressStamp || !stamp.Same(_dressStamp))
            {
                _dressStamp = stamp;
                _hasDressStamp = true;
                for (int i = 0; i < _buttons.Count; i++)
                {
                    var b = _buttons[i];
                    if (b == null)
                    {
                        continue;
                    }

                    var s = SnapOf(b);
                    if (s == null)
                    {
                        continue;
                    }

                    Apply(b, s, minimal, pick, hover);
                }

                ApplyBackgrounds(minimal);
                ApplyPlayerList(minimal);
                ApplyPlayerListFrame(minimal);
                ApplyMainButtonRow(minimal);
            }
            // 卡片刷新必须放在主题刷新之后，否则按钮底色与文字颜色会被主题覆盖回橙色。
            // （Classic 下上面已经先铺过一次，这里再铺一次只是让配色跟到主题之后。）
            PlayerCardUi.Tick(PlayerListRoot());

            if (_header != null)
            {
                // 标题（PAUSED / Crew）两套接管主题统一取主题强调色令牌（与按钮字同色），只有 Vanilla 回到原色。
                var want = !styled ? _headerColor : ThemeUi.Tokens.Primary;
                if (_header.color != want)
                {
                    _header.color = want;
                }
            }

            _appliedTheme = ThemeUi.CurrentName;
        }

        /// <summary>
        /// Dress 的内容指纹（值类型，零 GC）：主题、根/列表实例、按钮数、子项数、悬停/选中目标、
        /// 根节点是否激活、配置字号。逐字段比较，全部相同说明这一轮写不出任何新值，整轮跳过。
        /// </summary>
        private struct DressStamp
        {
            internal int Theme;
            internal int RootId;
            internal int ListId;
            internal int ListKids;
            internal int PickId;
            internal int HoverId;
            internal int Active;
            internal int Font;

            internal bool Same(DressStamp o)
            {
                return Theme == o.Theme && RootId == o.RootId && ListId == o.ListId
                    && ListKids == o.ListKids && PickId == o.PickId && HoverId == o.HoverId
                    && Active == o.Active && Font == o.Font;
            }
        }

        private static DressStamp MakeDressStamp(bool minimal, Button pick, Button hover)
        {
            var list = PlayerListRoot();
            var stamp = new DressStamp();
            stamp.Theme = ThemeUi.Minimal ? 2 : (ThemeUi.Styled ? 1 : 0);
            stamp.RootId = _root != null ? _root.GetInstanceID() : 0;
            stamp.ListId = list != null ? list.GetInstanceID() : 0;
            stamp.ListKids = list != null ? list.childCount : 0;
            stamp.PickId = pick != null ? pick.GetInstanceID() : 0;
            stamp.HoverId = hover != null ? hover.GetInstanceID() : 0;
            stamp.Active = _root != null && _root.gameObject.activeInHierarchy ? 1 : 0;
            float font = LethalMenuUIPlugin.CfgFontSize != null ? LethalMenuUIPlugin.CfgFontSize.Value : 0f;
            stamp.Font = Mathf.RoundToInt(font * 100f);
            return stamp;
        }

        /// <summary>
        /// 按钮是否属于船员列表子树：那里由 ApplyPlayerList 单独配色（底板、槽位、滑块各有各的色），
        /// Classic 的深红块不要套上去。结果按按钮缓存，Rebind 时清空。
        /// </summary>
        private static bool InPlayerList(Button b)
        {
            bool cached;
            if (_inPlayerList.TryGetValue(b, out cached))
            {
                return cached;
            }

            bool yes = false;
            var t = b.transform;
            while (t != null)
            {
                if (t.name == "PlayerList")
                {
                    yes = true;
                    break;
                }

                if (_root != null && t == _root)
                {
                    break;
                }

                t = t.parent;
            }

            _inPlayerList[b] = yes;
            return yes;
        }

        /// <summary>
        /// ColorBlock 是 struct，没有 == 运算符，逐字段比一遍；只有真变了才写回，
        /// 避免每 0.1s 给 Selectable 重新赋值触发一次无谓的按钮状态重算。
        /// </summary>
        private static bool SameColors(ColorBlock a, ColorBlock b)
        {
            return a.normalColor == b.normalColor
                && a.highlightedColor == b.highlightedColor
                && a.pressedColor == b.pressedColor
                && a.selectedColor == b.selectedColor
                && a.disabledColor == b.disabledColor
                && Mathf.Approximately(a.colorMultiplier, b.colorMultiplier)
                && Mathf.Approximately(a.fadeDuration, b.fadeDuration);
        }

        /// <summary>
        /// Minimal 下所有按钮文字统一满亮橙、底图与描边全透明，选中态仅靠下划线表达；
        /// Classic 下按钮画成统一暗色圆角底块 + 主题橙细边 + 高亮橙字；
        /// Vanilla 下把快照里的原版值逐项写回。
        /// </summary>
        private static void Apply(Button b, Snap s, bool minimal, Button pick, Button hover)
        {
            var label = s.Label;

            if (minimal)
            {
                // 有明确选中项时，选中项用满亮橙、其余压低透明度；没有任何选中项时全部回到满亮橙，
                // 避免出现“整片按钮都变暗、也没有下划线”的空选中态。
                bool hasPick = pick != null;
                bool selected = hasPick ? ReferenceEquals(pick, b) : IsSelected(b);
                Color labelWant = ThemeUi.Tokens.Primary;

                // Minimal 是「无底块、无边框」：底图压成全透明并去掉圆角，
                // 描边压成全透明（仍保留组件，切回 Classic / Vanilla 时按快照还原）。
                // 船员列表子树里的图标按钮交给 ApplyPlayerList 配色，不在这里抹掉。
                if (!InPlayerList(b))
                {
                    if (s.Bg != null)
                    {
                        if (b.transition != Selectable.Transition.None)
                        {
                            b.transition = Selectable.Transition.None;
                        }

                        if (!s.Bg.enabled) s.Bg.enabled = true;
                        if (s.Bg.sprite != null || s.Bg.type != Image.Type.Simple) ThemeUi.ApplySquare(s.Bg);
                        if (s.Bg.color != ThemeUi.Clear) s.Bg.color = ThemeUi.Clear;
                    }

                    if (s.Stroke != null)
                    {
                        if (s.Stroke.effectColor != ThemeUi.Clear) s.Stroke.effectColor = ThemeUi.Clear;
                        if (!s.Stroke.enabled) s.Stroke.enabled = true;
                    }
                }

                if (label != null)
                {
                    if (label.color != labelWant)
                    {
                        label.color = labelWant;
                    }

                    // 字号/字距属于字形：以前 Minimal 会兜底写 18 号并放宽字距，本地化中文观感直接变粗变散。
                    // 现在只认用户显式配置（<=0 即跟随每个标签自己的原版字号），字距、字重一律归位。
                    FontGuard.ApplySize(label, LethalMenuUIPlugin.CfgFontSize.Value);
                    FontGuard.RestoreSpacing(label);
                    FontGuard.RestoreStyle(label);

                    // 字沿描边（材质层）不再新增：ApplyTextEdge 现在只负责把历史污染恢复到原版。
                    BaconStyle.ApplyTextEdge(label, true);

                    // 用当前文本去箭头，而不是快照文本：快照可能在汉化写入前采集，
                    // 用快照会把按钮文字退回英文原版（Resume / Quit），与 Classic 不一致。
                    string bare = StripArrow(label.text);
                    if (label.text != bare)
                    {
                        label.text = bare;
                    }
                }

                // 原版靠这块橙色高亮图表达选中；Minimal 收起来（压成透明，仍保留 enabled 供判定）。
                if (s.Highlight != null && s.Highlight.color.a > 0.001f)
                {
                    s.Highlight.color = ThemeUi.WithAlpha(s.HighlightColor, 0f);
                }

                RefreshUnderline(b, label, selected);
                return;
            }

            // ── Classic：统一暗色圆角底块 + 1px 主题橙细边 + 高亮橙字，与主菜单按钮、设置页标签同一套视觉 ──
            // 底色块画在按钮自己的 targetGraphic 上（不像 Minimal 那样另建一层），
            // 所以热区、层级、alpha 射线都不变，只是换了个颜色。
            if (ThemeUi.Styled && !InPlayerList(b))
            {
                bool hot = ReferenceEquals(hover, b) || IsSelected(b);

                if (s.Bg != null)
                {
                    // 原版靠 ColorTint 换色，会把这个深红再乘一层，色值就不受控了；先掐掉过渡，
                    // 悬停提亮由下面按指针位置自己写。切回 Vanilla 时用快照把 transition/colors 写回。
                    if (b.transition != Selectable.Transition.None)
                    {
                        b.transition = Selectable.Transition.None;
                    }

                    if (!s.Bg.enabled)
                    {
                        s.Bg.enabled = true;
                    }

                    // 圆角走主题分级：ESC 主按钮只有 30 高，取 Sm 一档（4/6/8 三档里最贴行高的一档），
                    // 与主菜单那种 40+ 高的大按钮的 Md 区分开，避免小行被削成胶囊。
                    if (s.Bg.sprite != ThemeUi.RoundSprite(RoundRadius.Sm) || s.Bg.type != Image.Type.Sliced)
                    {
                        ThemeUi.ApplyRounded(s.Bg, RoundRadius.Sm);
                    }

                    Color block = hot ? ThemeUi.Tokens.PlateHover : ThemeUi.Tokens.PlateIdle;
                    var blockState = BtnState(b, s.Bg);
                    if (blockState != null)
                    {
                        // 悬停/离场都从当前色平滑插值，连点时也不会跳变。
                        blockState.SetColor(block, UiMotion.HoverDuration, MotionCurve.Standard);
                    }
                    else if (s.Bg.color != block)
                    {
                        s.Bg.color = block;
                    }
                }

                // 描边：原版按钮没有，缺就当场挂一个（幂等，记在 _addedStroke 里好回收）。
                var stroke = s.Stroke;
                if (stroke == null)
                {
                    stroke = b.GetComponent<Outline>();
                    if (stroke == null)
                    {
                        stroke = b.gameObject.AddComponent<Outline>();
                        _addedStroke.Add(b);
                    }

                    s.Stroke = stroke;
                }

                if (stroke != null)
                {
                    // 边线随热态走：静息用弱描边令牌，悬停/选中用强调描边令牌。
                    var wantStroke = hot ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant;
                    if (stroke.effectColor != wantStroke)
                    {
                        stroke.effectColor = wantStroke;
                    }

                    // 描边偏移取主题的发丝线宽（1px），不再写字面量。
                    var dist = new Vector2(ThemeUi.StrokeWidthHairline, -ThemeUi.StrokeWidthHairline);
                    if (stroke.effectDistance != dist)
                    {
                        stroke.effectDistance = dist;
                    }

                    // 底图是不透明的深红块，描边必须跟着图形轮廓走；关掉 useGraphicAlpha 反而会让
                    // 1px 橙线恒亮 —— 这里反而要开着，让圆角边缘的 alpha 自然过渡。
                    if (!stroke.useGraphicAlpha)
                    {
                        stroke.useGraphicAlpha = true;
                    }

                    if (!stroke.enabled)
                    {
                        stroke.enabled = true;
                    }
                }

                if (label != null)
                {
                    // 标签走主题强调色令牌（Classic 与 Minimal 的 Primary 同为品牌橙，明度由令牌统一管理）。
                    Color wantLabel = ThemeUi.Tokens.Primary;
                    if (label.color != wantLabel)
                    {
                        label.color = wantLabel;
                    }

                    FontGuard.ApplySize(label, LethalMenuUIPlugin.CfgFontSize.Value);
                    FontGuard.RestoreSpacing(label);
                    FontGuard.RestoreStyle(label);
                    FontGuard.RestoreEdge(label);

                    string bare = StripArrow(label.text);
                    if (label.text != bare)
                    {
                        label.text = bare;
                    }
                }

                // 原版那块橙色高亮图和我们画的深红块叠在一起会变成两块红，Classic 一律收起；
                // 选中/悬停只由底色块提亮一档表达，所以横线也不出现。
                if (s.Highlight != null && s.Highlight.color.a > 0.001f)
                {
                    s.Highlight.color = ThemeUi.WithAlpha(s.HighlightColor, 0f);
                }

                RefreshUnderline(b, label, false);
                return;
            }

            // ── 以下是 Vanilla 的逐项还原 ──
            // 底块可能还停在悬停过渡的中间帧上：先收口（推到目标色）再摘表，
            // 否则下面写回原版色之后过渡器还会继续往底图上写令牌色。
            ReleaseBtnState(b);
            // 过渡与乘色：Classic 期间被关掉/写过，必须原样写回，否则按钮回到"颜色对、悬停没反应"。
            if (b.transition != s.Transition)
            {
                b.transition = s.Transition;
            }

            if (!SameColors(b.colors, s.Colors))
            {
                b.colors = s.Colors;
            }

            // 自己挂上去的那层橙边直接删掉，不留给别的模组当"原版描边"。
            if (_addedStroke.Remove(b))
            {
                var added = b.GetComponent<Outline>();
                if (added != null)
                {
                    UnityEngine.Object.Destroy(added);
                }

                s.Stroke = null;
                s.StrokeEnabled = true;
            }

            if (s.Bg != null)
            {
                // 圆角 sprite 与类型也必须还原：Classic 会把它们换成圆角九宫格。
                if (s.Bg.sprite != s.BgSprite) s.Bg.sprite = s.BgSprite;
                if (s.Bg.type != s.BgType) s.Bg.type = s.BgType;

                if (s.Bg.color != s.BgColor)
                {
                    s.Bg.color = s.BgColor;
                }

                if (s.Bg.enabled != s.BgEnabled)
                {
                    s.Bg.enabled = s.BgEnabled;
                }
            }

            if (s.Stroke != null)
            {
                if (s.Stroke.effectColor != s.StrokeColor)
                {
                    s.Stroke.effectColor = s.StrokeColor;
                }

                if (s.Stroke.enabled != s.StrokeEnabled)
                {
                    s.Stroke.enabled = s.StrokeEnabled;
                }

                // 偏移与 alpha 开关也被 Classic 改过（1 像素、跟随轮廓），一并写回原版值。
                if (s.Stroke.effectDistance != s.StrokeDistance)
                {
                    s.Stroke.effectDistance = s.StrokeDistance;
                }

                if (s.Stroke.useGraphicAlpha != s.StrokeUseAlpha)
                {
                    s.Stroke.useGraphicAlpha = s.StrokeUseAlpha;
                }
            }

            if (s.Highlight != null && s.Highlight.color != s.HighlightColor)
            {
                s.Highlight.color = s.HighlightColor;
            }

            if (label != null)
            {
                if (label.text != s.LabelText)
                {
                    label.text = s.LabelText;
                }

                if (label.color != s.LabelColor)
                {
                    label.color = s.LabelColor;
                }

                // Classic 还原：字形相关全部交给 FontGuard 统一归位（它保存的是接管时的原版值，
                // 并且会识别历史版本写过的 0.30/0.38 暗描边与放宽字距，不会把污染当成原版写回去）。
                FontGuard.RestoreAll(label);
            }

            Image line;
            if (_underlines.TryGetValue(b, out line) && line != null && line.gameObject.activeSelf)
            {
                line.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 采集 ESC 主面板（MainButtons 子树）的按钮与其文字/选中块。原版 QuickMenuManager 在
        /// hover 时会逐帧改写这几处的文字色与字号，只有渲染前压一次才能稳住 Minimal 的观感。
        /// </summary>
        private static void CollectMainButtons()
        {
            _mainButtons.Clear();
            _mainLabels.Clear();
            _mainHighlights.Clear();
            _mainRowOrder.Clear();
            _lineSize.Clear();
            _linePos.Clear();

            if (_root == null)
            {
                return;
            }

            var scope = _root.Find("MainButtons");
            if (scope == null)
            {
                scope = _root;
            }

            var btns = scope.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < btns.Length; i++)
            {
                var b = btns[i];
                if (b == null)
                {
                    continue;
                }

                var label = b.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label == null)
                {
                    continue;
                }

                _mainButtons.Add(b);
                _mainLabels.Add(label);

                var hlT = b.transform.Find("SelectionHighlight");
                if (hlT != null)
                {
                    var hl = hlT.GetComponent<Image>();
                    if (hl != null)
                    {
                        _mainHighlights.Add(hl);
                    }
                }
            }

            CaptureMainButtonOrder();

            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] ESC 主面板按钮 " + _mainButtons.Count + " 个（Minimal 渲染前压色/字号，Classic 不介入）");
        }

        /// <summary>
        /// 记下原版竖排的先后（按屏幕世界坐标从高到低），横排时严格照这个顺序从左往右摆，
        /// 保证「继续游戏」最左、「退出游戏」最右。只在还没有摆成横排时算一次，避免二次收集拿到横排后的坐标。
        /// </summary>
        private static void CaptureMainButtonOrder()
        {
            if (_mainRowApplied || _mainRowOrder.Count > 0)
            {
                return;
            }

            var ordered = new List<Button>(_mainButtons);
            ordered.Sort(delegate (Button a, Button b)
            {
                float ay = WorldY(a);
                float by = WorldY(b);
                return by.CompareTo(ay);
            });

            for (int i = 0; i < ordered.Count; i++)
            {
                if (ordered[i] != null)
                {
                    _mainRowOrder.Add(ordered[i]);
                }
            }
        }

        private static float WorldY(Button b)
        {
            if (b == null)
            {
                return 0f;
            }

            var rt = b.transform as RectTransform;
            if (rt == null)
            {
                return 0f;
            }

            return rt.position.y;
        }

        /// <summary>
        /// 把 ESC 主面板按钮从「竖排一列」摆成「底部横排一行」：只写 RectTransform 的锚点与位置，
        /// 不改按钮的 interactable、raycastTarget、层级、事件，所以点击功能与顺序逻辑全是原版的。
        /// 切回 Classic 或关掉配置时按记录的原值逐项还原。
        /// </summary>
        /// <summary>记录（或取出）按钮横排前的原始矩形，重复调用不会覆盖第一次的快照。</summary>
        /// <summary>
        /// 让横排按钮的文字框自己控制在框内：开 TMP 自适应，上限锁回原始字号（短文案不会被拉大），
        /// 下限 8 号。每帧都调一次，因为选中项会被原版逻辑临时放大字号，不锁会被顶出去压到隔壁。
        /// </summary>
        private static void SnapLabelFont(TextMeshProUGUI label)
        {
            if (label == null)
            {
                return;
            }

            Vector4 snap;
            if (!_mainLabelFonts.TryGetValue(label, out snap))
            {
                return;
            }

            float max = snap.y > 1f ? Mathf.Min(snap.y, 15f) : 15f;

            // 字号上限统一压到 15：原版选中项会被临时放大到 19 号，字号一变字宽就变，
            // 按钮热区还按上一次的字宽算，玩家点在自己看到的字上就命中隔壁。
            // 横排下字框固定成按钮宽，超出时由 TMP 自己往下缩（下限 9 号），既有边界感也不会串行。
            // 同时必须关掉自动换行：像「复制房间 ID」这种长文案在 96 宽的框里会被折成两行，
            // 单行 + 自适应缩字才是横排按钮该有的样子。
            if (label.enableWordWrapping)
            {
                label.enableWordWrapping = false;
            }

            if (label.overflowMode != TextOverflowModes.Overflow)
            {
                label.overflowMode = TextOverflowModes.Overflow;
            }

            if (!label.enableAutoSizing)
            {
                label.enableAutoSizing = true;
            }

            if (Mathf.Abs(label.fontSizeMax - max) > 0.05f)
            {
                label.fontSizeMax = max;
            }

            if (Mathf.Abs(label.fontSize - max) > 0.05f)
            {
                label.fontSize = max;
            }

            if (label.fontSizeMin > 9f)
            {
                label.fontSizeMin = 9f;
            }
        }

        private static RectSnap EnsureMainRect(Button b, RectTransform rt)
        {
            RectSnap snap;
            if (_mainRects.TryGetValue(b, out snap) && snap != null && snap.Valid)
            {
                return snap;
            }

            if (rt == null)
            {
                return null;
            }

            snap = new RectSnap();
            snap.AnchorMin = rt.anchorMin;
            snap.AnchorMax = rt.anchorMax;
            snap.Pivot = rt.pivot;
            snap.Pos = rt.anchoredPosition;
            snap.Size = rt.sizeDelta;
            snap.Valid = true;
            _mainRects[b] = snap;
            return snap;
        }

        /// <summary>
        /// 量一段文字不换行时的自然宽度：优先按 TMP 首选尺寸算，再用已渲染的文字边界兜底，
        /// 保证横排按钮与下划线的宽度真正跟着文字走，而不是跟着原版写死的 214 走。
        /// </summary>
        private static float MeasureLabelWidth(TextMeshProUGUI label)
        {
            if (label == null)
            {
                return 0f;
            }

            string text = StripArrow(label.text);
            if (string.IsNullOrEmpty(text))
            {
                return 0f;
            }

            // 量之前必须先把 TMP 自适应关掉：开着自适应时 preferredWidth / GetPreferredValues
            // 会跟着当前框宽走，量出来的是「框宽」不是「字宽」，横排按钮就会被算窄，
            // 文字于是溢出自己的热区压到隔壁按钮上——这就是点的位置总对不上的根源。
            bool auto = label.enableAutoSizing;
            float keepMin = label.fontSizeMin;
            float keepMax = label.fontSizeMax;
            if (auto)
            {
                label.enableAutoSizing = false;
            }

            if (label.fontSizeMin > label.fontSize)
            {
                label.fontSizeMin = label.fontSize;
            }

            if (label.fontSizeMax < label.fontSize)
            {
                label.fontSizeMax = label.fontSize;
            }

            float w = 0f;
            try
            {
                w = label.GetPreferredValues(text, float.MaxValue, float.MaxValue).x;
            }
            catch (Exception)
            {
                w = 0f;
            }

            if (w < 4f)
            {
                w = label.preferredWidth;
            }

            float bounds = label.textBounds.size.x;
            if (bounds > w)
            {
                w = bounds;
            }

            label.enableAutoSizing = auto;
            label.fontSizeMin = keepMin;
            label.fontSizeMax = keepMax;

            return w > 0f ? w : 0f;
        }

        /// <summary>把过长的选项文字收短（只改显示文字，点击与原版判定不动），避免横排相邻项互相挤压。</summary>
        private static string CompactRowLabel(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            string bare = StripArrow(text);
            if (bare.StartsWith("邀请好友", StringComparison.Ordinal) && bare.Length > 4)
            {
                return "邀请好友";
            }

            if (bare.StartsWith("Invite", StringComparison.OrdinalIgnoreCase))
            {
                return "Invite";
            }

            // LethalConfig 的按钮是别的模组克隆注入的，字距/缩放跟原版不一致，
            // 同样的字号它画出来比原版宽一大截，会把左右两边的按钮压住、点哪都不对。
            // 这里只改显示文字，按钮本体和点击事件仍是那个模组的，功能不受影响。
            if (bare.StartsWith("LethalConfig", StringComparison.OrdinalIgnoreCase))
            {
                return "Config";
            }

            return bare;
        }

        /// <summary>
        /// 可见主面板按钮在 QuickMenu 本地空间里的最高 y（拿不到返回 NaN）。
        /// 船员列表底板用它来给自己封顶：底板底边必须落在按钮顶上方，否则会把按钮整条盖掉。
        /// </summary>
        internal static float MainButtonsTopY()
        {
            var root = Resolve();
            if (root == null || _mainButtons == null || _mainButtons.Count == 0)
            {
                return float.NaN;
            }

            float top = float.NaN;
            var corners = new Vector3[4];
            for (int i = 0; i < _mainButtons.Count; i++)
            {
                var b = _mainButtons[i];
                if (b == null || !b.gameObject.activeInHierarchy)
                {
                    continue;
                }

                var rt = b.transform as RectTransform;
                if (rt == null)
                {
                    continue;
                }

                rt.GetWorldCorners(corners);
                float y = root.InverseTransformPoint(corners[2]).y;
                if (float.IsNaN(top) || y > top)
                {
                    top = y;
                }
            }

            return top;
        }

        private static void ApplyMainButtonRow(bool minimal)
        {
            // Classic 也要横排：竖排时整列按钮正好落在船员列表底板后面，底板一盖，
            // Resume 整条、Invite 大半都看不见 —— 这就是「有的地方都重叠了」。
            bool want = ThemeUi.Styled
                && LethalMenuUIPlugin.CfgEscBottomRow != null
                && LethalMenuUIPlugin.CfgEscBottomRow.Value;

            if (!want)
            {
                if (_mainRowApplied)
                {
                    RestoreMainButtonRects();
                    _mainRowApplied = false;
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] ESC 主面板按钮已还原为原版竖排");
                }

                return;
            }

            // 顺序表为空说明还没采到，等下一次收集。
            if (_mainRowOrder.Count == 0)
            {
                return;
            }

            // 只排当前显示着的按钮：被别的模组藏起来的项不占位，免得中间空一格。
            var list = new List<Button>();
            for (int i = 0; i < _mainRowOrder.Count; i++)
            {
                var b = _mainRowOrder[i];
                if (b != null && b.gameObject.activeInHierarchy && b.transform.parent != null)
                {
                    list.Add(b);
                }
            }

            if (list.Count == 0)
            {
                return;
            }

            float gap = LethalMenuUIPlugin.CfgEscRowGap != null ? Mathf.Max(0f, LethalMenuUIPlugin.CfgEscRowGap.Value) : 36f;

            // 光缩窄按钮没用：量出来 96 的 sizeDelta 渲染出来有 269 个局部单位宽（游戏给按钮加了约 2.8 倍缩放），
            // 而锚点位置是按未缩放单位排的，于是间距还停在 36 —— 每个按钮都能盖住邻居两倍。
            // 间距按「按钮自身宽度的 2.2 倍」兜底：跟缩放同比放大，热区之间才留得出真正的空隙。
            if (LethalMenuUIPlugin.CfgEscRowGap == null || gap < 96f * 2.2f)
            {
                gap = 96f * 2.2f;
            }
            float bottom = LethalMenuUIPlugin.CfgEscRowBottom != null ? LethalMenuUIPlugin.CfgEscRowBottom.Value : 26f;
            bool compact = LethalMenuUIPlugin.CfgEscCompactLabel == null || LethalMenuUIPlugin.CfgEscCompactLabel.Value;

            // 宽度不再写死原版的 214：中文/英文文案长短不一，固定宽度会让「邀请好友加入」「Invite Players」
            // 这类长文字压到隔壁按钮上。这里先按文字实际宽度量一遍，按钮只放大不缩小，
            // 保证每个选项的横条都与自己的文字等宽，相邻选项也不会粘连。
            float total = 0f;
            var widths = new float[list.Count];
            var labels = new TextMeshProUGUI[list.Count];
            var naturalW = new float[list.Count];
            var baseWidths = new float[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                var rt = b.transform as RectTransform;
                var snap = EnsureMainRect(b, rt);
                float baseW = snap != null ? Mathf.Abs(snap.Size.x) : (rt != null ? Mathf.Abs(rt.rect.width) : 214f);

                var label = b.GetComponentInChildren<TextMeshProUGUI>(true);
                labels[i] = label;

                if (compact && label != null)
                {
                    string shortText = CompactRowLabel(label.text);
                    if (shortText != label.text)
                    {
                        label.text = shortText;
                    }
                }

                // 先把字号锁死再量宽度：顺序反了的话量到的是自适应态下的值，
                // 算出来的按钮宽和最终画出来的字宽就是两套数。
                if (label != null && !_mainLabelFonts.ContainsKey(label))
                {
                    _mainLabelFonts[label] = new Vector4(
                        label.enableAutoSizing ? 1f : 0f,
                        label.fontSize,
                        label.fontSizeMin,
                        label.fontSizeMax);
                }

                SnapLabelFont(label);

                // 实测：这套 UI 上文字真正画出来的宽度约是 preferredWidth 的 2.3~2.5 倍
                // （画布缩放和字体字距叠在一起），所以热区不能按 preferredWidth 定，
                // 必须按「画出来的宽度」留，否则字跑到框外面，玩家点在字上却命中隔壁按钮。
                float drawW = label != null ? MeasureLabelWidth(label) : 0f;
                naturalW[i] = drawW;
                baseWidths[i] = baseW;
            }

            // 等宽排布（这才是"点哪里都不对"的根因修复）：
            // 以前每个按钮按「自己文字宽 × 倍率」各自算宽，量出来的宽度和真正画出来的宽度差一个
            // 随画布缩放、字号、字距变化的倍率（实测 1.8~2.5 倍都不固定），于是一条 Settings 能撑到
            // 六百多像素，相邻按钮中心却只隔三百出头 —— 热区互相盖住一大半，点下去命中哪个由
            // Unity 射线顺序决定，玩家点在这个字上却跳去隔壁。现在改成固定等宽：
            // 宽度不靠量，字框 = 按钮宽，字超了让 TMP 自己缩字号，热区和文字永远一一对应。
            // 96 是量出来的，不是随手写的：Canvas 缩放让 1 个局部单位 ≈ 3.6 屏幕像素，
            // 早先写 260 时按钮热区实际有 938 像素宽，而相邻中心只隔 383 像素 —— 五个热区各盖住邻居两倍多，
            // 点 Quit 命中 Config 就是这么来的。96 × 3.6 ≈ 347 像素，比间距窄，正好互不侵入。
            const float RowWidth = 96f;
            const float MinRowWidth = 60f;

            float rowW = RowWidth;
            if (rowW < MinRowWidth)
            {
                rowW = MinRowWidth;
            }

            for (int i = 0; i < list.Count; i++)
            {
                widths[i] = rowW;
                total += rowW;
            }

            total += gap * (list.Count - 1);
            float cursor = -total * 0.5f;

            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                var rt = b.transform as RectTransform;
                if (rt == null)
                {
                    continue;
                }

                EnsureMainRect(b, rt);

                // 底部居中：锚点归到底边中点，x 由左往右累加，y 固定离底 offset + 半个高度。
                float halfW = widths[i] * 0.5f;
                float cx = cursor + halfW;
                cursor += widths[i] + gap;

                var anchor = new Vector2(0.5f, 0f);
                var pivot = new Vector2(0.5f, 0.5f);
                float height = Mathf.Abs(rt.rect.height) > 1f ? Mathf.Abs(rt.rect.height) : 30f;
                var pos = new Vector2(cx, bottom + height * 0.5f);
                var size = new Vector2(widths[i], height);

                if (rt.anchorMin != anchor)
                {
                    rt.anchorMin = anchor;
                }

                if (rt.anchorMax != anchor)
                {
                    rt.anchorMax = anchor;
                }

                if (rt.pivot != pivot)
                {
                    rt.pivot = pivot;
                }

                if ((rt.sizeDelta - size).sqrMagnitude > 0.25f)
                {
                    rt.sizeDelta = size;
                }

                if ((rt.anchoredPosition - pos).sqrMagnitude > 0.25f)
                {
                    rt.anchoredPosition = pos;
                }

                // 文字块同步放宽到按钮宽：原版标签是定宽 214 居中，按钮一放大就会出现
                // "按钮比文字宽、文字却仍被挤在 214 里换行"的错位。
                var label = labels[i];
                if (label != null)
                {
                    var lrt = label.rectTransform;
                    if (!_mainLabelSizes.ContainsKey(label))
                    {
                        _mainLabelSizes[label] = lrt.sizeDelta;
                    }

                    bool stretches = Mathf.Abs(lrt.anchorMax.x - lrt.anchorMin.x) > 0.01f;
                    if (!stretches && Mathf.Abs(Mathf.Abs(lrt.sizeDelta.x) - widths[i]) > 0.5f)
                    {
                        lrt.sizeDelta = new Vector2(widths[i], lrt.sizeDelta.y);
                    }

                    // 兜底防粘连：文字比按钮还宽时（例如「LethalConfig」这类模组名，还有选中时字号被放大到 19 的项），
                    // 光靠放宽按钮治不住——量出来的宽度和实际渲染宽度会有偏差。这里直接开 TMP 自适应，
                    // 上限保持原字号（短文字不变小），下限 8 号，超宽时自己缩到框内，保证永不压到隔壁。
                    if (!_mainLabelFonts.ContainsKey(label))
                    {
                        _mainLabelFonts[label] = new Vector4(
                            label.enableAutoSizing ? 1f : 0f,
                            label.fontSize,
                            label.fontSizeMin,
                            label.fontSizeMax);
                    }

                    SnapLabelFont(label);

                    // 文字对齐统一成水平居中：原版部分按钮是左对齐，文字实际画在标签左侧，
                    // 下面那条橙色横条跟着文字中心走就会偏到左边去（看起来"横条比文字窄/歪"）。
                    // 居中之后文字中心 = 按钮中心，横条也自动落在正中。
                    if (!_mainLabelAlts.ContainsKey(label))
                    {
                        _mainLabelAlts[label] = label.alignment;
                    }

                    var centered = label.alignment;
                    if (centered != TextAlignmentOptions.Center)
                    {
                        label.alignment = TextAlignmentOptions.Center;
                    }
                }
            }

            if (!_mainRowApplied)
            {
                _mainRowApplied = true;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] ESC 主面板按钮已改为底部横排，共 " + list.Count
                    + " 个，间距 " + gap + "，距底 " + bottom);

                for (int i = 0; i < list.Count; i++)
                {
                    var dbg = labels[i];
                    var brt = list[i].GetComponent<RectTransform>();
                    var corners = new Vector3[4];
                    brt.GetWorldCorners(corners);
                    var cv = brt.GetComponentInParent<Canvas>();
                    Camera cam = (cv != null && cv.renderMode != RenderMode.ScreenSpaceOverlay) ? cv.worldCamera : null;
                    Vector2 bl = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
                    Vector2 tr = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
                    string lbInfo = "-";
                    if (dbg != null)
                    {
                        var lc = new Vector3[4];
                        dbg.rectTransform.GetWorldCorners(lc);
                        Vector2 lbl2 = RectTransformUtility.WorldToScreenPoint(cam, lc[0]);
                        Vector2 ltr2 = RectTransformUtility.WorldToScreenPoint(cam, lc[2]);
                        lbInfo = "labelScreenW=" + (ltr2.x - lbl2.x).ToString("F1")
                            + " labelScreenX=" + ((lbl2.x + ltr2.x) * 0.5f).ToString("F1");
                    }
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 横排诊断 #" + i
                        + " name=" + list[i].name
                        + " text=" + (dbg != null ? dbg.text : "<null>")
                        + " prefW=" + (dbg != null ? MeasureLabelWidth(dbg).ToString("F1") : "-")
                        + " fs=" + (dbg != null ? dbg.fontSize.ToString("F1") : "-")
                        + " btnW=" + widths[i].ToString("F1")
                        + " screenW=" + (tr.x - bl.x).ToString("F1")
                        + " screenX=" + ((bl.x + tr.x) * 0.5f).ToString("F1")
                        + " screenY=" + ((bl.y + tr.y) * 0.5f).ToString("F1")
                        + " scale=" + brt.lossyScale.x.ToString("F3")
                        + " " + lbInfo);
                }
            }
        }

        /// <summary>把横排过的按钮按原锚点/位置逐项还原（Classic、关配置、换根节点时都用它）。</summary>
        private static void RestoreMainButtonRects()
        {
            if (_mainRects.Count == 0)
            {
                return;
            }

            foreach (var kv in _mainRects)
            {
                var b = kv.Key;
                var snap = kv.Value;
                if (b == null || snap == null || !snap.Valid)
                {
                    continue;
                }

                var rt = b.transform as RectTransform;
                if (rt == null)
                {
                    continue;
                }

                rt.anchorMin = snap.AnchorMin;
                rt.anchorMax = snap.AnchorMax;
                rt.pivot = snap.Pivot;
                rt.sizeDelta = snap.Size;
                rt.anchoredPosition = snap.Pos;
            }

            // 文字块也还回原宽，否则换回竖排后文字仍按横排时的加宽排版，左右会顶到隔壁。
            foreach (var kv in _mainLabelSizes)
            {
                if (kv.Key != null)
                {
                    kv.Key.rectTransform.sizeDelta = kv.Value;
                }
            }

            _mainLabelSizes.Clear();

            // 字号/自适应状态同样还回原样：竖排下原版是固定字号 + 选中放大，不能被横排的自适应带过去。
            foreach (var kv in _mainLabelFonts)
            {
                var label = kv.Key;
                if (label == null)
                {
                    continue;
                }

                var snap = kv.Value;
                label.fontSizeMin = snap.z;
                label.fontSizeMax = snap.w;
                label.fontSize = snap.y;
                label.enableAutoSizing = snap.x > 0.5f;
            }

            _mainLabelFonts.Clear();

            // 对齐方式也还回原版（原版部分按钮是左对齐），不把横排的居中带进竖排。
            foreach (var kv in _mainLabelAlts)
            {
                if (kv.Key != null)
                {
                    kv.Key.alignment = kv.Value;
                }
            }

            _mainLabelAlts.Clear();
        }

        private static void HookRender()
        {
            if (_renderHooked)
            {
                return;
            }

            _renderHooked = true;
            try
            {
                _renderCanvas = _root != null ? _root.GetComponentInParent<Canvas>() : null;
                Canvas.willRenderCanvases += OnWillRender;
            }
            catch (Exception)
            {
                _renderHooked = false;
            }
        }

        /// <summary>
        /// 渲染前统一压一次：原版 hover 写黑字、放大字号都发生在本帧 Update 里，
        /// 这里在其后、UI 上屏之前纠正，保证 Minimal 下永远裸橙红字、无高亮底条。
        /// Classic 直接返回，等于完全不介入原版表现。
        /// </summary>
        private static void OnWillRender()
        {
            // 本回调位于 Canvas 上屏管线内，一旦抛异常会导致整个 Canvas 的 UI 不再绘制
            // （已实测：读取旧版 Input 在 Input System 工程里抛 InvalidOperationException，
            // 导致暂停菜单完全不出现在画面上）。因此整体兜底，异常即卸载回调。
            try
            {
                OnWillRenderCore();
            }
            catch (Exception ex)
            {
                try
                {
                    Canvas.willRenderCanvases -= OnWillRender;
                }
                catch (Exception)
                {
                }

                _renderHooked = false;
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] ESC 渲染前回调异常，已卸载: " + ex.GetType().Name + " " + ex.Message);
            }
        }

        private static void OnWillRenderCore()
        {
            // 原版 QuickMenuManager 在 hover 时会逐帧改写按钮文字色与字号，0.1s 的 Dress 压不住，会闪一下。
            // Minimal 与 Classic 都接管了字色，所以两套主题都走这里每帧压一次；Vanilla 完全不插手。
            if (!ThemeUi.Styled || _root == null || _mainLabels.Count == 0)
            {
                return;
            }

            if (!_root.gameObject.activeInHierarchy)
            {
                return;
            }

            bool minimal = ThemeUi.Minimal;

            // 字号与字距都不再由主题统写：<=0 表示跟随原版字号，字距一律归位。
            float fs = LethalMenuUIPlugin.CfgFontSize.Value;

            // 原版 hover 时可能同时点亮多个 SelectionHighlight，Minimal 只允许一个按钮带下划线。
            var chosen = minimal ? PickUnderlineTarget() : null;
            Color labelWant = ThemeUi.Tokens.Primary;

            for (int i = 0; i < _mainLabels.Count; i++)
            {
                var label = _mainLabels[i];
                if (label == null || !label.gameObject.activeInHierarchy)
                {
                    continue;
                }

                string bare = StripArrow(label.text);
                if (label.text != bare)
                {
                    label.text = bare;
                }

                if (label.color != labelWant)
                {
                    label.color = labelWant;
                }

                FontGuard.ApplySize(label, fs);
                FontGuard.RestoreSpacing(label);
                FontGuard.RestoreStyle(label);
                FontGuard.RestoreEdge(label);

                // 横线只属于 Minimal；Classic 用深红底色块表达选中，不画线。
                if (minimal && i < _mainButtons.Count)
                {
                    RefreshUnderline(_mainButtons[i], label, chosen != null && _mainButtons[i] == chosen);
                }
            }

            for (int i = 0; i < _mainHighlights.Count; i++)
            {
                var hl = _mainHighlights[i];
                if (hl != null && hl.color.a > 0.001f)
                {
                    hl.color = ThemeUi.WithAlpha(hl.color, 0f);
                }
            }
        }

        /// <summary>验证用：让游戏自己打开暂停菜单。模拟按键在部分环境下会被游戏输入层吞掉。</summary>
        internal static string OpenForTest()
        {
            var type = QuickMenuType();
            if (type == null)
            {
                return "未找到 QuickMenuManager 类型";
            }

            UnityEngine.Object found = null;
            try
            {
                found = UnityEngine.Object.FindObjectOfType(type);
            }
            catch (Exception)
            {
                found = null;
            }

            if (found == null)
            {
                return "未找到 QuickMenuManager 实例（不在游戏场景内？）";
            }

            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            string[] methods = { "OpenQuickMenu", "openQuickMenu", "OpenMenu" };
            for (int i = 0; i < methods.Length; i++)
            {
                var m = type.GetMethod(methods[i], flags, null, Type.EmptyTypes, null);
                if (m == null)
                {
                    continue;
                }

                try
                {
                    m.Invoke(found, null);
                    return "调用 " + methods[i] + "() 成功";
                }
                catch (Exception ex)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 调用 " + methods[i] + " 失败: " + ex.Message);
                }
            }

            // 兜底：直接置 isMenuOpen 并激活容器。
            try
            {
                var f = type.GetField("isMenuOpen", flags);
                if (f != null)
                {
                    f.SetValue(found, true);
                }

                var t = ReadTransformField(found, "menuContainer");
                if (t != null)
                {
                    t.gameObject.SetActive(true);
                    return "兜底打开：isMenuOpen=true + menuContainer 激活";
                }
            }
            catch (Exception ex)
            {
                return "兜底打开失败: " + ex.Message;
            }

            return "没有可用的打开入口";
        }

        /// <summary>验证用：关闭暂停菜单，恢复游戏。</summary>
        internal static string CloseForTest()
        {
            var type = QuickMenuType();
            if (type == null)
            {
                return "未找到 QuickMenuManager 类型";
            }

            UnityEngine.Object found = null;
            try
            {
                found = UnityEngine.Object.FindObjectOfType(type);
            }
            catch (Exception)
            {
                found = null;
            }

            if (found == null)
            {
                return "未找到 QuickMenuManager 实例";
            }

            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            string[] methods = { "CloseQuickMenu", "closeQuickMenu", "CloseMenu" };
            for (int i = 0; i < methods.Length; i++)
            {
                var m = type.GetMethod(methods[i], flags, null, Type.EmptyTypes, null);
                if (m == null)
                {
                    continue;
                }

                try
                {
                    m.Invoke(found, null);
                    return "调用 " + methods[i] + "() 成功";
                }
                catch (Exception)
                {
                }
            }

            try
            {
                var f = type.GetField("isMenuOpen", flags);
                if (f != null)
                {
                    f.SetValue(found, false);
                }

                var t = ReadTransformField(found, "menuContainer");
                if (t != null)
                {
                    t.gameObject.SetActive(false);
                    return "兜底关闭：isMenuOpen=false + menuContainer 隐藏";
                }
            }
            catch (Exception ex)
            {
                return "兜底关闭失败: " + ex.Message;
            }

            return "没有可用的关闭入口";
        }

        /// <summary>
        /// 命令行验证用：切换 ESC 面板里原版子节点 "PlayerList"（玩家/邀请好友那块）的显隐，
        /// 单人环境下也能把这块界面调出来截图核对。
        /// 只改 activeSelf，不动任何主题数据、不改层级、不改位置。
        /// </summary>
        public static string TogglePlayerListForTest()
        {
            if (_root == null)
            {
                _root = Resolve();
                if (_root == null)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] ESC 玩家列表预览 -> 未找到 ESC 菜单");
                    return "未找到 ESC 菜单（不在游戏场景内？）";
                }
            }

            var list = _root.Find("PlayerList");
            if (list == null)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] ESC 玩家列表预览 -> 未找到 PlayerList");
                return "未找到 PlayerList";
            }

            bool next = !list.gameObject.activeSelf;
            list.gameObject.SetActive(next);
            var state = next ? "True" : "False";
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] ESC 玩家列表预览 -> active=" + state);
            return "ESC 玩家列表预览 -> active=" + state + " path=" + PathOf(list);
        }

        /// <summary>
        /// 背景块的目标色：一条式子覆盖这几块底图的三套主题。淡入起点与稳态写色共用同一份推导，
        /// 免得「淡入结束写一次、稳态又写一次」两处各算一遍，色值在半路漂移。
        /// </summary>
        private static Color BackgroundWant(Image img, bool minimal, Color origin)
        {
            if (ReferenceEquals(img, _backdrop))
            {
                // 全屏底板：两套主题统一用 ThemeUi.Tokens.Background（Classic 暖黑半透、Minimal 纯黑半透），
                // 保持半透明能看见身后场景；Vanilla 原样还原。
                return ThemeUi.Styled ? ThemeUi.Tokens.Background : origin;
            }

            if (minimal)
            {
                // Minimal 把这几块面板压成透明（露出纯黑背板），RGB 留着便于还原。
                return ThemeUi.WithAlpha(origin, 0f);
            }

            if (ThemeUi.Styled)
            {
                // Classic 统一成 EscFrame 暖炭色，alpha 沿用原版，遮罩透明度不变。
                return ThemeUi.WithAlpha(ThemeUi.Tokens.EscFrame, origin.a);
            }

            return origin;
        }

        /// <summary>
        /// 背景块的贴图与圆角：全屏遮罩保持直角（圆角会把身后画面的四角露出来，像少画了一块），
        /// 其余面板走 Lg 一档。Vanilla 连 sprite/type 一起还原 —— 原版九宫格不能被留成我们的圆角贴图。
        /// </summary>
        private static void ApplyBackgroundRound(Image img)
        {
            Sprite sprite;
            if (!_bgSprite.TryGetValue(img, out sprite))
            {
                return;
            }

            Image.Type type;
            if (!_bgType.TryGetValue(img, out type))
            {
                type = Image.Type.Sliced;
            }

            if (!ThemeUi.Styled)
            {
                if (img.sprite != sprite)
                {
                    img.sprite = sprite;
                }

                if (img.type != type)
                {
                    img.type = type;
                }

                return;
            }

            if (ReferenceEquals(img, _backdrop))
            {
                ThemeUi.ApplySquare(img);
                return;
            }

            ThemeUi.ApplyRounded(img, RoundRadius.Lg);
        }

        private static void ApplyBackgrounds(bool minimal)
        {
            for (int i = 0; i < _bg.Count; i++)
            {
                var img = _bg[i];
                if (img == null)
                {
                    continue;
                }

                Color origin;
                if (!_bgColor.TryGetValue(img, out origin))
                {
                    continue;
                }

                Color want = BackgroundWant(img, minimal, origin);

                if (ReferenceEquals(img, _backdrop) && minimal && !_backdropLogged)
                {
                    _backdropLogged = true;
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] ESC 全屏底板 " + PathOf(_backdrop.transform)
                        + " 原色=" + ColorOf(origin) + " → 主题目标=" + ColorOf(want));
                }

                ApplyBackgroundRound(img);

                // 淡入通道在跑的时候由它逐帧接管颜色：这里一写就会把它推回起点，画面闪一下。
                StateTransition fade;
                if (_bgStates.TryGetValue(img, out fade) && fade != null && fade.Busy)
                {
                    continue;
                }

                if (img.color != want)
                {
                    img.color = want;
                }
            }
        }

        /// <summary>收口全部面板淡入通道再丢引用：只对还活着的 Graphic 调 Finish。</summary>
        private static void FinishBgStates()
        {
            foreach (var kv in _bgStates)
            {
                if (kv.Key != null && kv.Value != null)
                {
                    kv.Value.Finish();
                }
            }

            _bgStates.Clear();
        }

        /// <summary>
        /// 面板展开淡入：只在 ESC「由关到开」的那一帧起手，把每块底板从同一色相的 alpha=0
        /// 平滑升到目标色。主体走 EmphasizedDecelerate + DialogEnterDuration，与弹窗同一节奏；
        /// 颜色全程不变、只抬透明度，观感是面板浮出来，而不是整块闪一下。
        /// Vanilla 要求 100% 原版外观，所以连起手都不做。
        /// </summary>
        private static void TickPanelFade()
        {
            if (_root == null || !_root.gameObject.activeInHierarchy)
            {
                _escOpen = false;
                return;
            }

            if (_escOpen)
            {
                return;
            }

            _escOpen = true;

            if (!ThemeUi.Styled)
            {
                return;
            }

            bool minimal = ThemeUi.Current == ModeTheme.Minimal;
            for (int i = 0; i < _bg.Count; i++)
            {
                var img = _bg[i];
                if (img == null)
                {
                    continue;
                }

                Color origin;
                if (!_bgColor.TryGetValue(img, out origin))
                {
                    continue;
                }

                StateTransition fade;
                if (!_bgStates.TryGetValue(img, out fade) || fade == null)
                {
                    fade = UiMotion.Attach(img);
                    _bgStates[img] = fade;
                }

                Color want = BackgroundWant(img, minimal, origin);

                // 先收口上一轮（同一块底板上次展开可能还没跑完），再把起点钉到透明。
                fade.Finish();
                img.color = ThemeUi.WithAlpha(want, 0f);
                fade.SetColor(want, UiMotion.DialogEnterDuration, MotionCurve.EmphasizedDecelerate);
            }
        }

        // ===================== 船员列表（PlayerList）可读性 =====================

        /// <summary>
        /// 采集 / 重建船员列表子图的 Image 清单：范围严格限定在 PlayerList 子树内，
        /// 不碰 ESC 其它按钮与别的界面。玩家进出会让原版重建这些节点，所以在
        /// 「实例变化 / 直接子节点数量变化 / 缓存引用失效」时重建，另有 1s 一次兜底重扫。
        /// </summary>
        private static void EnsurePlayerList()
        {
            var list = _root != null ? _root.Find("PlayerList") : null;
            if (list == null)
            {
                ResetPlayerList();
                return;
            }

            bool rebuild = _playerList == null
                || !ReferenceEquals(_playerList, list)
                || list.childCount != _playerListChildren
                || HasDeadPlayerListRef()
                || Time.unscaledTime >= _nextPlayerListRebuild;

            if (!rebuild)
            {
                return;
            }

            _nextPlayerListRebuild = Time.unscaledTime + PlayerListRescanInterval;
            _playerList = list;
            _playerListChildren = list.childCount;
            _plImages.Clear();
            PurgeDeadPlayerListRef();

            var imgs = list.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < imgs.Length; i++)
            {
                var img = imgs[i];
                if (img == null)
                {
                    continue;
                }

                // 原色只在第一次见到该节点时记录：之后本模块写的是目标色，不能再拿目标色当原色。
                if (!_plOrigin.ContainsKey(img))
                {
                    _plOrigin[img] = img.color;
                    _plKind[img] = ClassifyPlayerListNode(img);
                    // 贴图与绘制模式同理只在第一次记录：名条马上会被换成圆角九宫格，
                    // 拿换过的值当原图，切回 Vanilla 就还原不回原版那张。
                    _plSprite[img] = img.sprite;
                    _plType[img] = img.type;
                }

                _plImages.Add(img);
            }
        }

        private static bool HasDeadPlayerListRef()
        {
            for (int i = 0; i < _plImages.Count; i++)
            {
                if (_plImages[i] == null)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>被销毁节点的引用从原色/分类表里剔除，避免字典随进出玩家无限增长。</summary>
        private static void PurgeDeadPlayerListRef()
        {
            List<Image> dead = null;
            foreach (var kv in _plOrigin)
            {
                if (kv.Key == null)
                {
                    if (dead == null)
                    {
                        dead = new List<Image>();
                    }

                    dead.Add(kv.Key);
                }
            }

            if (dead == null)
            {
                return;
            }

            for (int i = 0; i < dead.Count; i++)
            {
                _plOrigin.Remove(dead[i]);
                _plKind.Remove(dead[i]);
                _plSprite.Remove(dead[i]);
                _plType.Remove(dead[i]);
                ReleaseSlotState(dead[i]);
            }
        }

        private static void ResetPlayerList()
        {
            FinishSlotStates();
            _playerList = null;
            _playerListChildren = -1;
            _nextPlayerListRebuild = 0f;
            _plImages.Clear();
            _plOrigin.Clear();
            _plKind.Clear();
            _plSprite.Clear();
            _plType.Clear();
            _plAppliedTheme = null;
        }

        /// <summary>ESC 关闭时调用：只丢缓存子图与失效引用，保留还活着的节点的原色记录。</summary>
        private static void ReleasePlayerList()
        {
            FinishSlotStates();
            _playerList = null;
            _playerListChildren = -1;
            _nextPlayerListRebuild = 0f;
            _plImages.Clear();
            PurgeDeadPlayerListRef();
        }

        /// <summary>
        /// 按相对路径给节点分类（只在采集时算一次）：底板、玩家名条、图标、滑条轨道、其余保持原样。
        /// 名称全部来自原版结构实测，不做模糊猜测。
        /// </summary>
        private static int ClassifyPlayerListNode(Image img)
        {
            string path = PlayerListRelativePath(img.transform);
            if (path.Length == 0)
            {
                return PlKindKeep;
            }

            if (string.Equals(path, "Image", StringComparison.Ordinal))
            {
                return PlKindPanel;
            }

            // 图标类先判：万一它们挂在 PlayerNameButton 底下，也不能被名条的黑色压掉。
            if (path.IndexOf("ProfileIcon", StringComparison.Ordinal) >= 0
                || path.IndexOf("KickButton", StringComparison.Ordinal) >= 0
                || path.IndexOf("Handle", StringComparison.Ordinal) >= 0)
            {
                return PlKindAccentIcon;
            }

            if (path.IndexOf("PlayerNameButton", StringComparison.Ordinal) >= 0)
            {
                return PlKindSlotName;
            }

            if (path.IndexOf("Background", StringComparison.Ordinal) >= 0)
            {
                return PlKindSliderTrack;
            }

            // 滑条左侧的小图标在原版里就叫 "Image"（非根节点），与主题橙统一。
            if (string.Equals(img.transform.name, "Image", StringComparison.Ordinal))
            {
                return PlKindAccentIcon;
            }

            // 分隔：原版行与行之间偶有极细的 Line / Divider 贴图。放在最后判、只认名字，
            // 免得把名条 / 图标 / 滑条里名字带 Line 的子图抢走；找不到就当作没有分隔线
            // （绝不新建节点去凑视觉）。
            string name = img.transform.name;
            if (name.IndexOf("Line", StringComparison.Ordinal) >= 0
                || name.IndexOf("Divider", StringComparison.Ordinal) >= 0
                || name.IndexOf("Separator", StringComparison.Ordinal) >= 0)
            {
                return PlKindDivider;
            }

            // Fill 等本来就 disabled / 无 sprite，保持原样不写色。
            return PlKindKeep;
        }

        private static string PlayerListRelativePath(Transform t)
        {
            if (_playerList == null || t == null)
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            var cur = t;
            int guard = 0;
            while (cur != null && !ReferenceEquals(cur, _playerList) && guard++ < 32)
            {
                if (sb.Length > 0)
                {
                    sb.Insert(0, '/');
                }

                sb.Insert(0, cur.name);
                cur = cur.parent;
            }

            return sb.ToString();
        }

        /// <summary>给船员卡片布局用的根节点访问器（内部会顺带做一次节流重建）。</summary>
        internal static Transform PlayerListRoot()
        {
            EnsurePlayerList();
            return _playerList;
        }

        /// <summary>
        /// 按主题写船员列表配色：Minimal 用半透明黑底/灰轨道/主题橙图标提对比，
        /// Classic 逐个还原首次记录的原色。只改 Image.color，不动 active、层级、
        /// RectTransform、文字内容、interactable、raycastTarget。
        /// </summary>
        private static void ApplyPlayerList(bool minimal)
        {
            EnsurePlayerList();
            if (_playerList == null || _plImages.Count == 0)
            {
                return;
            }

            for (int i = 0; i < _plImages.Count; i++)
            {
                var img = _plImages[i];
                if (img == null)
                {
                    continue;
                }

                Color origin;
                if (!_plOrigin.TryGetValue(img, out origin))
                {
                    origin = img.color;
                    _plOrigin[img] = origin;
                    _plKind[img] = ClassifyPlayerListNode(img);
                }

                int kind;
                if (!_plKind.TryGetValue(img, out kind))
                {
                    kind = PlKindKeep;
                }

                Color want = ThemeUi.Styled ? PlayerListStyledColor(kind, origin) : origin;

                // 名条与分隔线的贴图跟着主题走（分级圆角），图标、头像、滑条的原版美术一律不碰。
                ApplyPlayerListShape(img, kind);

                if (!ThemeUi.Styled)
                {
                    // 切回 Vanilla：先把名条的过渡通道收口到静息色再摘表，否则它会继续给已还原的原色写目标色。
                    ReleaseSlotState(img);
                }

                // 悬停行由 TickPlayerListHover 独占，稳态写色不插手。
                if (ReferenceEquals(img, _plHoverSlot))
                {
                    continue;
                }

                // 过渡通道在跑的时候逐帧插值，这里一写就会把动画掐断。
                StateTransition slot;
                if (_plSlotStates.TryGetValue(img, out slot) && slot != null && slot.Busy)
                {
                    continue;
                }

                if (img.color != want)
                {
                    img.color = want;
                }
            }

            string theme = ThemeUi.CurrentName;
            if (_plAppliedTheme != theme)
            {
                _plAppliedTheme = theme;
                if (minimal)
                {
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] ESC 船员列表已按 Minimal 统一（底板/名条/图标/滑条），节点 "
                        + _plImages.Count + " 个");
                }
                else if (ThemeUi.Vanilla)
                {
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] ESC 船员列表已按 Vanilla 还原原色，节点 " + _plImages.Count + " 个");
                }
                else
                {
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] ESC 船员列表已按 Classic 暗色化（近黑褐底板/名条/滑条），节点 "
                        + _plImages.Count + " 个");
                }
            }
        }

        /// <summary>
        /// 列表子图的贴图与圆角：名条走 Sm 一档（行高小，再大就成了胶囊），分隔线走 Xs 一档，
        /// 其余节点贴图一律不动。底板（PlKindPanel）由 ApplyPlayerListFrame 统一处理，
        /// 因为它的贴图还要看「隐藏黑丝线」的配置开关。Vanilla 逐项还原 sprite/type。
        /// </summary>
        private static void ApplyPlayerListShape(Image img, int kind)
        {
            if (kind == PlKindPanel)
            {
                return;
            }

            Sprite sprite;
            if (!_plSprite.TryGetValue(img, out sprite))
            {
                return;
            }

            Image.Type type;
            if (!_plType.TryGetValue(img, out type))
            {
                type = Image.Type.Simple;
            }

            bool shaped = ThemeUi.Styled && (kind == PlKindSlotName || kind == PlKindDivider);
            if (!shaped)
            {
                if (img.sprite != sprite)
                {
                    img.sprite = sprite;
                }

                if (img.type != type)
                {
                    img.type = type;
                }

                return;
            }

            ThemeUi.ApplyRounded(img, kind == PlKindSlotName ? RoundRadius.Sm : RoundRadius.Xs);
        }

        /// <summary>
        /// 名条悬停：每帧只判定指针落在哪一行，换行时给新旧两行各推一次目标色，中间交给
        /// UiMotion 的状态过渡器插值。只写名条底板的颜色，不动 active、层级、热区、文字与 interactable，
        /// 所以原版行的结构与点击行为完全不变。
        /// </summary>
        private static void TickPlayerListHover()
        {
            if (!ThemeUi.Styled || _playerList == null || !_playerList.gameObject.activeInHierarchy)
            {
                SetHoverSlot(null);
                return;
            }

            Vector2 pos;
            if (!TryMouseScreen(out pos))
            {
                SetHoverSlot(null);
                return;
            }

            Image hit = null;
            for (int i = 0; i < _plImages.Count; i++)
            {
                var img = _plImages[i];
                if (img == null || !img.isActiveAndEnabled)
                {
                    continue;
                }

                int kind;
                if (!_plKind.TryGetValue(img, out kind) || kind != PlKindSlotName)
                {
                    continue;
                }

                var rt = img.rectTransform;
                if (rt == null)
                {
                    continue;
                }

                if (RectTransformUtility.RectangleContainsScreenPoint(rt, pos, UiCameraOf(rt)))
                {
                    hit = img;
                    break;
                }
            }

            SetHoverSlot(hit);
        }

        /// <summary>取这个 RectTransform 所在 Canvas 的相机：Overlay 画布没有相机，传 null 才是正确解法。</summary>
        private static Camera UiCameraOf(RectTransform rt)
        {
            var canvas = rt.GetComponentInParent<Canvas>();
            if (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                return null;
            }

            return canvas.worldCamera;
        }

        private static void SetHoverSlot(Image next)
        {
            if (ReferenceEquals(next, _plHoverSlot))
            {
                return;
            }

            PushSlotColor(_plHoverSlot, false);
            _plHoverSlot = next;
            PushSlotColor(_plHoverSlot, true);
        }

        private static void PushSlotColor(Image img, bool hover)
        {
            if (img == null)
            {
                return;
            }

            Color origin;
            if (!_plOrigin.TryGetValue(img, out origin))
            {
                return;
            }

            Color baseColor = PlayerListStyledColor(PlKindSlotName, origin);
            Color want = baseColor;
            if (hover)
            {
                // 悬停只抬透明度、不动色相：幅度取 StateLayerHover 的 alpha。
                // Minimal 下该值是 0，于是 Minimal 天然没有悬停提亮，符合「纯黑无框裸橙字」的克制。
                want = ThemeUi.WithAlpha(baseColor, baseColor.a + ThemeUi.Tokens.StateLayerHover.a);
            }

            StateTransition st;
            if (!_plSlotStates.TryGetValue(img, out st) || st == null)
            {
                st = UiMotion.Attach(img);
                _plSlotStates[img] = st;
            }

            st.SetColor(want, UiMotion.HoverDuration, MotionCurve.Standard);
        }

        private static void ReleaseSlotState(Image img)
        {
            if (img == null)
            {
                return;
            }

            StateTransition st;
            if (!_plSlotStates.TryGetValue(img, out st))
            {
                return;
            }

            if (st != null)
            {
                st.Finish();
            }

            _plSlotStates.Remove(img);
        }

        /// <summary>收口全部名条过渡通道再丢引用：先把终点改回静息色，避免把悬停色留在还原后的原版行上。</summary>
        private static void FinishSlotStates()
        {
            foreach (var kv in _plSlotStates)
            {
                var img = kv.Key;
                var st = kv.Value;
                if (img == null || st == null)
                {
                    continue;
                }

                Color origin;
                if (_plOrigin.TryGetValue(img, out origin))
                {
                    st.SetColor(PlayerListStyledColor(PlKindSlotName, origin));
                }

                st.Finish();
            }

            _plSlotStates.Clear();
            _plHoverSlot = null;
        }

        /// <summary>
        /// 主按钮底块的悬停过渡器：第一次用到时挂到那张底图上，之后复用。
        /// 底图被换成圆角九宫格时 Graphic 本身没变，所以通道能一直续着用。
        /// </summary>
        private static StateTransition BtnState(Button b, Image bg)
        {
            if (b == null || bg == null)
            {
                return null;
            }

            StateTransition st;
            if (_btnStates.TryGetValue(b, out st) && st != null)
            {
                return st;
            }

            st = UiMotion.Attach(bg);
            if (st == null)
            {
                return null;
            }

            _btnStates[b] = st;
            return st;
        }

        /// <summary>单个按钮的底块过渡收口并摘表：Vanilla 写回原版色之前必须先走这里。</summary>
        private static void ReleaseBtnState(Button b)
        {
            if (b == null)
            {
                return;
            }

            StateTransition st;
            if (!_btnStates.TryGetValue(b, out st))
            {
                return;
            }

            if (st != null)
            {
                st.Finish();
            }

            _btnStates.Remove(b);
        }

        /// <summary>整表收口：ESC 关闭 / 换根节点时把所有底块通道推到终点再丢引用。</summary>
        private static void FinishBtnStates()
        {
            foreach (var kv in _btnStates)
            {
                // 按钮被原版销毁时不能再调 Finish：通道里存的是那张已销毁的底图。
                if (kv.Key == null || kv.Value == null)
                {
                    continue;
                }

                kv.Value.Finish();
            }

            _btnStates.Clear();
        }

        /// <summary>
        /// 视觉上抹掉船员列表外圈那条黑丝线：PlayerList/Image 用的 DialogueBoxSimple 是一张带细边框的
        /// 九宫格贴图，这里只把它换成 sprite=null（Image 会退化成纯色矩形，颜色仍由 ApplyPlayerList 写），
        /// 描边随之消失。RectTransform、层级、raycastTarget、子节点、尺寸与所有限制一个都不动，
        /// 所以区域与交互完全保持原版，只是眼睛看不见那圈线。
        /// </summary>
        private static void ApplyPlayerListFrame(bool minimal)
        {
            if (_root == null)
            {
                return;
            }

            var t = _root.Find("PlayerList/Image");
            if (t == null)
            {
                return;
            }

            var img = t.GetComponent<Image>();
            if (img == null)
            {
                return;
            }

            if (!_plPanelSpriteCaptured)
            {
                _plPanelSprite = img.sprite;
                _plPanelType = img.type;
                _plPanelSpriteCaptured = true;
            }

            // Classic / Minimal 都接管了底板配色，原来那圈黑色描边线在三套里都不合群，统一抹掉。
            bool hide = ThemeUi.Styled
                && LethalMenuUIPlugin.CfgEscHideFrame != null
                && LethalMenuUIPlugin.CfgEscHideFrame.Value;

            if (hide)
            {
                // 底框本身也走主题圆角：和面板、卡片同一档 Lg，视觉上是一张圆角大卡，
                // 而不是贴一块带黑丝线的方图。
                ThemeUi.ApplyRounded(img, RoundRadius.Lg);
            }
            else
            {
                if (img.sprite != _plPanelSprite)
                {
                    img.sprite = _plPanelSprite;
                }

                if (img.type != _plPanelType)
                {
                    img.type = _plPanelType;
                }
            }

            if (_plPanelSpriteHidden != hide)
            {
                _plPanelSpriteHidden = hide;
                LethalMenuUIPlugin.L.LogInfo(hide
                    ? "[LethalMenuUI] ESC 船员列表黑边框丝线已在视觉上隐藏（只换贴图，区域/交互不变）"
                    : "[LethalMenuUI] ESC 船员列表黑边框丝线已恢复原版贴图");
            }
        }

        private static Color PlayerListStyledColor(int kind, Color origin)
        {
            // 两套主题都从 ThemeUi 的列表令牌取色（Classic 暖黑半透 / Minimal 纯黑半透），
            // 底板、名条、滑条轨道只有明度差，色相统一；图标统一用主题橙。
            switch (kind)
            {
                case PlKindPanel:
                    return ThemeUi.Tokens.ListPanel;
                case PlKindSlotName:
                    return ThemeUi.Tokens.ListSlot;
                case PlKindAccentIcon:
                    // 保留 sprite 的乘色关系：只换成主题橙，压成黑色会让图标直接看不见。
                    return ThemeUi.Accent;
                case PlKindSliderTrack:
                    return ThemeUi.Tokens.ListTrack;
                case PlKindDivider:
                    // 行分隔用分隔令牌（Classic 暖白低 alpha、Minimal 橙低 alpha），比原版一根灰线更克制。
                    return ThemeUi.Tokens.DividerLine;
                default:
                    return origin;
            }
        }

        /// <summary>
        /// Minimal 的选中横线：按钮的子物体、raycastTarget=false，只挂在文字下沿，
        /// 不改按钮 rect 与锚点，所以位置、热区、点击功能与原版完全一致。
        /// </summary>
        private static Image EnsureUnderline(Button b)
        {
            Image existing;
            if (_underlines.TryGetValue(b, out existing) && existing != null)
            {
                return existing;
            }

            var go = new GameObject("LethalMenuUI.EscUnderline", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(b.transform, false);
            rt.SetAsLastSibling();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.localScale = Vector3.one;
            rt.sizeDelta = new Vector2(UnderlineWidth, ThemeUi.MenuUnderlineHeight);
            rt.anchoredPosition = new Vector2(0f, UnderlineOffset);

            var image = go.GetComponent<Image>();
            image.sprite = null;
            image.type = Image.Type.Simple;
            image.raycastTarget = false;
            image.color = ThemeUi.Accent;

            _underlines[b] = image;
            return image;
        }

        private static void RefreshUnderline(Button b, TextMeshProUGUI label)
        {
            RefreshUnderline(b, label, IsSelected(b));
        }

        /// <summary>
        /// Minimal 下唯一选中项判定：优先取鼠标指针所在按钮，其次取 EventSystem 当前选中，
        /// 最后兜底原版 SelectionHighlight 已点亮的那一个，保证任何时刻下划线只有一个。
        /// </summary>
        private static Button PickUnderlineTarget()
        {
            if (_mainButtons == null || _mainButtons.Count == 0)
            {
                return null;
            }

            var pointer = PointerButton();
            if (pointer != null)
            {
                return pointer;
            }

            var es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null)
            {
                var cur = es.currentSelectedGameObject;
                for (int i = 0; i < _mainButtons.Count; i++)
                {
                    var b = _mainButtons[i];
                    if (b == null)
                    {
                        continue;
                    }

                    if (cur == b.gameObject || cur.transform.IsChildOf(b.transform))
                    {
                        return b;
                    }
                }
            }

            for (int i = 0; i < _mainButtons.Count; i++)
            {
                var b = _mainButtons[i];
                if (b == null)
                {
                    continue;
                }

                var snap = SnapOf(b);
                if (snap != null && snap.Highlight != null && snap.Highlight.enabled
                    && snap.Highlight.gameObject.activeInHierarchy)
                {
                    return b;
                }
            }

            return null;
        }

        /// <summary>鼠标指针命中的 ESC 主按钮；不可命中时返回 null（键盘操作走 EventSystem）。</summary>
        private static Button PointerButton()
        {
            Camera cam = null;
            var canvas = _root.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                cam = canvas.worldCamera;
            }

            Vector2 mp;
            if (!TryMouseScreen(out mp))
            {
                return null;
            }

            for (int i = 0; i < _mainButtons.Count; i++)
            {
                var b = _mainButtons[i];
                if (b == null || !b.isActiveAndEnabled)
                {
                    continue;
                }

                var rt = b.transform as RectTransform;
                if (rt == null)
                {
                    continue;
                }

                if (RectTransformUtility.RectangleContainsScreenPoint(rt, mp, cam))
                {
                    return b;
                }
            }

            return null;
        }

        /// <summary>
        /// 用 Input System 的 Mouse.current 取指针位置（反射调用，避免硬依赖版本差异）。
        /// 严禁使用 UnityEngine.Input：本工程 Player Settings 已切到 Input System，
        /// 读旧版 Input 会在 Canvas 渲染回调里抛 InvalidOperationException 并导致 UI 不绘制。
        /// </summary>
        // 反射缓存：之前每次 PointerButton 都要 Type.GetType + 四次反射查找 + ReadValue 调用，
        // 而 Classic 下 Dress 每 0.1 秒就会取一次指针位置。属性/方法只解析一次，之后只剩 GetValue/Invoke。
        private static bool _mouseReflectResolved;
        private static System.Reflection.PropertyInfo _mouseCurrentProp;
        private static System.Reflection.PropertyInfo _mousePositionProp;
        private static System.Reflection.MethodInfo _mouseReadValue;
        private static Type _mouseReadCtrlType;

        private static bool TryMouseScreen(out Vector2 pos)
        {
            pos = Vector2.zero;
            try
            {
                if (!_mouseReflectResolved)
                {
                    _mouseReflectResolved = true;
                    var t = Type.GetType("UnityEngine.InputSystem.Mouse, Unity.InputSystem");
                    if (t != null)
                    {
                        _mouseCurrentProp = t.GetProperty("current", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                        _mousePositionProp = t.GetProperty("position", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                    }
                }

                if (_mouseCurrentProp == null || _mousePositionProp == null)
                {
                    return false;
                }

                var cur = _mouseCurrentProp.GetValue(null, null);
                if (cur == null)
                {
                    return false;
                }

                var ctrl = _mousePositionProp.GetValue(cur, null);
                if (ctrl == null)
                {
                    return false;
                }

                if (_mouseReadValue == null || _mouseReadCtrlType != ctrl.GetType())
                {
                    _mouseReadCtrlType = ctrl.GetType();
                    _mouseReadValue = _mouseReadCtrlType.GetMethod("ReadValue", Type.EmptyTypes);
                }

                if (_mouseReadValue == null)
                {
                    return false;
                }

                var v = _mouseReadValue.Invoke(ctrl, null);
                if (v is Vector2)
                {
                    pos = (Vector2)v;
                    return true;
                }
            }
            catch (Exception)
            {
            }

            return false;
        }

        private static void RefreshUnderline(Button b, TextMeshProUGUI label, bool selected)
        {
            // 横条只属于 ESC 主面板那一排按钮：确认弹窗、设置页、船员列表里的按钮没有横排语义，
            // 早先它们也被顺手挂上了 LethalMenuUI.EscUnderline，位置按各自标签算出来是歪的（比如取消按钮下方多一条斜线）。
            if (_mainButtons.Count == 0 || !_mainButtons.Contains(b))
            {
                Image stale;
                if (_underlines.TryGetValue(b, out stale) && stale != null && stale.gameObject.activeSelf)
                {
                    stale.gameObject.SetActive(false);
                }

                return;
            }

            var line = EnsureUnderline(b);
            if (line == null)
            {
                return;
            }

            if (line.gameObject.activeSelf != selected)
            {
                line.gameObject.SetActive(selected);
            }

            if (!selected)
            {
                return;
            }

            if (line.color != ThemeUi.Accent)
            {
                line.color = ThemeUi.Accent;
            }

            // 横条宽度固定 72（= Space8+Space8+Space3）：实测这条横条会被标签的放大倍率一遍遍放大，
            // 按按钮宽或文字测量值去推都会偏长一大截（实测 72 落到屏幕上约 240 像素，
            // 正好包住 15 号字的 "Resume"，再宽就像给整条热区画了边框）。
            float w = UnderlineWidth;

            // 横排下字框就等于按钮宽、文字居中，所以横条固定取按钮中心即可，
            // 不再跟着 textBounds 飘（那个值在自适应字号下会滞后一帧）。
            float x = 0f;
            float y = -(ThemeUi.MenuUnderlineHeight + 2f);
            if (label != null)
            {
                var lrt = label.rectTransform;
                var world = lrt.TransformPoint(new Vector3(0f, 0f, 0f));
                var local = b.transform.InverseTransformPoint(world);
                x = local.x;
                y = local.y + lrt.rect.yMin - 1f;
            }

            var rt = line.rectTransform;
            var wantSize = new Vector2(w, ThemeUi.MenuUnderlineHeight);
            var wantPos = new Vector2(x, y);

            Vector2 cachedSize;
            if (!_lineSize.TryGetValue(line, out cachedSize) || cachedSize != wantSize)
            {
                rt.sizeDelta = wantSize;
                _lineSize[line] = wantSize;
            }

            Vector2 cachedPos;
            if (!_linePos.TryGetValue(line, out cachedPos) || cachedPos != wantPos)
            {
                rt.anchoredPosition = wantPos;
                _linePos[line] = wantPos;
            }
        }

        /// <summary>选中判定：优先读原版 SelectionHighlight 的 enabled（原版暂停菜单就是靠它切选中态）。</summary>
        private static bool IsSelected(Button b)
        {
            var snap = SnapOf(b);
            if (snap != null && snap.Highlight != null)
            {
                return snap.Highlight.enabled && snap.Highlight.gameObject.activeInHierarchy;
            }

            var es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null)
            {
                return false;
            }

            var cur = es.currentSelectedGameObject;
            return cur == b.gameObject || cur.transform.IsChildOf(b.transform);
        }

        /// <summary>去掉原版按钮文本前的 "&gt; " 空心箭头（Minimal 与主菜单一致，只留裸字）。</summary>
        private static string StripArrow(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            var t = text.TrimStart();
            if (t.Length > 0 && t[0] == '>')
            {
                t = t.Substring(1).TrimStart();
            }

            return t;
        }

        /// <summary>
        /// 主菜单文本导出：把主菜单里所有 TMP 文本连同各级父节点的 Image/Outline 一起落盘，
        /// 用来定位「错误 / 无法载入大厅 / 你是否处于离线状态」这类弹窗到底挂在哪个节点上。
        /// </summary>
        internal static string DumpMain(string dir)
        {
            var sb = new StringBuilder();
            sb.AppendLine("LethalMenuUI 主菜单文本导出 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            var all = Resources.FindObjectsOfTypeAll<TextMeshProUGUI>();
            int n = 0;
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null || t.gameObject == null || !t.gameObject.scene.IsValid())
                {
                    continue;
                }

                var txt = t.text;
                if (string.IsNullOrEmpty(txt) || txt.Trim().Length == 0)
                {
                    continue;
                }

                n++;
                sb.AppendLine("[" + n + "] path=" + PathOf(t.transform)
                    + " active=" + t.gameObject.activeInHierarchy
                    + " color=" + ColorOf(t.color)
                    + " fs=" + t.fontSize.ToString("F1")
                    + " text=" + txt.Replace("\r", " ").Replace("\n", "\\n"));

                var p = t.transform;
                for (int d = 0; d < 6 && p != null; d++)
                {
                    var img = p.GetComponent<Image>();
                    if (img != null)
                    {
                        var rt = p as RectTransform;
                        sb.AppendLine("    img@" + p.name + " color=" + ColorOf(img.color)
                            + " enabled=" + img.enabled
                            + " sprite=" + (img.sprite != null ? img.sprite.name : "-")
                            + " size=" + (rt != null ? rt.sizeDelta.ToString() : "-"));
                    }

                    var ol = p.GetComponent<Outline>();
                    if (ol != null)
                    {
                        sb.AppendLine("    outline@" + p.name + " color=" + ColorOf(ol.effectColor)
                            + " enabled=" + ol.enabled + " dist=" + ol.effectDistance.ToString());
                    }

                    p = p.parent;
                }
            }

            sb.AppendLine("共 " + n + " 个文本节点");
            try
            {
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "mainmenu.txt");
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
                return path;
            }
            catch (Exception ex)
            {
                return "dumpmain 失败: " + ex.Message;
            }
        }

        internal static string PathOf(Transform t)
        {
            if (t == null)
            {
                return "<null>";
            }

            var sb = new StringBuilder(t.name);
            var p = t.parent;
            while (p != null)
            {
                sb.Insert(0, p.name + "/");
                p = p.parent;
            }

            return sb.ToString();
        }

        /// <summary>
        /// 结构导出：把 ESC 菜单整棵树 + QuickMenuManager 字段引用 + 当前选中项写到文件。
        /// 只在命令通道触发时执行一次，不进热路径。
        /// </summary>
        internal static string Dump(string dir)
        {
            var sb = new StringBuilder();
            sb.AppendLine("### ESC 菜单结构 时间=" + DateTime.Now.ToString("HH:mm:ss")
                          + " 屏幕=" + Screen.width + "x" + Screen.height);

            var qm = QuickMenuType();
            sb.AppendLine("QuickMenuManager 类型: " + (qm == null ? "<未找到>" : qm.FullName));

            object instance = null;
            if (qm != null)
            {
                try
                {
                    instance = UnityEngine.Object.FindObjectOfType(qm);
                }
                catch (Exception e)
                {
                    sb.AppendLine("查找实例失败: " + e.Message);
                }
            }

            if (instance != null)
            {
                var comp = instance as Component;
                sb.AppendLine("QuickMenuManager 实例路径: " + (comp != null ? PathOf(comp.transform) : "<无 Transform>")
                              + " active=" + (comp != null && comp.gameObject.activeInHierarchy));
                sb.AppendLine();
                sb.AppendLine("### QuickMenuManager 字段引用");
                DumpFields(instance, sb);
                sb.AppendLine();
            }

            var es = EventSystem.current;
            var sel = es != null ? es.currentSelectedGameObject : null;
            sb.AppendLine("EventSystem 当前选中: " + (sel == null ? "<null>" : PathOf(sel.transform)));
            sb.AppendLine();

            sb.AppendLine("### 场景内全部 Canvas（含未激活）");
            Canvas[] canvases;
            try
            {
                canvases = UnityEngine.Object.FindObjectsOfType<Canvas>(true);
            }
            catch (Exception)
            {
                canvases = new Canvas[0];
            }

            for (int i = 0; i < canvases.Length; i++)
            {
                var c = canvases[i];
                if (c == null)
                {
                    continue;
                }

                sb.AppendLine("  - " + c.name + " order=" + c.sortingOrder
                              + " active=" + c.gameObject.activeInHierarchy
                              + " path=" + PathOf(c.transform));
            }

            sb.AppendLine();

            var root = Resolve();
            if (root != null)
            {
                sb.AppendLine("### ESC 菜单树（根 = " + PathOf(root) + "）");
                int budget = MaxDumpNodes;
                Walk(root, 0, sb, ref budget);
                if (budget <= 0)
                {
                    sb.AppendLine("... 节点数超上限，已截断");
                }
            }
            else
            {
                sb.AppendLine("### ESC 菜单树：未定位到根节点");
                if (instance != null)
                {
                    var comp = instance as Component;
                    if (comp != null)
                    {
                        int budget = MaxDumpNodes;
                        Walk(comp.transform, 0, sb, ref budget);
                    }
                }
            }

            string path = Path.Combine(dir ?? ".", "escmenu.txt");
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] ESC 菜单 dump 已写入: " + path + "（" + sb.Length + " 字符）");
            return path;
        }

        /// <summary>
        /// 命令行验证用：把决定 ESC 排版的几块矩形（根、PlayerList、卡片底板、每个主面板按钮）
        /// 的世界坐标与本地尺寸倒出来，用来判断「到底哪个元素压住了哪个」。
        /// 世界坐标是 Unity 口径（y 从屏幕底部往上），换算屏幕像素 y = 屏幕高 - 世界 y。
        /// </summary>
        internal static string Geo(string dir)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("### ESC 几何 时间=" + DateTime.Now.ToString("HH:mm:ss")
                              + " 屏幕=" + Screen.width + "x" + Screen.height);

                var root = Resolve();
                if (root == null)
                {
                    return "escgeo 失败: 未找到 ESC 根";
                }

                GeoLine(sb, "ROOT", root as RectTransform);

                var canvas = root.GetComponentInParent<Canvas>();
                sb.AppendLine("CANVAS scaleFactor=" + (canvas != null ? canvas.scaleFactor.ToString("F3") : "<null>")
                              + " 参考分辨率=" + (canvas != null ? canvas.referencePixelsPerUnit.ToString("F2") : "-"));
                var rootRt = root as RectTransform;
                if (rootRt != null)
                {
                    sb.AppendLine("ROOT_RECT=" + rootRt.rect.ToString() + " lossyScale=" + root.lossyScale.ToString());
                }

                for (int i = 0; i < root.childCount; i++)
                {
                    var child = root.GetChild(i);
                    if (child == null)
                    {
                        continue;
                    }

                    sb.AppendLine("CHILD[" + i + "] " + child.name + " active=" + child.gameObject.activeSelf);
                }

                GeoLine(sb, "PLAYERLIST", root.Find("PlayerList") as RectTransform);
                GeoLine(sb, "PLAYERLIST_IMAGE", root.Find("PlayerList/Image") as RectTransform);
                GeoLine(sb, "PLAYERLIST_VIEWPORT", root.Find("PlayerList/Image/Viewport") as RectTransform);
                GeoLine(sb, "MAINBUTTONS", root.Find("MainButtons") as RectTransform);
                GeoTree(sb, root.Find("PlayerList"), 0, 3);

                var btns = new List<Button>();
                for (int i = 0; i < _mainRowOrder.Count; i++)
                {
                    if (_mainRowOrder[i] != null)
                    {
                        btns.Add(_mainRowOrder[i]);
                    }
                }

                btns.Sort(delegate (Button a, Button b) { return WorldY(b).CompareTo(WorldY(a)); });

                for (int i = 0; i < btns.Count; i++)
                {
                    var b = btns[i];
                    var label = b.GetComponentInChildren<TextMeshProUGUI>(true);
                    GeoLine(sb, "BTN[" + i + "] '" + (label != null ? label.text : "?") + "'",
                            b.transform as RectTransform);
                }

                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string path = Path.Combine(dir ?? ".", "escgeo.txt");
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                return path;
            }
            catch (Exception e)
            {
                return "escgeo 失败: " + e.Message;
            }
        }

        private static void GeoLine(StringBuilder sb, string tag, RectTransform rt)
        {
            if (rt == null)
            {
                sb.AppendLine(tag + " = <null>");
                return;
            }

            // 世界坐标在不同 Canvas 下量纲不一，统一换算到 ESC 根（QuickMenu）的本地空间再比较。
            Vector3 lo;
            Vector3 hi;
            if (!RectInRoot(rt, out lo, out hi))
            {
                sb.AppendLine(tag + " path=" + PathOf(rt) + " <换算失败>");
                return;
            }

            sb.AppendLine(string.Format(
                "{0} path={1} root=({2:F1},{3:F1})-({4:F1},{5:F1}) size=({6:F1},{7:F1})"
                + " pivot=({8:F2},{9:F2}) anchor=({10:F2},{11:F2})-({12:F2},{13:F2}) pos=({14:F1},{15:F1}) parent={16}",
                tag, PathOf(rt),
                lo.x, lo.y, hi.x, hi.y,
                rt.sizeDelta.x, rt.sizeDelta.y,
                rt.pivot.x, rt.pivot.y,
                rt.anchorMin.x, rt.anchorMin.y, rt.anchorMax.x, rt.anchorMax.y,
                rt.anchoredPosition.x, rt.anchoredPosition.y,
                rt.parent != null ? rt.parent.name : "<null>"));
        }

        /// <summary>按层级输出了子树里每个节点的矩形，用来核对底板 / 视口 / 卡片之间到底有没有相交。</summary>
        private static void GeoTree(StringBuilder sb, Transform node, int depth, int maxDepth)
        {
            if (node == null || depth > maxDepth)
            {
                return;
            }

            GeoLine(sb, new string(' ', depth * 2) + "TREE[" + node.name + "]", node as RectTransform);
            if (depth == maxDepth)
            {
                return;
            }

            for (int i = 0; i < node.childCount; i++)
            {
                GeoTree(sb, node.GetChild(i), depth + 1, maxDepth);
            }
        }

        /// <summary>把一个 RectTransform 的世界四角换算到 ESC 根本地空间，跨父级也能直接比大小。</summary>
        private static bool RectInRoot(RectTransform rt, out Vector3 lo, out Vector3 hi)
        {
            lo = Vector3.zero;
            hi = Vector3.zero;

            var root = Resolve();
            if (rt == null || root == null)
            {
                return false;
            }

            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            var a = root.InverseTransformPoint(corners[0]);
            var b = root.InverseTransformPoint(corners[2]);
            lo = new Vector3(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), 0f);
            hi = new Vector3(Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y), 0f);
            return true;
        }

        private static void DumpFields(object obj, StringBuilder sb)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo[] fields;
            try
            {
                fields = obj.GetType().GetFields(flags);
            }
            catch (Exception)
            {
                return;
            }

            for (int i = 0; i < fields.Length; i++)
            {
                var f = fields[i];
                var ft = f.FieldType;
                bool simple = ft == typeof(bool) || ft == typeof(int) || ft == typeof(float) || ft == typeof(string);
                bool isRef = ft == typeof(GameObject) || ft == typeof(RectTransform) || ft == typeof(Transform)
                             || ft == typeof(Button) || ft == typeof(TextMeshProUGUI) || ft.IsArray;

                if (!simple && !isRef)
                {
                    continue;
                }

                object v;
                try
                {
                    v = f.GetValue(obj);
                }
                catch (Exception)
                {
                    continue;
                }

                if (v == null)
                {
                    sb.AppendLine("  " + f.Name + " = <null>");
                    continue;
                }

                if (v is Array arr)
                {
                    sb.AppendLine("  " + f.Name + " [数组 长度=" + arr.Length + "]");
                    int n = Mathf.Min(arr.Length, 24);
                    for (int k = 0; k < n; k++)
                    {
                        sb.AppendLine("    [" + k + "] " + Describe(arr.GetValue(k)));
                    }

                    continue;
                }

                sb.AppendLine("  " + f.Name + " = " + Describe(v));
            }
        }

        private static string Describe(object v)
        {
            if (v == null)
            {
                return "<null>";
            }

            Transform t = null;
            if (v is GameObject go)
            {
                t = go.transform;
            }
            else if (v is Component c)
            {
                t = c.transform;
            }

            if (t == null)
            {
                return v.ToString();
            }

            string compName = v is Component comp ? comp.GetType().Name : "GameObject";
            return compName + " '" + PathOf(t) + "' active=" + t.gameObject.activeInHierarchy;
        }

        private static void Walk(Transform t, int depth, StringBuilder sb, ref int budget)
        {
            if (t == null || budget <= 0)
            {
                return;
            }

            budget--;
            var rt = t as RectTransform;
            string extra = "";
            if (rt != null)
            {
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                Vector2 bl = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
                Vector2 tr = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
                extra = " screen=(" + bl.x.ToString("F0") + "," + bl.y.ToString("F0") + ")-(" + tr.x.ToString("F0") + ","
                        + tr.y.ToString("F0") + ") size=(" + rt.rect.width.ToString("F0") + "x" + rt.rect.height.ToString("F0")
                        + ") anchPos=(" + rt.anchoredPosition.x.ToString("F0") + "," + rt.anchoredPosition.y.ToString("F0") + ")";
            }

            string text = "";
            var tmp = t.GetComponent<TextMeshProUGUI>();
            if (tmp != null && !string.IsNullOrEmpty(tmp.text))
            {
                string raw = tmp.text.Replace("\n", " ").Replace("\r", " ");
                text = " |TMP: " + (raw.Length > 40 ? raw.Substring(0, 40) : raw) + " size=" + tmp.fontSize.ToString("F1")
                        + " color=" + ColorOf(tmp.color);
            }

            string comps = "";
            if (t.GetComponent<Button>() != null) comps += "[Button]";
            var img = t.GetComponent<Image>();
            if (img != null)
            {
                comps += "[Image color=" + ColorOf(img.color) + " enabled=" + img.enabled
                         + " raycast=" + img.raycastTarget
                         + " sprite=" + (img.sprite == null ? "null" : img.sprite.name) + "]";
            }

            var outline = t.GetComponent<Outline>();
            if (outline != null) comps += "[Outline " + ColorOf(outline.effectColor) + "]";
            var lg = t.GetComponent<LayoutGroup>();
            if (lg != null) comps += "[Layout:" + lg.GetType().Name + "]";
            var cv = t.GetComponent<Canvas>();
            if (cv != null) comps += "[Canvas order=" + cv.sortingOrder + "]";

            sb.AppendLine(new string(' ', depth * 2) + "- " + t.name + " active=" + t.gameObject.activeSelf
                          + comps + extra + text);

            for (int i = 0; i < t.childCount; i++)
            {
                Walk(t.GetChild(i), depth + 1, sb, ref budget);
            }
        }

        internal static string ColorOf(Color c)
        {
            return "(" + c.r.ToString("F2") + "," + c.g.ToString("F2") + "," + c.b.ToString("F2") + ","
                   + c.a.ToString("F2") + ")";
        }
    }
}