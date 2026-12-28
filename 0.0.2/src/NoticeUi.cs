using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalMenuUI
{
    /// <summary>
    /// 主菜单的提示/错误弹窗（原版 MenuNotification，即截图里「错误，无法载入大厅 / 你是否处于离线状态？」
    /// 这一块）的主题适配。
    ///
    /// 结构与实测颜色（Canvas/MenuContainer/MenuNotification）：
    ///   MenuNotification  Image sprite=DialogueBox1Frame 1  color=(0.45,0.23,0.00,1.00)  ← 描边框
    ///   Panel             Image sprite=-                   color=(0.34,0.00,0.00,0.92)  ← 深红底块
    ///   Panel/NotificationText      TMP color=(1.00,0.54,0.00) fontSize=21            ← 橙字正文
    ///   Panel/ResponseButton        Image 透明热区 + TMP「[ 返回 ]」白色
    ///
    /// 主题策略（0.0.2 起统一收敛到主题层令牌）：Classic = ThemeUi.Tokens.Surface 圆角底板（RoundRadius.Md 档）
    /// + StrokeWidthHairline 发丝线宽的暖色细边 + OnPrimaryContainer 橙字；Minimal = SurfaceDim 纯黑直角底板
    /// + 裸橙字、无边框；Vanilla = 按首次见到的原值逐项还原原版深红底 / 红框 / 橙字，并把状态过渡器整体摘下。
    /// 入场/退场只由 UiMotion 的状态过渡器驱动 Panel 的 localScale 与底色（EmphasizedDecelerate / EmphasizedAccelerate），
    /// 不改文字内容、不改任何 RectTransform、不增删层级，所以位置、热区、点击功能与显示/隐藏控制权都保持原版。
    /// </summary>
    internal static class NoticeUi
    {
        private const float ScanInterval = 0.5f;
        private const string RootPath = "Systems/UI/Canvas/MenuContainer/MenuNotification";

        private static float _nextScan;
        private static Transform _root;
        private static Image _frame;
        private static Color _frameColor;
        private static bool _frameEnabled;
        private static Image _outer;
        private static Color _outerColor;
        private static bool _outerEnabled;
        private static bool _outerKnown;
        private static Image _panel;
        private static Color _panelColor;
        private static bool _panelKnown;
        // 主题化面板快照：原版 sprite/type 与几何，以及本模组为圆角底板补挂的 Outline。
        private static Sprite _panelSprite;
        private static Image.Type _panelType;
        private static bool _panelLookKnown;
        private static Outline _panelOutline;
        // Panel 上原版自带的 Outline（如果有）：记录原参数，主题模式改成 1px 细边，Vanilla 时原样写回。
        private static bool _panelOutlineNative;
        private static bool _panelOutlineCaptured;
        private static Color _panelOutlineOrigColor;
        private static Vector2 _panelOutlineOrigDistance;
        private static bool _panelOutlineOrigUseAlpha;
        private static bool _panelOutlineOrigEnabled;
        private static Image _redFrame;
        private static Color _redColor;
        private static bool _redEnabled;
        private static bool _redKnown;
        private static TextMeshProUGUI _body;
        private static Color _bodyColor;
        private static Color _bodyFace = Color.white;
        private static Color _buttonFace = Color.white;
        private static bool _bodyKnown;
        private static TextMeshProUGUI _buttonLabel;
        private static Color _buttonLabelColor;
        private static bool _buttonLabelKnown;
        private static Image _buttonImage;
        private static Color _buttonImageColor;
        private static bool _buttonImageKnown;
        private static Image _selection;
        private static Color _selectionColor;
        private static bool _selectionKnown;
        private static Button _button;
        private static ColorBlock _buttonColors;
        private static bool _buttonColorsKnown;
        private static CanvasGroup _group;
        private static string _appliedTheme;

        // 命令行验证开关：主菜单逻辑会在显示的下一帧把非当前页的面板关回去，
        // 截图根本抢不到那一帧。置位后由 Tick 负责把弹窗按回显示状态，直到 hide。
        private static bool _forceShow;
        private static int _origSibling = -1;

        // 入场/退场动效（对齐 miuix-motion：对话框打出时 0.96 → 1 的轻微放大 + 淡入，收起时反向淡出）。
        // 只动 Panel 的 localScale 与底色，文字/按钮都是 Panel 的子物体跟着一起动，层级与热区不变。
        // 所有通道统一由 UiMotion 的状态过渡器推进（颜色 / 透明度 / 缩放），不再自挂补间。
        private static bool _activeKnown;
        private static bool _lastActive;
        private static Vector3 _panelBaseScale = Vector3.zero;
        private static Color _panelTint;
        private static StateTransition _panelState;

        /// <summary>
        /// 通知面板专用的排序值。主菜单按钮列自己挂了一份 Canvas 并按"全场最高 +10"抬，
        /// 上限 3000；通知一旦被它压住，渲染看不见、射线也先给按钮，表现就是
        /// "提示出来了但点不动，只能回车"。给通知一个更高的固定值，永远压在那份画布之上。
        /// </summary>
        private const int NoticeSortingOrder = 5000;

        private static Canvas _liftCanvas;
        private static bool _liftOverride;
        private static int _liftOrder;
        private static bool _liftOwnRaycaster;
        private static bool _liftApplied;

        internal static Transform Root { get { return _root; } }

        /// <summary>通知面板此刻是否真的显示着（决定要不要给它让出点击）。</summary>
        internal static bool Visible
        {
            get { return _root != null && _root.gameObject.activeInHierarchy; }
        }

        /// <summary>主题换了：清掉 0.5 秒扫描闸门，下一次 Tick 立刻重刷，别让界面先留旧配色。</summary>
        internal static void MarkThemeDirty()
        {
            _nextScan = 0f;
        }

        internal static void Tick()
        {
            // 开合检测放在扫描闸门之前：闸门是 0.5s 级的重刷节流，拿来驱动入场会让动画迟到半秒。
            TrackEnter();

            if (Time.unscaledTime < _nextScan)
            {
                return;
            }

            _nextScan = Time.unscaledTime + ScanInterval;

            if (_root == null)
            {
                _root = Resolve();
                if (_root == null)
                {
                    return;
                }

                Capture();
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 提示弹窗已定位: " + EscUi.PathOf(_root) + "，主题=" + ThemeUi.CurrentName);
            }

            if (!_root.gameObject.activeInHierarchy)
            {
                if (!_forceShow)
                {
                    // 面板关着就不动，等它下次出现再上色，避免常驻开销。
                    _appliedTheme = null;
                    RestoreClickable();
                    return;
                }

                // 验证模式：主菜单把面板关回去的下一帧重新按亮，保证截图能拍到。
                _root.gameObject.SetActive(true);
                if (_group != null)
                {
                    _group.alpha = 1f;
                    _group.blocksRaycasts = true;
                    _group.interactable = true;
                }

                // 主菜单此时整屏都是背景块，弹窗按原 sibling 顺序会被盖在下面。
                // 仅验证态把它顶到同级最上层，正常游戏路径不动层级。
                EnsureTopMost();
            }

            if (_forceShow)
            {
                EnsureTopMost();
            }

            // 先保证"点得到"，再谈配色：配色刷得再好看，按钮吃不到鼠标也是白搭。
            EnsureClickable();

            Apply();
        }

        /// <summary>
        /// 让通知面板真正可点：给它一份比主菜单按钮列更高的独立排序，
        /// 并把原版的 [ 返回 ] 按钮重新点亮（interactable / raycastTarget）。
        /// 只动排序与可交互状态，不改尺寸、不改文字、不改点击回调。
        /// </summary>
        private static void EnsureClickable()
        {
            if (!Visible)
            {
                return;
            }

            if (_button != null)
            {
                if (!_button.interactable)
                {
                    _button.interactable = true;
                }
            }

            if (_buttonImage != null && !_buttonImage.raycastTarget)
            {
                _buttonImage.raycastTarget = true;
            }

            var cv = _root.GetComponent<Canvas>();
            if (cv == null)
            {
                cv = _root.gameObject.AddComponent<Canvas>();
                if (_root.GetComponent<GraphicRaycaster>() == null)
                {
                    _root.gameObject.AddComponent<GraphicRaycaster>();
                    _liftOwnRaycaster = true;
                }
            }
            else if (!_liftApplied)
            {
                _liftOverride = cv.overrideSorting;
                _liftOrder = cv.sortingOrder;
                if (_root.GetComponent<GraphicRaycaster>() == null)
                {
                    // 独立画布的图形由最近祖先生效，父级 Raycaster 查不到它们。
                    // 不补一个自己的，加画布反而会让整块通知彻底点不动。
                    _root.gameObject.AddComponent<GraphicRaycaster>();
                    _liftOwnRaycaster = true;
                }
            }

            _liftCanvas = cv;
            _liftApplied = true;

            if (!cv.overrideSorting)
            {
                cv.overrideSorting = true;
            }

            if (cv.sortingOrder != NoticeSortingOrder)
            {
                cv.sortingOrder = NoticeSortingOrder;
            }

            if (_root.parent != null && _root.GetSiblingIndex() != _root.parent.childCount - 1)
            {
                _root.SetAsLastSibling();
            }
        }

        /// <summary>通知收起后把排序与额外组件还回原样，别长期占着最高层。</summary>
        private static void RestoreClickable()
        {
            if (!_liftApplied || _liftCanvas == null)
            {
                return;
            }

            _liftCanvas.overrideSorting = _liftOverride;
            _liftCanvas.sortingOrder = _liftOrder;

            if (_liftOwnRaycaster && _root != null)
            {
                var gr = _root.GetComponent<GraphicRaycaster>();
                if (gr != null)
                {
                    UnityEngine.Object.Destroy(gr);
                }

                _liftOwnRaycaster = false;
            }

            _liftApplied = false;
            _liftCanvas = null;
        }

        /// <summary>仅命令验证态使用：把弹窗顶到同级最后，保证截图里能看到它。</summary>
        private static void EnsureTopMost()
        {
            if (_root == null || _root.parent == null)
            {
                return;
            }

            if (_origSibling < 0)
            {
                _origSibling = _root.GetSiblingIndex();
            }

            if (_root.GetSiblingIndex() != _root.parent.childCount - 1)
            {
                _root.SetAsLastSibling();
            }
        }

        /// <summary>读取 TMP 材质里的字形色（FaceColor），拿不到就返回兜底色。</summary>
        private static Color FaceOf(TMP_Text t, Color fallback)
        {
            if (t == null)
            {
                return fallback;
            }

            var m = t.fontMaterial;
            if (m != null && m.HasProperty(ShaderUtilities.ID_FaceColor))
            {
                return m.GetColor(ShaderUtilities.ID_FaceColor);
            }
            return fallback;
        }

        /// <summary>写 TMP 材质实例的字形色，值相同则跳过，避免每帧刷材质。</summary>
        private static void SetFace(TMP_Text t, Color c)
        {
            if (t == null)
            {
                return;
            }

            var m = t.fontMaterial;
            if (m == null || !m.HasProperty(ShaderUtilities.ID_FaceColor))
            {
                return;
            }

            if (m.GetColor(ShaderUtilities.ID_FaceColor) != c)
            {
                m.SetColor(ShaderUtilities.ID_FaceColor, c);
            }
        }

        private static Transform Resolve()
        {
            var go = GameObject.Find(RootPath);
            if (go != null)
            {
                return go.transform;
            }

            var canvases = Resources.FindObjectsOfTypeAll<Canvas>();
            for (int i = 0; i < canvases.Length; i++)
            {
                var c = canvases[i];
                if (c == null || c.gameObject == null || !c.gameObject.scene.IsValid())
                {
                    continue;
                }

                var t = c.transform.Find("MenuContainer/MenuNotification");
                if (t != null && t.gameObject.scene.IsValid())
                {
                    return t;
                }
            }

            return null;
        }

        private static void Capture()
        {
            _frame = _root.GetComponent<Image>();
            if (_frame != null)
            {
                _frameColor = _frame.color;
                _frameEnabled = _frame.enabled;
            }

            _group = _root.GetComponent<CanvasGroup>();
            _appliedTheme = null;
            _panelLookKnown = false;
            _panelOutline = null;
            _panelOutlineNative = false;
            _panelOutlineCaptured = false;
            _activeKnown = false;
            _lastActive = false;
            _panelState = null;
            _panelBaseScale = Vector3.zero;
            RefreshRefs();
        }

        /// <summary>
        /// 每 0.5s 轻量重抓引用：弹窗的 Panel/边框/按钮文字会随原版初始化时序变化，
        /// 只抓一次会漏掉后出现的节点（实测按钮文字与红框就从快照里漏了）。
        /// </summary>
        private static void RefreshRefs()
        {
            var outerT = _root.Find("Image");
            _outer = outerT != null ? outerT.GetComponent<Image>() : null;
            if (_outer != null && !_outerKnown)
            {
                _outerColor = _outer.color;
                _outerEnabled = _outer.enabled;
                _outerKnown = true;
            }

            var panelT = _root.Find("Panel");
            if (panelT != null)
            {
                var panelImage = panelT.GetComponent<Image>();
                if (panelImage != null && !ReferenceEquals(panelImage, _panel))
                {
                    // 原版重建了 Panel（实例换了）：旧过渡器挂在已销毁的图形上，先摘掉并重记原始缩放。
                    DetachPanelState();
                    _panelBaseScale = Vector3.zero;
                }

                _panel = panelImage;
                if (_panel != null && !_panelKnown)
                {
                    _panelColor = _panel.color;
                    _panelKnown = true;
                }

                var bodyT = panelT.Find("NotificationText");
                if (bodyT != null)
                {
                    _body = bodyT.GetComponent<TextMeshProUGUI>();
                    if (_body != null && !_bodyKnown)
                    {
                        _bodyColor = _body.color;
                        _bodyFace = FaceOf(_body, Color.white);
                        _bodyKnown = true;
                    }
                }

                // 深红描边框：Panel 下未命名的 Image（sprite=DialogueBox1Frame 5，color≈(0.67,0,0,1)）。
                var redT = panelT.Find("Image");
                _redFrame = redT != null ? redT.GetComponent<Image>() : null;
                if (_redFrame != null && !_redKnown)
                {
                    _redColor = _redFrame.color;
                    _redEnabled = _redFrame.enabled;
                    _redKnown = true;
                }

                var btnT = panelT.Find("ResponseButton");
                if (btnT != null)
                {
                    _buttonLabel = btnT.GetComponentInChildren<TextMeshProUGUI>(true);
                    if (_buttonLabel != null && !_buttonLabelKnown)
                    {
                        _buttonLabelColor = _buttonLabel.color;
                        _buttonFace = FaceOf(_buttonLabel, Color.white);
                        _buttonLabelKnown = true;
                    }

                    // 按钮自身底图（原版即透明热区）与选中橙条：只缓存原值，
                    // Apply 时还原，避免被其它逻辑改写后回不来。
                    _buttonImage = btnT.GetComponent<Image>();
                    if (_buttonImage != null && !_buttonImageKnown)
                    {
                        _buttonImageColor = _buttonImage.color;
                        _buttonImageKnown = true;
                    }

                    var selT = btnT.Find("SelectionHighlight");
                    _selection = selT != null ? selT.GetComponent<Image>() : null;
                    if (_selection != null && !_selectionKnown)
                    {
                        _selectionColor = _selection.color;
                        _selectionKnown = true;
                    }

                    _button = btnT.GetComponent<Button>();
                    if (_button != null && !_buttonColorsKnown)
                    {
                        _buttonColors = _button.colors;
                        _buttonColorsKnown = true;
                    }
                }
            }
        }

        /// <summary>
        /// 每帧盯着弹窗开关状态：一旦从关变开就重新走一遍入场，从开变关就把过渡推到出场态。
        /// 原版弹窗自己会 SetActive，这里只旁听，不去抢它的开关控制权，也不延迟它的关闭。
        /// </summary>
        private static void TrackEnter()
        {
            if (_root == null)
            {
                return;
            }

            bool active = _root.gameObject.activeSelf;
            if (_activeKnown && active == _lastActive)
            {
                return;
            }

            _activeKnown = true;
            _lastActive = active;

            if (active)
            {
                PlayEnter();
            }
            else
            {
                PlayExit();
            }
        }

        /// <summary>主题底板目标色：Classic 取暖炭黑表面，Minimal 取纯黑表面，全部来自主题令牌。</summary>
        private static Color PanelTint()
        {
            var t = ThemeUi.Tokens;
            return ThemeUi.Minimal ? t.SurfaceDim : t.Surface;
        }

        /// <summary>取（或首次挂上）Panel 的状态过渡器：底色 / 透明度 / 缩放三路通道都由它统一推进。</summary>
        private static StateTransition PanelState()
        {
            if (_panel == null)
            {
                return null;
            }

            if (_panelState == null)
            {
                _panelState = UiMotion.Attach(_panel);
                if (_panelState == null)
                {
                    return null;
                }

                if (_panelBaseScale == Vector3.zero)
                {
                    // 原始缩放只记一次；原版要是哪天改了尺寸，也不至于叠乘出怪比例。
                    _panelBaseScale = _panel.rectTransform.localScale;
                }
            }

            return _panelState;
        }

        /// <summary>
        /// 摘下状态过渡器：切回原版外观前必须先松手，否则通道会在下一帧把主题色写回来。
        /// Finish 让各通道落在终值并自行从 UiMotion 注销，随后由调用方逐项写回原值。
        /// </summary>
        private static void DetachPanelState()
        {
            if (_panelState == null)
            {
                return;
            }

            _panelState.Finish();
            _panelState = null;
        }

        /// <summary>
        /// 入场：先把底板瞬间落到「出场态」（透明 + 略小），再用 EmphasizedDecelerate 推到终态。
        /// 形体与深浅同一条减速曲线到位，就是 miuix 对话框打出的观感。
        /// </summary>
        private static void PlayEnter()
        {
            if (!ThemeUi.Styled)
            {
                // 原版外观不给弹窗加戏，直接落位。
                DetachPanelState();
                return;
            }

            var st = PanelState();
            if (st == null)
            {
                return;
            }

            RefreshRefs();

            Color tint = PanelTint();
            _panelTint = tint;

            Vector3 baseScale = _panelBaseScale != Vector3.zero
                ? _panelBaseScale
                : _panel.rectTransform.localScale;

            // 两个 0 时长的 Set 只负责把通道落位到出场态，随后按时长推到终态，全程只走状态过渡器。
            st.SetColor(ThemeUi.WithAlpha(tint, 0f), 0f, MotionCurve.Linear);
            st.SetScale(new Vector2(baseScale.x, baseScale.y) * UiMotion.DialogScaleFrom, 0f, MotionCurve.Linear);
            st.SetColor(tint, UiMotion.DialogEnterDuration, MotionCurve.EmphasizedDecelerate);
            st.SetScale(new Vector2(baseScale.x, baseScale.y), UiMotion.DialogEnterDuration, MotionCurve.EmphasizedDecelerate);
        }

        /// <summary>
        /// 退场：原版关闭是立即 SetActive(false)，控制权不在本模组，所以只把过渡推到「出场态」，
        /// 既不拖慢原版关闭，也保证下次打开仍从透明、略小的形态重新入场。
        /// </summary>
        private static void PlayExit()
        {
            if (_panel == null || _panelState == null || !ThemeUi.Styled)
            {
                DetachPanelState();
                return;
            }

            Vector3 baseScale = _panelBaseScale != Vector3.zero
                ? _panelBaseScale
                : _panel.rectTransform.localScale;

            _panelState.SetColor(ThemeUi.WithAlpha(_panelTint, 0f), UiMotion.DialogExitDuration, MotionCurve.EmphasizedAccelerate);
            _panelState.SetScale(new Vector2(baseScale.x, baseScale.y) * UiMotion.DialogScaleFrom,
                UiMotion.DialogExitDuration, MotionCurve.EmphasizedAccelerate);
        }

        private static void Apply()
        {
            if (_root != null)
            {
                RefreshRefs();
            }

            if (!ThemeUi.Styled)
            {
                ApplyVanilla();
                return;
            }

            bool minimal = ThemeUi.Minimal;

            if (_panel != null && !_panelLookKnown)
            {
                _panelLookKnown = true;
                _panelSprite = _panel.sprite;
                _panelType = _panel.type;
            }

            // 原版弹窗是「描边框 + 深红底块 + 红色内框」三层叠加；主题模式下三层边框统一隐去
            // （只改颜色，不关 enabled，保留点击热区与层级），改由圆角底板 + 发丝线宽暖色细边统一表达。
            Fade(_frame, ThemeUi.Clear);
            Fade(_outer, ThemeUi.Clear);
            Fade(_redFrame, ThemeUi.Clear);

            if (_panel != null)
            {
                // 底板目标色只从主题令牌来：Classic 暖炭黑表面 / Minimal 纯黑表面。
                Color tint = PanelTint();
                _panelTint = tint;

                if (minimal)
                {
                    // Minimal：无边框纯黑直角底，只留裸橙字。
                    if (_panel.sprite != null || _panel.type != Image.Type.Simple) ThemeUi.ApplySquare(_panel);
                    if (_panelOutline != null && _panelOutline.enabled) _panelOutline.enabled = false;
                }
                else
                {
                    // Classic：与退出确认/设置页同款圆角面板，圆角走 Md 分级，不再用无参默认档。
                    if (_panel.sprite != ThemeUi.RoundSprite(RoundRadius.Md) || _panel.type != Image.Type.Sliced)
                    {
                        ThemeUi.ApplyRounded(_panel, RoundRadius.Md);
                    }

                    if (_panelOutline == null) _panelOutline = _panel.GetComponent<Outline>();
                    if (_panelOutline == null)
                    {
                        _panelOutline = _panel.gameObject.AddComponent<Outline>();
                        _panelOutlineNative = false;
                    }
                    else if (!_panelOutlineCaptured)
                    {
                        // 第一次遇到原版自带的 Outline：抄下原参数，之后主题模式固定改成发丝线宽细边，Vanilla 时原样写回。
                        _panelOutlineCaptured = true;
                        _panelOutlineNative = true;
                        _panelOutlineOrigColor = _panelOutline.effectColor;
                        _panelOutlineOrigDistance = _panelOutline.effectDistance;
                        _panelOutlineOrigUseAlpha = _panelOutline.useGraphicAlpha;
                        _panelOutlineOrigEnabled = _panelOutline.enabled;
                    }

                    // 原版自带的 Outline 可能带很大的偏移（用于画外圈粗框），主题模式统一收回发丝线宽的圆角细边。
                    var hairline = new Vector2(ThemeUi.StrokeWidthHairline, -ThemeUi.StrokeWidthHairline);
                    if (_panelOutline.effectDistance != hairline) _panelOutline.effectDistance = hairline;
                    if (!_panelOutline.useGraphicAlpha) _panelOutline.useGraphicAlpha = true;
                    if (_panelOutline.effectColor != ThemeUi.Tokens.OutlineSoft) _panelOutline.effectColor = ThemeUi.Tokens.OutlineSoft;
                    if (!_panelOutline.enabled) _panelOutline.enabled = true;
                }

                // 底色统一交给状态过渡器写：入退场通道在推进时这里不抢写，免得把淡入淡出抹平。
                var panelState = PanelState();
                if (panelState == null)
                {
                    SetColor(_panel, tint);
                }
                else if (!panelState.Busy)
                {
                    panelState.SetColor(tint, UiMotion.HoverDuration, MotionCurve.Standard);
                }
            }

            if (_body != null)
            {
                // TMP 字形颜色 = 顶点色 × 材质 FaceColor：顶点色取主题橙字令牌，材质面色归白（中性乘子）。
                SetColor(_body, ThemeUi.Tokens.OnPrimaryContainer);
                SetFace(_body, Color.white);
            }

            if (_buttonLabel != null)
            {
                SetColor(_buttonLabel, ThemeUi.Tokens.OnPrimaryContainer);
                SetFace(_buttonLabel, Color.white);
            }

            // 原版按钮选中条（半透橙）改为主题选中状态层，与其它面板的选中语言一致。
            SetColor(_selection, ThemeUi.Tokens.StateLayerSelected);

            // 原版按钮的 ColorTint 过渡会按状态乘色，把主题字色乘暗；统一关掉过渡、底色乘子归白。
            if (_button != null)
            {
                if (_button.transition != Selectable.Transition.None)
                {
                    _button.transition = Selectable.Transition.None;
                }

                var cur = _button.colors;
                if (cur.normalColor != Color.white || cur.highlightedColor != Color.white
                    || cur.pressedColor != Color.white || cur.selectedColor != Color.white
                    || cur.disabledColor != Color.white
                    || !Mathf.Approximately(cur.colorMultiplier, 1f))
                {
                    // 整套乘色归白：主题色一律由 Graphic.color 给，色块只做恒等映射，
                    // 这样按钮在任何状态下都不会把令牌色再乘暗一档。
                    cur.normalColor = Color.white;
                    cur.highlightedColor = Color.white;
                    cur.pressedColor = Color.white;
                    cur.selectedColor = Color.white;
                    cur.disabledColor = Color.white;
                    cur.colorMultiplier = 1f;
                    _button.colors = cur;
                }
            }

            if (_appliedTheme != ThemeUi.CurrentName)
            {
                _appliedTheme = ThemeUi.CurrentName;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 提示弹窗已按主题统一（" + _appliedTheme + "）"
                    + " 底=" + EscUi.ColorOf(_panel != null ? _panel.color : Color.clear)
                    + " 文字=" + EscUi.ColorOf(_body != null ? _body.color : Color.clear)
                    + " 按钮字=" + EscUi.ColorOf(_buttonLabel != null ? _buttonLabel.color : Color.clear));
            }
        }

        /// <summary>Vanilla：把弹窗按快照逐项还原成原版深红底 / 红框 / 橙字，并撤掉主题加的圆角与描边。</summary>
        private static void ApplyVanilla()
        {
            // 先摘下状态过渡器并让它落定：通道不能再在下一帧把主题色 / 主题缩放写回来。
            DetachPanelState();

            Fade(_buttonImage, _buttonImageColor);
            Fade(_selection, _selectionColor);
            Solid(_frame, _frameColor, _frameEnabled);
            Solid(_outer, _outerColor, _outerEnabled);
            Solid(_redFrame, _redColor, _redEnabled);

            if (_panel != null)
            {
                if (_panelLookKnown)
                {
                    if (_panel.sprite != _panelSprite) _panel.sprite = _panelSprite;
                    if (_panel.type != _panelType) _panel.type = _panelType;
                }

                // 入场 / 退场动过 localScale，原版外观必须回到当初记下的原始缩放。
                if (_panelBaseScale != Vector3.zero && _panel.rectTransform.localScale != _panelBaseScale)
                {
                    _panel.rectTransform.localScale = _panelBaseScale;
                }

                SetColor(_panel, _panelColor);
            }

            if (_panelOutline != null)
            {
                if (_panelOutlineNative && _panelOutlineCaptured)
                {
                    // 原版自带的 Outline：把颜色/偏移/alpha 开关/启用状态逐项写回。
                    if (_panelOutline.effectColor != _panelOutlineOrigColor) _panelOutline.effectColor = _panelOutlineOrigColor;
                    if (_panelOutline.effectDistance != _panelOutlineOrigDistance) _panelOutline.effectDistance = _panelOutlineOrigDistance;
                    if (_panelOutline.useGraphicAlpha != _panelOutlineOrigUseAlpha) _panelOutline.useGraphicAlpha = _panelOutlineOrigUseAlpha;
                    if (_panelOutline.enabled != _panelOutlineOrigEnabled) _panelOutline.enabled = _panelOutlineOrigEnabled;
                }
                else
                {
                    // 本模组挂上去的 Outline：直接摘掉。
                    UnityEngine.Object.Destroy(_panelOutline);
                }

                _panelOutline = null;
            }

            _panelOutlineNative = false;
            _panelOutlineCaptured = false;

            if (_body != null)
            {
                // TMP 字形颜色 = 顶点色 × 材质 FaceColor，两者都还原原值，字形色即原版橙。
                SetColor(_body, _bodyColor);
                SetFace(_body, _bodyFace);
            }

            if (_buttonLabel != null)
            {
                SetColor(_buttonLabel, _buttonLabelColor);
                SetFace(_buttonLabel, _buttonFace);
            }

            // 原版按钮用 ColorTint 过渡，会在选中/悬停时改写 TMP 颜色，
            // 所以这里把 ColorBlock 也还原成原版，保持原版的悬停/按下反馈。
            if (_button != null && _buttonColorsKnown)
            {
                var cb = _buttonColors;
                var cur = _button.colors;
                if (cur.normalColor != cb.normalColor || cur.highlightedColor != cb.highlightedColor
                    || cur.pressedColor != cb.pressedColor || cur.selectedColor != cb.selectedColor
                    || cur.disabledColor != cb.disabledColor || cur.colorMultiplier != cb.colorMultiplier)
                {
                    _button.colors = cb;
                }
            }

            if (_appliedTheme != ThemeUi.CurrentName)
            {
                _appliedTheme = ThemeUi.CurrentName;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 提示弹窗已还原为原版样式（Vanilla）");
            }

            // 主题里入场到一半切回原版：缩放得还回去，不然原版弹出会是缩小的。
            if (_panel != null && _panelBaseScale != Vector3.zero
                && _panel.rectTransform.localScale != _panelBaseScale)
            {
                _panel.rectTransform.localScale = _panelBaseScale;
            }
        }

        private static void SetColor(Graphic g, Color c)
        {
            if (g != null && g.color != c)
            {
                g.color = c;
            }
        }

        /// <summary>把颜色还原成首次见到的原值（两套主题一致，不做主题化）。</summary>
        private static void Fade(Image img, Color original)
        {
            if (img == null)
            {
                return;
            }

            if (img.color != original)
            {
                img.color = original;
            }
        }

        /// <summary>
        /// 非热区装饰图（外框/描边红框）：颜色与 enabled 都还原原值。
        /// 原版弹窗初始化脚本会在显示瞬间改写颜色，所以每个扫描周期纠正一次。
        /// </summary>
        private static void Solid(Image img, Color original, bool originalEnabled)
        {
            if (img == null)
            {
                return;
            }

            Fade(img, original);
            if (img.enabled != originalEnabled)
            {
                img.enabled = originalEnabled;
            }
        }

        /// <summary>
        /// 命令行验证用：把弹窗面板直接显示出来并写入指定文案，方便两套主题各截一张图。
        /// 只在 dump 命令里调用，正常运行路径不会走到。
        /// </summary>
        internal static string ShowForTest(string text)
        {
            if (_root == null)
            {
                _root = Resolve();
                if (_root == null)
                {
                    return "notice 未找到面板";
                }

                Capture();
            }

            if (_group != null)
            {
                _group.alpha = 1f;
                _group.blocksRaycasts = true;
                _group.interactable = true;
            }

            _root.gameObject.SetActive(true);
            _forceShow = true;

            if (_body != null && !string.IsNullOrEmpty(text))
            {
                _body.text = text.Replace("\\n", "\n");
            }

            Apply();

            var sb = new System.Text.StringBuilder();
            sb.Append("notice 已显示: root=" + EscUi.PathOf(_root));
            if (_panel != null)
            {
                var rt = _panel.rectTransform;
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                sb.Append(" panel世界角=" + corners[0] + "~" + corners[2] + " size=" + rt.sizeDelta);
            }
            if (_body != null)
            {
                sb.Append(" 文字size=" + _body.rectTransform.sizeDelta + " fs=" + _body.fontSize);
            }
            return sb.ToString();
        }

        /// <summary>命令行验证用：把错误提示弹窗整棵子树（Image/TMP/CanvasGroup）落盘，便于核对还有哪些红框没被压掉。</summary>
        internal static string Dump(string dir)
        {
            if (_root == null)
            {
                _root = Resolve();
                if (_root == null)
                {
                    return "dumpnotice 未找到面板";
                }

                Capture();
            }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("MenuNotification 子树导出 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("root=" + EscUi.PathOf(_root) + " activeSelf=" + _root.gameObject.activeSelf
                + " activeInHierarchy=" + _root.gameObject.activeInHierarchy);

            // 场景里可能存在多个 MenuNotification 副本（不同 Canvas 各一套），
            // 命中错误实例会导致改色看不到效果，这里把所有实例列出来对照。
            sb.AppendLine("--- 场景内所有 MenuNotification 实例 ---");
            var allT = Resources.FindObjectsOfTypeAll<Transform>();
            int cnt = 0;
            for (int i = 0; i < allT.Length; i++)
            {
                var t = allT[i];
                if (t == null || t.name != "MenuNotification" || !t.gameObject.scene.IsValid())
                {
                    continue;
                }

                cnt++;
                var img0 = t.GetComponent<Image>();
                var grp0 = t.GetComponent<CanvasGroup>();
                sb.AppendLine("  #" + cnt + " " + EscUi.PathOf(t)
                    + " activeSelf=" + t.gameObject.activeSelf
                    + " activeInHierarchy=" + t.gameObject.activeInHierarchy
                    + " rootImage=" + (img0 != null ? EscUi.ColorOf(img0.color) + "/en=" + img0.enabled : "-")
                    + " groupAlpha=" + (grp0 != null ? grp0.alpha.ToString("F2") : "-")
                    + " childs=" + t.childCount
                    + (t == _root ? "  <== 当前 root" : ""));
            }

            sb.AppendLine("  共 " + cnt + " 个实例");
            Walk(_root, 0, sb);

            try
            {
                System.IO.Directory.CreateDirectory(dir);
                var path = System.IO.Path.Combine(dir, "notice.txt");
                System.IO.File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(false));
                return path;
            }
            catch (Exception ex)
            {
                return "dumpnotice 失败: " + ex.Message;
            }
        }

        private static void Walk(Transform t, int depth, System.Text.StringBuilder sb)
        {
            if (t == null || depth > 12)
            {
                return;
            }

            var line = new string(' ', depth * 2) + t.name;

            var rt = t as RectTransform;
            if (rt != null)
            {
                var c = new Vector3[4];
                rt.GetWorldCorners(c);
                line += " rect=" + rt.sizeDelta + " scale=" + rt.localScale
                    + " 角=" + c[0] + "~" + c[2];
            }

            var img = t.GetComponent<Image>();
            if (img != null)
            {
                line += " [Image color=" + EscUi.ColorOf(img.color) + " enabled=" + img.enabled
                    + " sprite=" + (img.sprite != null ? img.sprite.name : "-") + "]";
            }

            var shadow = t.GetComponent<Shadow>();
            if (shadow != null)
            {
                line += " [Shadow " + shadow.GetType().Name + " color=" + EscUi.ColorOf(shadow.effectColor)
                    + " dist=" + shadow.effectDistance + " useAlpha=" + shadow.useGraphicAlpha
                    + " enabled=" + shadow.enabled + "]";
            }

            var group = t.GetComponent<CanvasGroup>();
            if (group != null)
            {
                line += " [CanvasGroup alpha=" + group.alpha.ToString("F2") + "]";
            }

            var tmp = t.GetComponent<TextMeshProUGUI>();
            if (tmp != null)
            {
                line += " [TMP color=" + EscUi.ColorOf(tmp.color) + " fs=" + tmp.fontSize.ToString("F1")
                    + " text=" + (tmp.text ?? "").Replace("\n", "\\n") + "]";
            }

            sb.AppendLine(line);

            for (int i = 0; i < t.childCount; i++)
            {
                Walk(t.GetChild(i), depth + 1, sb);
            }
        }

        /// <summary>命令行验证用：把弹窗关回去，保持原版状态。</summary>
        internal static string HideForTest()
        {
            _forceShow = false;

            if (_root != null && _origSibling >= 0 && _root.parent != null)
            {
                // 验证态动过的层级要还回去，避免影响后续正常导航顺序。
                _root.SetSiblingIndex(_origSibling);
            }
            _origSibling = -1;

            if (_root == null)
            {
                return "notice 未定位";
            }

            // 关回前先摘下状态过渡器并恢复原始缩放：否则退场通道会在下一帧把底板写回半透明 / 略小态。
            DetachPanelState();
            if (_panel != null && _panelBaseScale != Vector3.zero)
            {
                _panel.rectTransform.localScale = _panelBaseScale;
            }

            _root.gameObject.SetActive(false);
            if (_body != null && _bodyKnown)
            {
                _body.color = _bodyColor;
                SetFace(_body, _bodyFace);
            }
            if (_buttonLabel != null && _buttonLabelKnown)
            {
                _buttonLabel.color = _buttonLabelColor;
                SetFace(_buttonLabel, _buttonFace);
            }
            if (_button != null && _buttonColorsKnown)
            {
                _button.colors = _buttonColors;
            }
            if (_panel != null && _panelKnown)
            {
                _panel.color = _panelColor;
            }
            if (_selection != null && _selectionKnown)
            {
                _selection.color = _selectionColor;
            }
            if (_frame != null)
            {
                _frame.color = _frameColor;
            }
            if (_outer != null && _outerKnown)
            {
                _outer.color = _outerColor;
            }
            if (_redFrame != null && _redKnown)
            {
                _redFrame.color = _redColor;
            }
            if (_buttonImage != null && _buttonImageKnown)
            {
                _buttonImage.color = _buttonImageColor;
            }

            return "notice 已隐藏";
        }
    }
}
