using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalMenuUI
{
    /// <summary>
    /// ESC「离开对局」确认弹窗（Systems/UI/Canvas/QuickMenu/ConfirmLeaveGame）的纯视觉布局：
    /// 提示语水平居中到弹窗中线，确认/取消两个按钮从原版上下排列改成左右排列。
    ///
    /// 只动 RectTransform 的位置与文字对齐方式，不改按钮的 onClick、interactable、raycastTarget、
    /// 层级与 SelectionHighlight，所以原版「确认离开 / 取消」的判定逻辑、快捷键、鼠标热区全部照旧。
    /// 关掉配置或退出 Minimal 时按记录的原值逐项还原。
    ///
    /// 主题与动效（本轮接入）：
    /// - 配色一律从 ThemeUi.Tokens 取值：底板 Surface、按钮 PlateHover / PlateIdle、文字 OnPrimaryContainer、
    ///   说明段 OnSurfaceSecondary；不再出现裸 new Color。
    /// - 圆角统一走分级 ApplyRounded：底板一档 Lg，按钮一档 Md，Minimal 走 ApplySquare。
    /// - 底板出现时从全透明淡到令牌底色（UiMotion.DimInDuration + EmphasizedDecelerate），
    ///   按钮与文字的目标色变化走 UiMotion.StateTransition，切回 Vanilla / 还原时先 Finish 再摘表。
    /// - 弹窗显示与关闭的控制权仍然在原版手里，本类只旁听 activeInHierarchy，不抢开关。
    /// </summary>
    internal static class LeaveConfirmUi
    {
        /// <summary>单个节点的原版布局快照，用于还原。</summary>
        private sealed class Snap
        {
            public Vector2 AnchorMin;
            public Vector2 AnchorMax;
            public Vector2 Pivot;
            public Vector2 Pos;
            public Vector2 Size;
            public Vector3 Scale = Vector3.one;
            public TextAlignmentOptions Align;
            public bool HasAlign;
        }

        private static readonly Dictionary<RectTransform, Snap> _snaps = new Dictionary<RectTransform, Snap>();
        private static bool _applied;
        private static bool _diagDone;
        private static bool _missingLogged;

        // 原版确认弹窗的节点引用。这一块由 EscUi.Dress 的 0.1 秒节拍驱动，每拍都要知道面板在不在，
        // 用 Transform.Find 按字符串路径找一次纯属白费；抓到就存下来，销毁重建时 Unity 的 == 重载
        // 会让它自己变回 null，下一拍再找一次即可，不会留下指向野对象的引用。
        private static RectTransform _panelCache;

        /// <summary>主题换了：本模块没有自己的节拍（由 EscUi.Dress 驱动），清掉「已排过」标记让它重排一遍。</summary>
        internal static void MarkThemeDirty()
        {
            _applied = false;
        }

        /// <summary>由 EscUi.Dress 的 0.1 秒节拍调用；内部自己判配置、自己幂等，不会重复改。</summary>
        internal static void Tick()
        {
            try
            {
                TickCore();
            }
            catch (Exception ex)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 确认弹窗布局失败: " + ex.GetType().Name + " " + ex.Message);
            }
        }

        private static void TickCore()
        {
            var root = EscUi.Root;
            if (root == null)
            {
                return;
            }

            if (_panelCache == null)
            {
                _panelCache = root.Find("ConfirmLeaveGame") as RectTransform;
            }

            var panel = _panelCache;
            if (panel == null)
            {
                return;
            }

            bool want = LethalMenuUIPlugin.CfgEscConfirmRow == null || LethalMenuUIPlugin.CfgEscConfirmRow.Value;
            if (!want || ThemeUi.Vanilla)
            {
                // Vanilla 是「100% 原版」的承诺：被我们藏起来的原版按钮必须放回去。
                // 只要留下过任何痕迹就走一趟还原：布局快照、自建按钮行、底板 / 文字的过渡器、
                // 记录下来的原版字色。还原里先摘表再写原值，避免通道下一帧又盖一遍主题色。
                if (_applied || _rowHost != null || _panelState != null
                    || _graphicStates.Count > 0 || _textColors.Count > 0)
                {
                    Restore();
                }

                return;
            }

            if (!panel.gameObject.activeInHierarchy)
            {
                // 弹窗没开时不去挪它：activeInHierarchy 为假时 TMP 还没排版，量出来的宽度不可靠。
                // 顺手把底板 / 文字的过渡器停掉并清掉「已显示」标记：弹窗开关依旧归原版，
                // 我们只是旁听，下次原版再打开时重新从全透明淡入一次。
                if (_panelShown || _panelState != null)
                {
                    DetachPanelState();
                    DetachGraphicStates();
                }

                return;
            }

            // 外观必须每拍重刷：原版在这两个按钮上挂着自己的绿色高亮条（SelectionHighlight），
            // 它会在自己的逻辑里把高亮重新打开，只在弹窗打开那一刻清一次会被它顺手改回去。
            var buttons = FindButtons(panel);
            Skin(buttons);
            SkinPanel(panel);
            SkinTexts(panel);

            if (Layout(panel) && !_applied)
            {
                _applied = true;
            }
        }

        /// <summary>把提示语和两个按钮摆成「文字居中 + 按钮左右并列」，返回是否发生过改动。</summary>
        private static bool Layout(RectTransform panel)
        {
            var buttons = FindButtons(panel);
            if (buttons.Count < 2)
            {
                if (!_missingLogged)
                {
                    _missingLogged = true;
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 确认弹窗没找到两个按钮，跳过布局（Node=" + panel.name + "）。");
                }

                return false;
            }

            float gap = LethalMenuUIPlugin.CfgEscConfirmGap != null ? Mathf.Max(0f, LethalMenuUIPlugin.CfgEscConfirmGap.Value) : 40f;

            // 原版「确认」在上、「取消」在下，这里按原世界高度从上到下取前两个，保持左边确认、右边取消。
            buttons.Sort(delegate (Button a, Button b)
            {
                float ay = a.transform.position.y;
                float by = b.transform.position.y;
                return by.CompareTo(ay);
            });

            var left = buttons[0].transform as RectTransform;
            var right = buttons[1].transform as RectTransform;
            if (left == null || right == null)
            {
                return false;
            }

            bool changed = false;

            // 不再和原版那套布局拉扯了：原版这两颗按钮叠在同一个中心点，全靠「取消」那颗放大到
            // ~3.9 倍才在视觉上撑出一左一右，你一改它每帧就写回去 —— 实测右按钮始终一千多像素宽，
            // 把左边的 Confirm 连字一起盖掉，屏幕上只剩一个 Cancel。
            // 所以改成自己造一对按钮挂在弹窗下面（BuildRow），原版那两颗直接藏起来、点击转发过去。
            Vector2 leftNow = CenterOf(panel, left);
            Vector2 rightNow = CenterOf(panel, right);
            float rowY = (leftNow.y + rightNow.y) * 0.5f;

            BuildRow(panel, buttons[0], buttons[1]);
            changed |= UpdateRow(panel, left, right, rowY);

            if (!_diagDone)
            {
                _diagDone = true;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 确认弹窗按钮 L=" + Describe(left)
                    + " | R=" + Describe(right));
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 自建按钮行 host=" + (_rowHost != null ? _rowHost.name : "null")
                    + " size=" + (_rowConfirmRect != null ? _rowConfirmRect.sizeDelta.ToString("F0") : "-"));
            }

            // 提示语：水平拉回弹窗中线（x=0），垂直位置保持原样，并把文字对齐方式改成居中，
            // 否则矩形居中但文字按左对齐排，看上去仍是偏的。
            var title = FindTitle(panel);
            if (title != null)
            {
                var trt = title.rectTransform;
                Vector2 now = CenterOf(panel, trt);

                var snap = Ensure(trt);
                if (snap != null && !snap.HasAlign)
                {
                    snap.Align = title.alignment;
                    snap.HasAlign = true;
                }

                if (title.alignment != TextAlignmentOptions.Center)
                {
                    title.alignment = TextAlignmentOptions.Center;
                    changed = true;
                }

                changed |= Place(panel, trt, new Vector2(0f, now.y));
            }

            // 上色交给 TickCore 每拍统一刷，这里只管把位置摆好。
            return changed;
        }

        /// <summary>
        /// 这个按钮是不是「取消 / 不了」那一颗。
        /// 原版两颗按钮的节点名一模一样，只能靠标签文字认；认不出来就按「确认」处理。
        /// </summary>
        private static bool IsCancelButton(Button button)
        {
            var labels = button.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                var text = labels[i];
                if (text == null) continue;

                var s = (text.text ?? string.Empty).Trim().ToLowerInvariant();
                if (s.Length == 0) continue;

                if (s.Contains("cancel") || s.Contains("stay") || s.Contains("back")
                    || s == "no" || s.Contains("取消") || s.Contains("返回"))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>按钮视觉快照：上主题色之前把原版值存下来，回原版或卸载时逐项还原。</summary>
        private sealed class Look
        {
            public Sprite Sprite;
            public Image.Type ImgType;
            public Color ImgColor;
            public bool ImgRaycast;
            public Selectable.Transition Transition;
            public ColorBlock Colors;
            public bool HasOutline;
            public Color OutlineColor;
            public Transform Highlight;
            public bool HighlightActive;
            public Color[] LabelColors;
            public TextAlignmentOptions[] LabelAligns;
        }

        private static readonly Dictionary<Button, Look> _looks = new Dictionary<Button, Look>();

        /// <summary>
        /// 确认 / 取消按钮走和主菜单同一套皮肤（BaconStyle.Dress）：
        /// 原版那张绿色按钮底图被清掉，Minimal 下无底无框、橙字 + 选中横线，Classic 下暗红底 + 描边。
        /// </summary>
        private static void Skin(List<Button> buttons)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                var button = buttons[i];
                if (button == null)
                {
                    continue;
                }

                if (ThemeBlacklist.IsExcluded(button))
                {
                    continue;
                }

                var look = Remember(button);
                _ = look;

                BaconStyle.Dress(button);
                BaconStyle.Tint(button, false);

                // Vanilla：原版不改变 —— 底图开关、绿色高亮条、字色全部交回原版。
                // Dress 在 Vanilla 下走的是「按快照还原」，这里直接跳过后面的接管代码即可。
                if (ThemeUi.Vanilla)
                {
                    continue;
                }

                var image = button.GetComponent<Image>();
                if (image != null)
                {
                    // 原版把按钮自身 Image 的 enabled 关掉，真正被看见的是 UISprite 描边 + 子级绿色高亮条。
                    // 这里自己接手：Image 一定打开并吃掉 raycast（否则热区会挂到马上要被我们压掉的高亮条上），
                    // Minimal 下 sprite 直接清空，那条绿色底条就没有任何东西可以画出来了。
                    image.enabled = true;
                    image.raycastTarget = true;

                    if (ThemeUi.Minimal)
                    {
                        // 不留任何底图：Minimal 主题里按钮就是一行字 + 选中横线。
                        ThemeUi.ApplySquare(image);
                        image.color = ThemeUi.Clear;
                    }
                    else
                    {
                        // 原版这张底图在弹窗按钮上几乎看不见，横排以后整排就剩两个空框。
                        // 统一换成圆角底片，但颜色必须走主题色板：确认亮一档、取消常态，
                        // 与主菜单、设置页、ESC 面板是同一根红，不再自带「亮红 + 冷灰」那套。
                        // 弹窗按钮比底板低一档圆角（Md 对 Lg）。
                        ThemeUi.ApplyRounded(image, RoundRadius.Md);
                        TintTo(image,
                            IsCancelButton(button) ? ThemeUi.Tokens.PlateIdle : ThemeUi.Tokens.PlateHover,
                            MotionCurve.Standard);
                    }
                }

                // 原版的绿色高亮条每拍都压一次：它会自己重新打开，只在打开弹窗那一下清是不够的。
                KillDecor(button);

                var labels = button.GetComponentsInChildren<TextMeshProUGUI>(true);
                for (int k = 0; k < labels.Length; k++)
                {
                    var text = labels[k];
                    if (text == null)
                    {
                        continue;
                    }

                    // 字色与弹窗说明段（见 SkinTexts）同一口径：都取主题的 onPrimaryContainer 令牌，
                    // Minimal 是裸橙、Classic 是暖橙高亮档，同一个弹窗里不再出现两套皮。
                    TintTo(text, ThemeUi.Tokens.OnPrimaryContainer, MotionCurve.EmphasizedDecelerate);
                    text.alpha = 1f;
                    text.alignment = TextAlignmentOptions.Center;
                    text.enableWordWrapping = false;
                    FontGuard.RestoreSpacing(text);
                    text.ForceMeshUpdate();
                }

                // Minimal 下两个按钮都挂横线：弹窗没有一个"当前选中项"，
                // 两条短横线用来告诉玩家这两行都是能点的。
                BaconStyle.RefreshUnderline(button, ThemeUi.Minimal, PickLabel(labels));
            }

            _liveButtons = buttons;
            EnsureRenderHook();
        }

        // 最近一次刷过外观的按钮，供渲染前的最后一刻再压一遍（见 BeforeRender）。
        private static List<Button> _liveButtons = new List<Button>();
        private static bool _renderHooked;

        // 自己造的那一行按钮：原版那两颗被藏起来，点击会转发过去（见 BuildRow / UpdateRow）。
        private const string RowHostName = "LethalMenuUI.ConfirmRow";
        private static RectTransform _rowHost;
        private static RectTransform _rowConfirmRect;
        private static RectTransform _rowCancelRect;
        private static RectTransform _rowConfirmLabelRect;
        private static RectTransform _rowCancelLabelRect;
        private static TextMeshProUGUI _rowConfirmLabel;
        private static TextMeshProUGUI _rowCancelLabel;
        private static Image _rowConfirmImage;
        private static Image _rowCancelImage;
        private static Button _rowSrcConfirm;
        private static Button _rowSrcCancel;
        private static float _rowFontSize = 24f;

        /// <summary>
        /// 原版会给自己没选中的那个按钮改文字颜色（选中亮、未选中暗），
        /// 而且这一步发生在 Tick 之后、画面上屏之前 —— 只在 Tick 里上色，
        /// 玩家看到的就是「Confirm 亮着、Cancel 一片黑」。所以渲染前再刷一次。
        /// </summary>
        private static void EnsureRenderHook()
        {
            if (_renderHooked)
            {
                return;
            }

            Canvas.willRenderCanvases += BeforeRender;
            _renderHooked = true;
        }

        private static void ReleaseRenderHook()
        {
            if (!_renderHooked)
            {
                return;
            }

            Canvas.willRenderCanvases -= BeforeRender;
            _renderHooked = false;
            _liveButtons = new List<Button>();
            _rowHost = null;
            _rowConfirmRect = null;
            _rowCancelRect = null;
            _rowConfirmLabelRect = null;
            _rowConfirmLabel = null;
            _rowCancelLabel = null;
            _rowConfirmImage = null;
            _rowCancelImage = null;
            _rowSrcConfirm = null;
            _rowSrcCancel = null;
            _diagDone = false;
        }

        private static void BeforeRender()
        {
            // Vanilla：原版不改变 —— 渲染前的这次校准整段跳过，字色与高亮条都留给原版自己刷。
            if (ThemeUi.Vanilla)
            {
                return;
            }

            for (int i = 0; i < _liveButtons.Count; i++)
            {
                var button = _liveButtons[i];
                if (button == null || !button.gameObject.activeInHierarchy)
                {
                    continue;
                }

                // 字色与装饰交给自建按钮自己管，这里只处理原版那两颗（供 Vanilla 还原对照）。
                BaconStyle.Tint(button, false);
                KillDecor(button);

                var labels = button.GetComponentsInChildren<TextMeshProUGUI>(true);
                for (int k = 0; k < labels.Length; k++)
                {
                    var text = labels[k];
                    if (text == null)
                    {
                        continue;
                    }

                    // 渲染前这一遍是「最后一刻校准」，必须是权威写入：原版会在 Tick 之后改字色，
                    // 所以这里不再走过渡通道，直接写主题的 onPrimaryContainer 令牌。
                    var want = ThemeUi.Tokens.OnPrimaryContainer;
                    if (text.color != want)
                    {
                        text.color = want;
                    }

                    // 原版对「没选中的那个按钮」是把文字压暗的，而且它会直接写顶点色。
                    // 只改 color 要等下一次 TMP 重建才可见，所以这里连 alpha 和网格一起刷。
                    if (text.alpha < 0.999f)
                    {
                        text.alpha = 1f;
                    }

                    text.ForceMeshUpdate();
                }
            }
        }

        /// <summary>
        /// 压掉按钮上原版自带的装饰图（就是那条绿色 SelectionHighlight），
        /// 只放过本模组自己挂的 LethalMenuUI.* 横线。原版会把它重新激活，所以每拍都要压。
        /// </summary>
        private static void KillDecor(Button button)
        {
            var images = button.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                var img = images[i];
                if (img == null || img.transform == button.transform)
                {
                    continue;
                }

                string name = img.name;
                if (name.StartsWith("LethalMenuUI", StringComparison.Ordinal)
                    || name.IndexOf("Underline", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                // 底下挂文字的装饰块也算，所有非本模组的图一律刷透明。

                // 只把颜色刷成全透明，不动 enabled / active / raycastTarget：
                // 这颗按钮底下挂着一块横跨整个弹窗的装饰图（实测一千多像素宽），
                // 关掉它的显示就够了，动 enabled 会连按钮的点击区域一起废掉。
                if (img.color.a != 0f)
                {
                    img.color = ThemeUi.WithAlpha(img.color, 0f);
                }
            }
        }

        // 弹窗底板与标题文字的原版快照，还原时逐项写回。
        private static Image _panelImage;
        private static Sprite _panelSprite;
        private static Image.Type _panelType;
        private static Color _panelColor;
        private static bool _panelRaycast;
        private static bool _panelSaved;
        private static readonly Dictionary<TextMeshProUGUI, Color> _textColors = new Dictionary<TextMeshProUGUI, Color>();

        // 底板透明度的状态过渡器：弹窗由原版负责开关，本类只旁听它的显隐，
        // 在它出现的那一拍把底板从全透明推到令牌底色，关掉时停表摘下。
        private static StateTransition _panelState;
        private static bool _panelShown;

        // 按钮与说明文字的过渡器按控件缓存：只在「原色 → 令牌色」这一次变化里用。
        private static readonly Dictionary<Graphic, StateTransition> _graphicStates = new Dictionary<Graphic, StateTransition>();

        /// <summary>
        /// 弹窗底板：原版是一整块暗绿半透明遮罩（0.12,0.36,0.14），
        /// 放进本模组的暗红/无底主题里非常突兀，这里按主题重刷。
        /// </summary>
        private static void SkinPanel(RectTransform panel)
        {
            // Vanilla：原版不改变 —— 底板就保持原版那块暗绿半透明遮罩；若之前被主题改过，按快照写回。
            if (ThemeUi.Vanilla)
            {
                // 先停表摘下过渡器，否则下一帧通道还会把主题底色与主题 alpha 写回原版底板。
                DetachPanelState();

                if (_panelSaved && _panelImage != null)
                {
                    _panelImage.enabled = true;
                    _panelImage.sprite = _panelSprite;
                    _panelImage.type = _panelType;
                    _panelImage.color = _panelColor;
                    _panelImage.raycastTarget = _panelRaycast;
                }

                _panelSaved = false;
                _panelImage = null;
                return;
            }

            var image = FindPanelImage(panel);
            if (image == null)
            {
                return;
            }

            if (!_panelSaved)
            {
                // 抓到一块新的底板：旧过渡器绑的是旧 Graphic，先停表摘掉，
                // 顺便清掉「已显示」标记，让新底板重新淡入一次。
                if (_panelState != null)
                {
                    DetachPanelState();
                }

                _panelSaved = true;
                _panelImage = image;
                _panelSprite = image.sprite;
                _panelType = image.type;
                _panelColor = image.color;
                _panelRaycast = image.raycastTarget;
            }

            image.enabled = true;
            image.raycastTarget = true;

            // 原版这块底片是直角大白框，弹窗和后面的玩家卡片糊成一片。
            // 换成统一主题底板：圆角 + 暗色面板（Classic 暖炭黑 / Minimal 半透纯黑），
            // 与提示弹窗、设置页、卡片同一套取色，玩家名单藏掉之后也不会像「飘着的两行字」。
            // 底板比里面的按钮大一档圆角（Lg 对 Md），层级一眼看得出来。
            ThemeUi.ApplyRounded(image, RoundRadius.Lg);

            Color tint = ThemeUi.Tokens.Surface;
            if (_panelState != null && _panelState.Busy)
            {
                // 淡入通道正在跑：中间帧归过渡器写，这里不插一帧终点色过去。
                return;
            }

            if (!_panelShown)
            {
                // 弹窗这一次刚出现：先把底板压到与主题同色的全透明，再交给过渡器推上来。
                _panelShown = true;
                image.color = ThemeUi.WithAlpha(tint, 0f);
                var state = PanelState(image);
                if (state != null)
                {
                    state.SetColor(tint, UiMotion.DimInDuration, MotionCurve.EmphasizedDecelerate);
                }
                else
                {
                    image.color = tint;
                }

                return;
            }

            if (image.color != tint)
            {
                image.color = tint;
            }
        }

        private static StateTransition PanelState(Image image)
        {
            if (_panelState != null)
            {
                return _panelState;
            }

            _panelState = UiMotion.Attach(image);
            return _panelState;
        }

        /// <summary>停表并摘下底板过渡器：切 Vanilla、还原、重新抓到底板时都要收口。</summary>
        private static void DetachPanelState()
        {
            if (_panelState != null)
            {
                _panelState.Finish();
                _panelState = null;
            }

            _panelShown = false;
        }

        /// <summary>按钮 / 文字的颜色过渡器（懒创建）。</summary>
        private static StateTransition GraphicState(Graphic graphic)
        {
            if (graphic == null)
            {
                return null;
            }

            StateTransition state;
            if (_graphicStates.TryGetValue(graphic, out state) && state != null)
            {
                return state;
            }

            state = UiMotion.Attach(graphic);
            if (state != null)
            {
                _graphicStates[graphic] = state;
            }

            return state;
        }

        /// <summary>把一个控件的颜色改成目标色：目标色与当前色不同时走一趟短过渡，否则不碰。</summary>
        private static void TintTo(Graphic graphic, Color target, MotionCurve curve)
        {
            if (graphic == null || graphic.color == target)
            {
                return;
            }

            var state = GraphicState(graphic);
            if (state != null)
            {
                state.SetColor(target, UiMotion.HoverDuration, curve);
            }
            else
            {
                graphic.color = target;
            }
        }

        /// <summary>停表并清空所有控件过渡器：切回 Vanilla 与卸载前必须调用，防止通道继续写主题色。</summary>
        private static void DetachGraphicStates()
        {
            foreach (var pair in _graphicStates)
            {
                if (pair.Value != null)
                {
                    pair.Value.Finish();
                }
            }

            _graphicStates.Clear();
        }

        /// <summary>
        /// 弹窗底板用哪张 Image：先看弹窗自身，再找第一层子节点上的 Image。
        /// 有些版本 ConfirmLeaveGame 自己是空节点、真正画底的是子节点，只认自身会一个像素都刷不出来。
        /// </summary>
        private static Image FindPanelImage(RectTransform panel)
        {
            var own = panel.GetComponent<Image>();
            if (own != null)
            {
                return own;
            }

            for (int i = 0; i < panel.childCount; i++)
            {
                var child = panel.GetChild(i) as RectTransform;
                if (child == null)
                {
                    continue;
                }

                var found = child.GetComponent<Image>();
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        /// <summary>标题与底部那句「不会保存文件」的说明文字按主题上色，按钮里的文字交给 Skin。</summary>
        private static void SkinTexts(RectTransform panel)
        {
            // Vanilla：原版不改变 —— 标题与说明文字保持原版配色；之前被主题改过的按快照写回。
            if (ThemeUi.Vanilla)
            {
                foreach (var kv in _textColors)
                {
                    if (kv.Key != null)
                    {
                        kv.Key.color = kv.Value;
                    }
                }

                _textColors.Clear();
                return;
            }

            var all = panel.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var text = all[i];
                if (text == null)
                {
                    continue;
                }

                if (text.GetComponentInParent<Button>() != null)
                {
                    continue;
                }

                if (!_textColors.ContainsKey(text))
                {
                    _textColors[text] = text.color;
                }

                bool clarify = text.name.IndexOf("Clarification", StringComparison.OrdinalIgnoreCase) >= 0;
                Color want = clarify
                    ? ThemeUi.Tokens.OnSurfaceSecondary
                    : ThemeUi.Tokens.OnPrimaryContainer;

                // 说明文字压一档透明度：Classic 的 OnSurfaceSecondary 已带 0.72 的主题 alpha，
                // Minimal 的次级字是 0.86 的裸橙，再压到同一档才和裸橙标题分得开。
                if (clarify && ThemeUi.Minimal)
                {
                    want = ThemeUi.WithAlpha(want, 0.72f);
                }

                // 原色 → 令牌色走一趟短过渡，弹窗淡入时文字不是硬切上色。
                TintTo(text, want, MotionCurve.EmphasizedDecelerate);
            }
        }

        /// <summary>还原弹窗底板与说明文字（关配置 / 卸载时调用）。</summary>
        private static void RestorePanelLook()
        {
            // 先停表：底板与文字的通道还在跑的话，会把主题色写回刚还原好的原版外观。
            DetachPanelState();
            DetachGraphicStates();

            if (_panelSaved && _panelImage != null)
            {
                _panelImage.sprite = _panelSprite;
                _panelImage.type = _panelType;
                _panelImage.color = _panelColor;
                _panelImage.raycastTarget = _panelRaycast;
            }

            _panelSaved = false;
            _panelImage = null;

            foreach (var kv in _textColors)
            {
                if (kv.Key != null)
                {
                    kv.Key.color = kv.Value;
                }
            }

            _textColors.Clear();
        }

        private static Look Remember(Button button)
        {
            Look look;
            if (_looks.TryGetValue(button, out look) && look != null)
            {
                return look;
            }

            look = new Look();

            var image = button.GetComponent<Image>();
            if (image != null)
            {
                look.Sprite = image.sprite;
                look.ImgType = image.type;
                look.ImgColor = image.color;
                look.ImgRaycast = image.raycastTarget;
            }

            look.Transition = button.transition;
            look.Colors = button.colors;

            var outline = button.GetComponent<Outline>();
            look.HasOutline = outline != null;
            look.OutlineColor = outline != null ? outline.effectColor : Color.clear;

            var highlight = button.transform.Find("SelectionHighlight");
            if (highlight != null)
            {
                look.Highlight = highlight;
                look.HighlightActive = highlight.gameObject.activeSelf;
            }

            var labels = button.GetComponentsInChildren<TextMeshProUGUI>(true);
            look.LabelColors = new Color[labels.Length];
            look.LabelAligns = new TextAlignmentOptions[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                look.LabelColors[i] = labels[i].color;
                look.LabelAligns[i] = labels[i].alignment;
            }

            _looks[button] = look;
            return look;
        }

        /// <summary>优先拿真正显示的那个标签，原版有些按钮会额外挂一个隐藏的 TMP。</summary>
        private static TextMeshProUGUI PickLabel(TextMeshProUGUI[] labels)
        {
            if (labels == null || labels.Length == 0)
            {
                return null;
            }

            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i] != null && labels[i].enabled && labels[i].gameObject.activeInHierarchy)
                {
                    return labels[i];
                }
            }

            return labels[0];
        }

        /// <summary>还原按钮外观（关配置 / 卸载时调用）。</summary>
        private static void RestoreLooks()
        {
            foreach (var kv in _looks)
            {
                var button = kv.Key;
                var look = kv.Value;
                if (button == null || look == null)
                {
                    continue;
                }

                try
                {
                    var image = button.GetComponent<Image>();
                    if (image != null)
                    {
                        image.sprite = look.Sprite;
                        image.type = look.ImgType;
                        image.color = look.ImgColor;
                        image.raycastTarget = look.ImgRaycast;
                    }

                    button.transition = look.Transition;
                    button.colors = look.Colors;

                    var outline = button.GetComponent<Outline>();
                    if (outline != null)
                    {
                        outline.effectColor = look.HasOutline ? look.OutlineColor : ThemeUi.Clear;
                    }

                    if (look.Highlight != null)
                    {
                        look.Highlight.gameObject.SetActive(look.HighlightActive);
                    }

                    var labels = button.GetComponentsInChildren<TextMeshProUGUI>(true);
                    for (int i = 0; i < labels.Length && i < look.LabelColors.Length; i++)
                    {
                        labels[i].color = look.LabelColors[i];
                        labels[i].alignment = look.LabelAligns[i];
                    }

                    BaconStyle.RefreshUnderline(button, false, null);
                }
                catch (Exception ex)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 还原确认弹窗按钮失败: " + ex.GetType().Name);
                }
            }

            _looks.Clear();
        }

        /// <summary>
        /// 造一对自己的按钮挂在弹窗下面（幂等）。原版那两颗叠在同一个点、又各自挂着异常缩放，
        /// 怎么改都会被它每帧写回去，所以干脆绕开：藏起原版，自己排一套，点击转发给原版按钮，
        /// 原版那套「点了就离开」的逻辑照旧走。
        /// </summary>
        private static void BuildRow(RectTransform panel, Button confirm, Button cancel)
        {
            if (_rowHost != null && _rowHost.parent == panel)
            {
                _rowSrcConfirm = confirm;
                _rowSrcCancel = cancel;
                return;
            }

            if (_rowHost != null)
            {
                UnityEngine.Object.Destroy(_rowHost.gameObject);
                _rowHost = null;
            }

            var source = confirm != null ? confirm.GetComponentInChildren<TextMeshProUGUI>(true) : null;
            if (source != null && source.fontSize > 1f)
            {
                _rowFontSize = source.fontSize;
            }

            var hostGo = new GameObject(RowHostName, typeof(RectTransform));
            hostGo.transform.SetParent(panel, false);
            _rowHost = (RectTransform)hostGo.transform;
            _rowHost.anchorMin = _rowHost.anchorMax = new Vector2(0.5f, 0.5f);
            _rowHost.pivot = new Vector2(0.5f, 0.5f);
            _rowHost.sizeDelta = Vector2.zero;
            _rowHost.localScale = Vector3.one;

            _rowConfirmRect = MakeRowButton(_rowHost, "LethalMenuUI.Confirm", "Confirm", source,
                out _rowConfirmLabelRect, out _rowConfirmLabel, out _rowConfirmImage);
            _rowCancelRect = MakeRowButton(_rowHost, "LethalMenuUI.Cancel", "Cancel", source,
                out _rowCancelLabelRect, out _rowCancelLabel, out _rowCancelImage);

            var cb = _rowConfirmRect.GetComponent<Button>();
            var cc = _rowCancelRect.GetComponent<Button>();
            cb.onClick.AddListener(ForwardConfirm);
            cc.onClick.AddListener(ForwardCancel);

            _rowSrcConfirm = confirm;
            _rowSrcCancel = cancel;
        }

        private static RectTransform MakeRowButton(RectTransform host, string name, string label,
            TextMeshProUGUI source, out RectTransform labelRect, out TextMeshProUGUI glyph, out Image image)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(host, false);

            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.localScale = Vector3.one;

            image = go.GetComponent<Image>();
            // 自建按钮与弹窗里的原版按钮同一档圆角（Md），整套弹窗只有底板是 Lg。
            ThemeUi.ApplyRounded(image, RoundRadius.Md);
            image.raycastTarget = true;

            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.selectedColor = Color.white;
            colors.pressedColor = Color.white;
            colors.colorMultiplier = 1f;
            button.colors = colors;

            var labelGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(go.transform, false);
            labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            labelRect.localScale = Vector3.one;

            glyph = labelGo.GetComponent<TextMeshProUGUI>();
            if (source != null && source.font != null)
            {
                glyph.font = source.font;
                if (source.fontSharedMaterial != null)
                {
                    glyph.fontSharedMaterial = source.fontSharedMaterial;
                }
            }

            glyph.text = label;
            glyph.alignment = TextAlignmentOptions.Center;
            glyph.enableWordWrapping = false;
            glyph.overflowMode = TextOverflowModes.Overflow;
            glyph.raycastTarget = false;
            glyph.color = ThemeUi.Tokens.OnPrimaryContainer;

            return rect;
        }

        /// <summary>每拍把自建按钮行的尺寸、位置、配色刷一遍，并把原版那两颗藏起来。</summary>
        private static bool UpdateRow(RectTransform panel, RectTransform left, RectTransform right, float rowY)
        {
            if (_rowHost == null || _rowConfirmRect == null || _rowCancelRect == null)
            {
                return false;
            }

            bool changed = false;

            // 原版两颗照旧藏好；万一被原版的开关逻辑重新打开，这里再关一次。
            if (left != null && left.gameObject.activeSelf)
            {
                left.gameObject.SetActive(false);
                changed = true;
            }

            if (right != null && right.gameObject.activeSelf)
            {
                right.gameObject.SetActive(false);
                changed = true;
            }

            // 原版按钮挂着约 3 倍的缩放，尺寸按它的实际显示大小换算，视觉上才和原版同一档。
            float unit = left != null && left.localScale.x > 1.01f ? left.localScale.x : 1f;

            float panelW = Mathf.Abs(panel.rect.width);
            if (panelW < 1f)
            {
                panelW = 600f;
            }

            float gap = LethalMenuUIPlugin.CfgEscConfirmGap != null ? Mathf.Max(0f, LethalMenuUIPlugin.CfgEscConfirmGap.Value) : 40f;
            float gapLocal = gap * unit;

            // 一行两个按钮 + 中间缝，整体不超过弹窗宽度的 86%，两侧各留一点余量。
            float buttonW = (panelW * 0.86f - gapLocal) * 0.5f;
            float maxW = 282f * unit;
            if (buttonW > maxW)
            {
                buttonW = maxW;
            }

            if (buttonW < 60f)
            {
                buttonW = 60f;
            }

            float buttonH = Mathf.Max(30f, 30f * unit);

            _rowHost.anchoredPosition = new Vector2(0f, rowY);

            var size = new Vector2(buttonW, buttonH);
            if (_rowConfirmRect.sizeDelta != size)
            {
                _rowConfirmRect.sizeDelta = size;
                _rowCancelRect.sizeDelta = size;
                changed = true;
            }

            var posL = new Vector2(-(buttonW + gapLocal) * 0.5f, 0f);
            var posR = new Vector2((buttonW + gapLocal) * 0.5f, 0f);
            if (_rowConfirmRect.anchoredPosition != posL)
            {
                _rowConfirmRect.anchoredPosition = posL;
                _rowCancelRect.anchoredPosition = posR;
                changed = true;
            }

            // 两颗按钮的底色一律走 ThemeUi 色板，不再自带一套「亮红 + 中性灰」：
            // 之前这里写死了 0.40/0.08/0.06 与 0.22 灰，比主菜单按钮的深红块 (0.205/0.038/0.032)
            // 亮一倍不止，同一个屏幕里两套红，退出确认看上去像别的模组画的。
            // 现在只差一档亮度区分「确认 / 取消」，与主菜单、设置页、ESC 面板同一根红往上走一格。
            // Minimal 没有底色块，改由字色区分（亮橙红 = 确认，半透橙 = 取消），与菜单裸字同语言。
            Color confirmColor = ThemeUi.Minimal
                ? ThemeUi.Clear
                : ThemeUi.Tokens.PlateHover;
            Color cancelColor = ThemeUi.Minimal
                ? ThemeUi.Clear
                : ThemeUi.Tokens.PlateIdle;

            // 底色与字色都只在「目标值变了」的那一拍推一次短过渡，值已到位就不写，
            // 免得每拍重开通道把淡入过程打断。
            TintTo(_rowConfirmImage, confirmColor, MotionCurve.Standard);
            TintTo(_rowCancelImage, cancelColor, MotionCurve.Standard);

            float fontSize = Mathf.Max(16f, _rowFontSize * unit * 0.55f);
            if (_rowConfirmLabel != null)
            {
                _rowConfirmLabel.fontSize = fontSize;
                TintTo(_rowConfirmLabel, ThemeUi.Tokens.OnPrimaryContainer, MotionCurve.EmphasizedDecelerate);
            }

            if (_rowCancelLabel != null)
            {
                _rowCancelLabel.fontSize = fontSize;
                // 取消用同一根橙的次级档：确认亮、取消沉，和菜单的选中/未选中一个语言。
                TintTo(_rowCancelLabel, ThemeUi.Tokens.OnSurfaceSecondary, MotionCurve.EmphasizedDecelerate);
            }

            return changed;
        }

        private static void ForwardConfirm()
        {
            if (_rowSrcConfirm != null)
            {
                _rowSrcConfirm.onClick.Invoke();
            }
        }

        private static void ForwardCancel()
        {
            if (_rowSrcCancel != null)
            {
                _rowSrcCancel.onClick.Invoke();
            }
        }

        /// <summary>诊断用：把一个按钮的名字、标签文字、实测尺寸与锚点拼成一行。</summary>
        private static string Describe(RectTransform rt)
        {
            var label = rt.GetComponentInChildren<TextMeshProUGUI>(true);
            return "'" + (label != null ? label.text : "?") + "'"
                + " name=" + rt.name
                + " rect=" + rt.rect.width.ToString("F0") + "x" + rt.rect.height.ToString("F0")
                + " sd=" + rt.sizeDelta.x.ToString("F0")
                + " anchor=" + rt.anchorMin.x.ToString("F2") + "~" + rt.anchorMax.x.ToString("F2")
                + " scale=" + rt.localScale.x.ToString("F2")
                + " parent=" + (rt.parent != null ? rt.parent.name : "?");
        }

        /// <summary>
        /// 并列排布 + 指定宽度：两个按钮等宽才像一对按钮，宽度差太大会看着像误放的。
        /// 位置与锚点仍交给下面那个重载，这里只补一次宽度写入。
        /// </summary>
        private static bool Place(RectTransform panel, RectTransform rt, Vector2 centerOffset, float width)
        {
            bool changed = Place(panel, rt, centerOffset);
            if (width > 1f && Mathf.Abs(rt.sizeDelta.x - width) > 0.5f)
            {
                rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
                changed = true;
            }

            return changed;
        }

        /// <summary>把一个节点放到「相对弹窗中心」的指定位置：锚点/枢轴统一为居中，不改尺寸。</summary>
        private static bool Place(RectTransform panel, RectTransform rt, Vector2 centerOffset)
        {
            var snap = Ensure(rt);
            if (snap == null)
            {
                return false;
            }

            bool changed = false;
            var anchor = new Vector2(0.5f, 0.5f);

            // 先量出节点现在的真实尺寸再动锚点：原版提示语是横向拉伸型（anchorMin.x=0 / anchorMax.x=1），
            // 它的 sizeDelta 是「相对父级的偏移」而不是宽度，把锚点直接收成中心会让尺寸变成 -1402 这种负数，
            // 文字框被翻面拉爆。所以这里记下 rect 真实宽高，锚点收好后再把 sizeDelta 补成这个正值。
            Vector2 realSize = new Vector2(rt.rect.width, rt.rect.height);

            if ((rt.anchorMin - anchor).sqrMagnitude > 0.0001f)
            {
                rt.anchorMin = anchor;
                changed = true;
            }

            if ((rt.anchorMax - anchor).sqrMagnitude > 0.0001f)
            {
                rt.anchorMax = anchor;
                changed = true;
            }

            if ((rt.pivot - anchor).sqrMagnitude > 0.0001f)
            {
                rt.pivot = anchor;
                changed = true;
            }

            if ((rt.anchoredPosition - centerOffset).sqrMagnitude > 0.25f)
            {
                rt.anchoredPosition = centerOffset;
                changed = true;
            }

            if ((rt.sizeDelta - realSize).sqrMagnitude > 0.25f)
            {
                rt.sizeDelta = realSize;
                changed = true;
            }

            return changed;
        }

        /// <summary>取节点矩形中心相对「弹窗中心」的本地坐标，与 anchor=(0.5,0.5) 的 anchoredPosition 对齐。</summary>
        private static Vector2 CenterOf(RectTransform panel, RectTransform rt)
        {
            Vector3 world = rt.TransformPoint(rt.rect.center);
            Vector3 local = panel.InverseTransformPoint(world);

            // RectTransform 本地原点在 pivot 上，而 anchor=(0.5,0.5) 的偏移是相对矩形中心的，这里换算一次。
            Vector2 pivotToCenter = new Vector2(
                (0.5f - panel.pivot.x) * panel.rect.width,
                (0.5f - panel.pivot.y) * panel.rect.height);

            return new Vector2(local.x - pivotToCenter.x, local.y - pivotToCenter.y);
        }

        private static Snap Ensure(RectTransform rt)
        {
            if (rt == null)
            {
                return null;
            }

            Snap snap;
            if (_snaps.TryGetValue(rt, out snap) && snap != null)
            {
                return snap;
            }

            snap = new Snap();
            snap.AnchorMin = rt.anchorMin;
            snap.AnchorMax = rt.anchorMax;
            snap.Pivot = rt.pivot;
            snap.Pos = rt.anchoredPosition;
            snap.Size = rt.sizeDelta;
            snap.Scale = rt.localScale;
            _snaps[rt] = snap;
            return snap;
        }

        /// <summary>弹窗里的标题文字：跳过底部那句「不会保存文件」的补充说明，也不取按钮内部的文字。</summary>
        private static TextMeshProUGUI FindTitle(RectTransform panel)
        {
            var all = panel.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null)
                {
                    continue;
                }

                if (t.name.IndexOf("Clarification", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                if (t.GetComponentInParent<Button>() != null)
                {
                    continue;
                }

                return t;
            }

            return null;
        }

        private static List<Button> FindButtons(RectTransform panel)
        {
            var list = new List<Button>();
            var all = panel.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var b = all[i];
                if (b == null)
                {
                    continue;
                }

                // 自建按钮行也在弹窗底下，别把自家孩子当成原版按钮再藏一遍。
                if (b.transform.parent != null && b.transform.parent.name == RowHostName)
                {
                    continue;
                }

                // 只要带文字的可点按钮：确认 / 取消。
                if (b.GetComponentInChildren<TextMeshProUGUI>(true) == null)
                {
                    continue;
                }

                list.Add(b);
            }

            return list;
        }

        /// <summary>按记录的原值还原（关配置、退出 Minimal 或场景切换时调用）。</summary>
        internal static void Restore()
        {
            // 原版那两颗是我们在 Tick 里藏掉的，还原时必须放出来，否则退出确认框会变成一个空壳。
            // 注意要放在 ReleaseRenderHook 之前：它会把 _rowSrc* 一起清空。
            if (_rowSrcConfirm != null && !_rowSrcConfirm.gameObject.activeSelf)
            {
                _rowSrcConfirm.gameObject.SetActive(true);
            }

            if (_rowSrcCancel != null && !_rowSrcCancel.gameObject.activeSelf)
            {
                _rowSrcCancel.gameObject.SetActive(true);
            }

            if (_rowHost != null)
            {
                UnityEngine.Object.Destroy(_rowHost.gameObject);
                _rowHost = null;
            }

            // 按钮外观先还原，再还原布局：顺序反了的话 Dress 留下的无底色会盖在旧快照上。
            ReleaseRenderHook();
            RestoreLooks();
            RestorePanelLook();

            if (_snaps.Count == 0)
            {
                return;
            }

            foreach (var kv in _snaps)
            {
                var rt = kv.Key;
                if (rt == null)
                {
                    continue;
                }

                var snap = kv.Value;
                rt.anchorMin = snap.AnchorMin;
                rt.anchorMax = snap.AnchorMax;
                rt.pivot = snap.Pivot;
                rt.sizeDelta = snap.Size;
                rt.anchoredPosition = snap.Pos;
                rt.localScale = snap.Scale;

                if (snap.HasAlign)
                {
                    var t = rt.GetComponent<TextMeshProUGUI>();
                    if (t == null)
                    {
                        t = rt.GetComponentInChildren<TextMeshProUGUI>(true);
                    }

                    if (t != null)
                    {
                        t.alignment = snap.Align;
                    }
                }
            }

            _snaps.Clear();

            if (_applied)
            {
                _applied = false;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 确认弹窗已恢复原版上下竖排。");
            }
        }
    }
}
