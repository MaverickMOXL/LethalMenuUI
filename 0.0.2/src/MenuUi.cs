using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LethalMenuUI
{
    /// <summary>
    /// 主菜单按钮的视觉出口。
    ///
    /// 历史实现会反射读取前置模组 BaconTranslations 的配色常量，再按 alpha 合成出自己的底块色。
    /// 那条派生链已整体废弃：主菜单现在只有一个颜色上游 —— ThemeUi 主题层（Tokens / Accent /
    /// AccentText / PlateIdle / PlateHover / Outline / OutlineVariant）。
    /// 类名与四个属性名保持不变，是为了不动 Dress / Tint / DressAll / DressExtra 里所有调用点。
    /// </summary>
    internal static class BaconStyle
    {

        // 下面四个属性是主菜单所有上色点的唯一出口（Dress / Tint / DressAll / BeforeRender / 折叠三角
        // 全都走这里），所以主题切换只需要在这四个 getter 上分支，其它调用点一行都不用改。
        internal static Color Orange
        {
            get
            {
                // 两套主题统一：可交互文字一律用 AccentText（提亮一档的余烬橙），
                // 边框/下划线/图标用 Accent 本体 —— 「字更亮、线更沉」成为全模组统一规则。
                return ThemeUi.AccentText;
            }
        }

        /// <summary>
        /// 文字描边收口点。
        ///
        /// 这里原本是 Minimal 的「加一层极细暗描边」实现（outlineWidth=0.30 + 黑色 outlineColor），
        /// 目的是让裸橙字压在彩色画面上不发飘。但它写的是 TMP 材质层的 SDF 外扩，改的是字形本身：
        /// 中文字形笔画密、字腔小，外扩之后笔画之间的空隙被填平，观感立刻变成「变粗、发虚、像发光」，
        /// 本地化中文尤其明显。这超出「只换颜色」的范围，所以该路径整体废弃。
        ///
        /// 现在不管传 true 还是 false，都只是让这个 TMP 的描边回到它自己的原版值（历史版本写进去的
        /// 0.30 会被 FontGuard 识别为污染并按 0 处理）。保留方法签名是为了不动已有调用点。
        /// </summary>
        internal static void ApplyTextEdge(TMP_Text label, bool on)
        {
            if (label == null) return;

            FontGuard.RestoreEdge(label);
        }

        internal static Color Normal
        {
            get
            {
                // Minimal：无底色块 —— 底图全透明，但仍 raycastTarget，点击热区尺寸不变。
                // Classic：统一暖炭黑底块（ThemeUi 唯一来源），与 ESC、设置页共用同一组数字。
                return ThemeUi.Minimal ? ThemeUi.Clear : ThemeUi.Tokens.PlateIdle;
            }
        }

        internal static Color Hover
        {
            get
            {
                // Minimal：选中态不靠换底色表达（改由文字下方横线表达），所以同样全透明。
                // Classic：悬停/选中提亮一档，色相不动。
                return ThemeUi.Minimal ? ThemeUi.Clear : ThemeUi.Tokens.PlateHover;
            }
        }

        internal static Color Border
        {
            get
            {
                // Minimal：无边框 —— Outline 的 effectColor 设成全透明，等于没有描边。
                return ThemeUi.Minimal ? ThemeUi.Clear : ThemeUi.Tokens.OutlineVariant;
            }
        }

        /// <summary>按悬停/选中状态取描边色：热态满亮，静息压到 62%。</summary>
        internal static Color BorderFor(bool hot)
        {
            return ThemeUi.Minimal ? ThemeUi.Clear : ((hot) ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant);
        }

        /// <summary>把按钮改造成 BaconTranslations 风格（幂等，只做一次）。</summary>
        internal static void Dress(Button button)
        {
            if (button == null) return;

            // 黑名单：公告面板这类"必须永远保持原版"的子树，主题一次都不碰。
            if (ThemeBlacklist.IsExcluded(button)) return;

            // Vanilla：原版不改变。把前两套主题可能写过的地方按快照还原，然后一笔都不写。
            if (!ThemeUi.Styled)
            {
                Undress(button);
                return;
            }

            // 接管外观之前先记原版快照，之后切回 Vanilla 就按这份逐项还原。
            CaptureNativeLook(button);

            var image = button.GetComponent<Image>();
            if (image == null)
            {
                image = button.gameObject.AddComponent<Image>();
            }
            // Classic：换成统一的圆角九宫格（与 ESC / 设置页 / 弹窗同一张贴图、同一半径）；
            // Minimal：无底板，保持无 sprite 的全透明热区。
            if (ThemeUi.Minimal)
            {
                image.sprite = null;
                image.type = Image.Type.Simple;
            }
            else
            {
                ThemeUi.ApplyRounded(image, RoundRadius.Md);
            }

            image.color = Normal;
            image.raycastTarget = true;
            button.targetGraphic = image;

            // 关键：ColorTint 过渡是把 Button.colors 的乘子再盖到 image.color 上，
            // 暗红(0.16)×暗红(0.16)=0.026，等于纯黑，所以之前底色"看不见"。
            // 这里关掉过渡，颜色完全由我们自己写 image.color 决定。
            button.transition = Selectable.Transition.None;

            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.selectedColor = Color.white;
            colors.pressedColor = Color.white;
            colors.disabledColor = ThemeUi.Tokens.OnSurfaceSecondary;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.1f;
            button.colors = colors;

            if (button.GetComponent<Outline>() == null)
            {
                var outline = button.gameObject.AddComponent<Outline>();
                outline.effectColor = Border;
                outline.effectDistance = new Vector2(ThemeUi.StrokeWidthHairline, -ThemeUi.StrokeWidthHairline);
                outline.useGraphicAlpha = true;
                // 记一笔：这层描边是本模组加的，切回 Vanilla 时要摘掉（原版没有它）。
                _addedOutline.Add(button);
                // 刚挂上的描边要让缓存重新抓一次，别让 DressAll 还拿着"这按钮没描边"的旧结论。
                MenuUi.ForgetOutline(button);
            }

            var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null)
            {
                label.color = Orange;
                label.alignment = TextAlignmentOptions.Center;
                label.enableWordWrapping = false;
                // 字距属于字形排布：原来的「Minimal 放宽字距」已废弃，这里只把它归位到原版值。
                FontGuard.RestoreSpacing(label);
            }

            var highlight = button.transform.Find("SelectionHighlight");
            if (highlight != null)
            {
                highlight.gameObject.SetActive(false);
            }

            // Minimal 主题的选中横线：这里先按「未选中」建好并隐藏，之后由 DressAll 每帧幂等刷新。
            RefreshUnderline(button, false, label);
        }

        /// <summary>
        /// 原生按钮的原版外观快照。三套主题共用同一套槽位，Vanilla 的「原版不改变」靠这份快照逐项写回实现：
        /// 只要还没被本模组接管过，就先记原值；接管过之后切回 Vanilla，就按原值还原。
        /// </summary>
        private sealed class NativeLook
        {
            internal bool ImageEnabled;
            internal Color ImageColor;
            internal Sprite ImageSprite;
            internal Image.Type ImageType;
            internal bool RaycastTarget;
            internal Graphic TargetGraphic;
            internal Selectable.Transition Transition;
            internal ColorBlock Colors;
            internal Color LabelColor;
            internal TextAlignmentOptions LabelAlignment;
            internal bool LabelWrap;
            internal bool HighlightActive;
        }

        private static readonly Dictionary<Button, NativeLook> _nativeLook = new Dictionary<Button, NativeLook>();

        // 已经做过「装饰层快照」的按钮：BeforeRender 每帧都会调 PrepareNative，
        // 不记一笔的话每帧都要 GetComponentsInChildren<Image> 一次（每次分配一个数组）。
        private static readonly HashSet<Button> _prepared = new HashSet<Button>();

        /// <summary>本模组自己挂上去的描边：切回 Vanilla 时要摘掉，原版没有这层 Outline。</summary>
        private static readonly HashSet<Button> _addedOutline = new HashSet<Button>();

        /// <summary>
        /// 原版按钮底下那些装饰性 Image（图标、花纹）也被我们关过：raycastTarget、enabled、activeSelf 三项
        /// 都是真写入，切回 Vanilla 必须一项不漏地还回去，否则原版按钮会缺图、会点不到。
        /// </summary>
        private struct DecorSnap
        {
            internal bool Raycast;
            internal bool Enabled;
            internal bool Active;
        }

        private static readonly Dictionary<Image, DecorSnap> _decor = new Dictionary<Image, DecorSnap>();

        /// <summary>装饰层快照：只记一次，谁先改谁先记，避免记到被改过的值。</summary>
        private static void SnapDecor(Image image)
        {
            if (image == null || _decor.ContainsKey(image)) return;
            var snap = new DecorSnap();
            snap.Raycast = image.raycastTarget;
            snap.Enabled = image.enabled;
            snap.Active = image.gameObject.activeSelf;
            _decor[image] = snap;
        }

        /// <summary>整套快照作废：菜单被场景重建后，旧对象全部失效，快照留着只会误伤新对象。</summary>
        internal static void ForgetAllNativeLook()
        {
            _nativeLook.Clear();
            _addedOutline.Clear();
            _decor.Clear();
            _prepared.Clear();
        }

        /// <summary>
        /// 外观快照的公共入口：任何要接管外观的路径（Dress / SuppressOriginalDecor / BeforeRender）
        /// 都必须先过这里。按钮自身的底图、过渡、颜色由 CaptureNativeLook 管，子树装饰 Image 由 SnapDecor 管。
        /// 黑名单子树（公告面板这类"永远原版"的）不记录也不改动。
        /// </summary>
        internal static void PrepareNative(Button button)
        {
            if (button == null) return;
            if (ThemeBlacklist.IsExcluded(button)) return;

            CaptureNativeLook(button);

            // 每帧（BeforeRender）都会走到这里：第一次做完整套快照，之后直接返回，避免每帧分配组件数组。
            if (!_prepared.Add(button)) return;

            var images = button.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                var img = images[i];
                if (img == null) continue;
                string name = img.name;
                if (name.StartsWith("LethalMenuUI", StringComparison.Ordinal)) continue;
                if (name.IndexOf("Underline", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                SnapDecor(img);
            }
        }

        /// <summary>接管外观之前先记一份原版快照（只记一次，之后主题切换都按这份还原）。</summary>
        private static void CaptureNativeLook(Button button)
        {
            if (button == null || _nativeLook.ContainsKey(button)) return;

            var look = new NativeLook();
            var image = button.GetComponent<Image>();
            if (image != null)
            {
                look.ImageEnabled = image.enabled;
                look.ImageColor = image.color;
                look.ImageSprite = image.sprite;
                look.ImageType = image.type;
                look.RaycastTarget = image.raycastTarget;
            }

            look.TargetGraphic = button.targetGraphic;
            look.Transition = button.transition;
            look.Colors = button.colors;

            var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null)
            {
                look.LabelColor = label.color;
                look.LabelAlignment = label.alignment;
                look.LabelWrap = label.enableWordWrapping;
            }

            var highlight = button.transform.Find("SelectionHighlight");
            look.HighlightActive = highlight != null && highlight.gameObject.activeSelf;

            _nativeLook[button] = look;
        }

        /// <summary>
        /// 还原到原版外观（Vanilla 专用，幂等）。写回的全部是快照值：底图开关与颜色、描边、过渡与 ColorBlock、
        /// 字色与对齐、原版选中高亮；本模组追加的 Outline 与选中横线一并撤掉。
        /// 布局、RectTransform、onClick、raycastTarget 尺寸一律不动 —— Vanilla 只关外观，不关功能。
        /// </summary>
        internal static void Undress(Button button)
        {
            if (button == null) return;

            NativeLook look;
            if (!_nativeLook.TryGetValue(button, out look) || look == null) return;

            var image = button.GetComponent<Image>();
            if (image != null)
            {
                image.enabled = look.ImageEnabled;
                image.color = look.ImageColor;
                image.sprite = look.ImageSprite;
                image.type = look.ImageType;
                image.raycastTarget = look.RaycastTarget;
            }

            if (look.TargetGraphic != null)
            {
                button.targetGraphic = look.TargetGraphic;
            }

            button.transition = look.Transition;
            button.colors = look.Colors;

            // 本模组加的描边摘掉；原版自带的描边一律不动（没被记录在 _addedOutline 里）。
            if (_addedOutline.Remove(button))
            {
                var outline = button.GetComponent<Outline>();
                if (outline != null) UnityEngine.Object.Destroy(outline);
                MenuUi.ForgetOutline(button);
            }

            var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null)
            {
                label.color = look.LabelColor;
                label.alignment = look.LabelAlignment;
                label.enableWordWrapping = look.LabelWrap;
            }

            var highlight = button.transform.Find("SelectionHighlight");
            if (highlight != null && highlight.gameObject.activeSelf != look.HighlightActive)
            {
                highlight.gameObject.SetActive(look.HighlightActive);
            }

            Image underline;
            if (Underlines.TryGetValue(button, out underline) && underline != null && underline.gameObject.activeSelf)
            {
                underline.gameObject.SetActive(false);
            }

            // 原版装饰层：我们关掉的那些图标/花纹 Image 全部按快照开回去。
            var images = button.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                var img = images[i];
                DecorSnap snap;
                if (img == null || !_decor.TryGetValue(img, out snap)) continue;
                if (img.raycastTarget != snap.Raycast) img.raycastTarget = snap.Raycast;
                if (img.enabled != snap.Enabled) img.enabled = snap.Enabled;
                if (img.gameObject.activeSelf != snap.Active) img.gameObject.SetActive(snap.Active);
            }
        }

        /// <summary>
        /// 单个按钮的底色/描边过渡状态。目标变化时从头走 160ms 的衰减曲线，
        /// 静止后 Running 归 false，每帧只剩两次目标比对，不产生网格重建。
        /// </summary>
        private sealed class PlateTween
        {
            internal Color From;
            internal Color To;
            internal Color BorderFrom;
            internal Color BorderTo;
            internal float Elapsed;
            internal bool Running;
        }

        /// <summary>按按钮实例 ID 记过渡状态；场景切换或回 Vanilla 时整表清掉。</summary>
        private static readonly Dictionary<int, PlateTween> _plates = new Dictionary<int, PlateTween>();

        /// <summary>
        /// 作废所有过渡状态：换按钮集合、场景重载、切回 Vanilla 时调用，
        /// 避免拿已销毁实例的旧颜色当起点。
        /// </summary>
        internal static void ClearPlates()
        {
            if (_plates.Count > 0) _plates.Clear();
            if (_underlineGrow.Count > 0) _underlineGrow.Clear();
        }

        /// <summary>
        /// 底色 + 描边按 miuix 的口径过渡：悬停/选中 160ms 衰减到位，不再瞬切。
        /// 每帧幂等调用即可；首次见到的按钮直接落位，避免刚进菜单时看到一段莫名其妙的颜色爬行。
        /// </summary>
        internal static void Tint(Button button, bool highlight)
        {
            if (button == null) return;
            if (ThemeBlacklist.IsExcluded(button)) return;

            // Vanilla：原版不改变 —— 底图颜色由原版自己刷（包括它自己的选中高亮），这里一笔都不写。
            if (!ThemeUi.Styled) return;

            var image = button.targetGraphic as Image;
            var outline = button.GetComponent<Outline>();

            Color wantPlate = highlight ? Hover : Normal;
            Color wantBorder = BorderFor(highlight);

            int id = button.GetInstanceID();
            PlateTween state;
            if (!_plates.TryGetValue(id, out state))
            {
                state = new PlateTween();
                state.From = wantPlate;
                state.To = wantPlate;
                state.BorderFrom = wantBorder;
                state.BorderTo = wantBorder;
                state.Elapsed = 0f;
                state.Running = false;
                _plates[id] = state;

                if (image != null && image.color != wantPlate) image.color = wantPlate;
                if (outline != null && outline.effectColor != wantBorder) outline.effectColor = wantBorder;
                return;
            }

            // 目标变了（悬停进出 / 选中切换 / 主题切换）：从当前实际颜色起步重新计时。
            if (state.To != wantPlate || state.BorderTo != wantBorder)
            {
                state.From = image != null ? image.color : state.To;
                state.To = wantPlate;
                state.BorderFrom = outline != null ? outline.effectColor : state.BorderTo;
                state.BorderTo = wantBorder;
                state.Elapsed = 0f;
                state.Running = true;
            }

            if (state.Running)
            {
                // 切场景后第一帧的 unscaledDeltaTime 可能很大，夹一下免得过渡直接跳完。
                state.Elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float raw = Mathf.Clamp01(state.Elapsed / UiMotion.HoverDuration);
                float eased = UiMotion.CurveValue(MotionCurve.StandardDecelerate, raw);
                if (image != null) image.color = UiMotion.LerpColor(state.From, state.To, eased);
                if (outline != null) outline.effectColor = UiMotion.LerpColor(state.BorderFrom, state.BorderTo, eased);
                if (raw >= 1f) state.Running = false;
                return;
            }

            // 静止态：只兜底被外部改写过的值（原版按钮状态机会周期性重刷底图颜色）。
            if (image != null && image.color != state.To) image.color = state.To;
            if (outline != null && outline.effectColor != state.BorderTo) outline.effectColor = state.BorderTo;
        }

        /// <summary>每个主菜单按钮对应一条选中横线（Minimal 主题用）。</summary>
        private static readonly Dictionary<Button, Image> Underlines = new Dictionary<Button, Image>();

        /// <summary>
        /// Minimal 选中横线的展开进度（0→1）：选中瞬间从文字中心向两侧长出，260ms 到位。
        /// 未选中时条目直接丢弃，下次选中重新开始，不留半截状态。
        /// </summary>
        private static readonly Dictionary<Button, float> _underlineGrow = new Dictionary<Button, float>();

        /// <summary>
        /// 取（或创建）按钮文字下方的横线。横线是按钮的子物体，raycastTarget=false，
        /// 既不接收点击、也不改按钮自身的 sizeDelta / anchoredPosition，所以布局与热区和原版完全一致。
        /// </summary>
        private static Image EnsureUnderline(Button button)
        {
            if (button == null) return null;

            Image existing;
            if (Underlines.TryGetValue(button, out existing) && existing != null)
            {
                return existing;
            }

            var go = new GameObject("LethalMenuUI.ThemeUnderline", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(button.transform, false);
            rt.SetAsLastSibling();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.localScale = Vector3.one;
            rt.sizeDelta = new Vector2(ThemeUi.Space8 + ThemeUi.Space7, ThemeUi.MenuUnderlineHeight);
            rt.anchoredPosition = new Vector2(0f, -(ThemeUi.Space5 + ThemeUi.Space1));

            var image = go.GetComponent<Image>();
            image.sprite = null;
            image.type = Image.Type.Simple;
            image.raycastTarget = false;
            image.color = ThemeUi.Accent;

            Underlines[button] = image;
            return image;
        }

        /// <summary>
        /// 刷新选中横线：Classic 主题下始终隐藏（原样保留「靠底色表达选中」），
        /// Minimal 主题下只有当前选中项显示，宽度跟着文字实测宽度走，纵向贴在文字下沿。
        /// 每帧幂等调用，切主题 / 换字号 / 换文案都能立即跟着变。
        /// </summary>
        internal static void RefreshUnderline(Button button, bool selected, TextMeshProUGUI label)
        {
            if (button == null) return;

            // 黑名单里的按钮连"选中横线"都不该生成：横线是主题的产物，公告要保持原版。
            if (ThemeBlacklist.IsExcluded(button)) return;

            if (!ThemeUi.Minimal)
            {
                Image hidden;
                if (Underlines.TryGetValue(button, out hidden) && hidden != null && hidden.gameObject.activeSelf)
                {
                    hidden.gameObject.SetActive(false);
                }
                // Classic 下横线不参与表现，进度一并清掉，免得切回 Minimal 时从半截宽度长出来。
                _underlineGrow.Remove(button);
                return;
            }

            Image underline = EnsureUnderline(button);
            if (underline == null) return;

            if (underline.gameObject.activeSelf != selected)
            {
                underline.gameObject.SetActive(selected);
            }

            if (!selected)
            {
                _underlineGrow.Remove(button);
                return;
            }

            float width = ThemeUi.Space8 + ThemeUi.Space7;
            float y = -(ThemeUi.Space5 + ThemeUi.Space1);
            if (label != null)
            {
                float pref = label.preferredWidth;
                if (!float.IsNaN(pref) && !float.IsInfinity(pref) && pref > 1f)
                {
                    // 比文字略长一点点，视觉上像「托住这一行字」，而不是一条游离的长线。
                    width = pref + ThemeUi.Space3 + ThemeUi.Space1;
                }

                float fontSize = label.fontSize > 0f ? label.fontSize : 20f;
                // 文字在按钮里垂直居中，字形下沿约在 -fontSize*0.375 处；
                // 横线紧贴其下并留一小段间隙，避免离文字太远。
                float textBottom = -(fontSize * 0.375f);
                y = textBottom - 2.6f - ThemeUi.MenuUnderlineHeight * 0.5f;
            }

            // 展开进度 0→1 走 260ms 衰减曲线。pivot 在中心，所以宽度增长看起来是
            // 「从文字中心向两侧推开」，这正是 miuix 底栏指示条的进入方式，而不是硬切一条线出来。
            float grow;
            if (!_underlineGrow.TryGetValue(button, out grow)) grow = 0f;
            grow = Mathf.Min(1f, grow + Mathf.Min(Time.unscaledDeltaTime, 0.05f) / UiMotion.SlideDuration);
            _underlineGrow[button] = grow;

            float eased = UiMotion.CurveValue(MotionCurve.StandardDecelerate, grow);
            float drawWidth = width * Mathf.Lerp(0.32f, 1f, eased);

            // 宽度和透明度一起进来：只宽度不透明度会在起点露出一个突兀的小方块。
            Color accent = ThemeUi.Accent;
            var drawColor = ThemeUi.WithAlpha(accent, accent.a * eased);
            if (underline.color != drawColor)
            {
                underline.color = drawColor;
            }

            var rt = underline.rectTransform;
            if (rt != null)
            {
                if (Mathf.Abs(rt.sizeDelta.x - drawWidth) > 0.2f
                    || Mathf.Abs(rt.sizeDelta.y - ThemeUi.MenuUnderlineHeight) > 0.01f)
                {
                    rt.sizeDelta = new Vector2(drawWidth, ThemeUi.MenuUnderlineHeight);
                }

                if (Mathf.Abs(rt.anchoredPosition.y - y) > 0.3f)
                {
                    rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
                }
            }
        }
    }

    /// <summary>
    /// 主菜单改造：左下角按钮改为底部居中、自上而下排列，并套用 BaconTranslations 样式。
    /// </summary>
    internal static class MenuUi
    {
        private static readonly string[] ButtonNames =
        {
            "HostButton", "JoinACrew", "StartLAN", "SettingsButton", "Credits", "QuitButton"
        };

        private static MenuManager _menu;
        private static int _menuCount;
        private static string _lastToggleHit = "-";
        /// <summary>
        /// 把所有根 Canvas（含未激活）整棵导出，一个 Canvas 一个文件。
        /// 主菜单/暂停菜单的 dump 只覆盖各自子树，右侧按键指引这类常驻 HUD 不在其中，
        /// 必须先看清它挂在哪、文字用什么组件与颜色，才能动手改。
        /// </summary>
        private static string DumpRootCanvases()
        {
            var sb = new System.Text.StringBuilder();
            int n = 0;
            try
            {
                var all = UnityEngine.Object.FindObjectsOfType<Canvas>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    var canvas = all[i];
                    if (canvas == null || !canvas.isRootCanvas)
                    {
                        continue;
                    }

                    n++;
                    string file = "canvas_" + n;
                    sb.Append("[").Append(n).Append("] ").Append(canvas.name).Append(" -> ").Append(file).Append(".txt; ");
                    try
                    {
                        UiDump.DumpTransform(canvas.transform, LethalMenuUIPlugin.DumpDir, file);
                    }
                    catch (Exception e)
                    {
                        sb.Append("导出失败(").Append(e.Message).Append("); ");
                    }
                }
            }
            catch (Exception e)
            {
                return "dumpcanvas 失败: " + e.Message;
            }

            return "根 Canvas 共 " + n + " 个。" + sb;
        }

        private static int _shotSeq;
        private static float _nextCmdPoll;
        private static string _cmdDir;
        private static string _cmdPath;

        /// <summary>cmd 通道文件路径：目录配置没变就复用同一个字符串，避免每 0.5s 重新拼路径。</summary>
        private static string CmdFilePath
        {
            get
            {
                string dir = LethalMenuUIPlugin.DumpDir;
                if (!string.Equals(dir, _cmdDir, System.StringComparison.Ordinal))
                {
                    _cmdDir = dir;
                    _cmdPath = System.IO.Path.Combine(dir, "cmd.txt");
                }

                return _cmdPath;
            }
        }
        private static float _nextScan;
        private static readonly List<Button> _buttons = new List<Button>();

        // 别的模组 Clone 出来塞进 MainButtons 的按钮（LethalConfig 之类），默认收起来，
        // 由 Quit 右边的小三角决定是否露出来。
        private static readonly List<Button> _extra = new List<Button>();
        private static Button _foldToggle;
        private static TextMeshProUGUI _foldGlyph;
        private static bool _expanded;
        private static string _glyphOpen;
        private static string _glyphClose;
        private static int _lastChildCount = -1;

        // 页面切换过渡：点按钮进了子页面后，按钮排不再"啪"地整块消失/弹出，
        // 而是随子面板的出现一起淡出、关面板后再淡入。
        private static CanvasGroup _menuGroup;
        private static float _menuAlpha = 1f;

        // 从下往上数的语义顺序：Host 在最上，Quit 在最下，Clone 出来的按钮垫底。
        private static readonly string[] OrderKeys =
        {
            "hostbutton", "joinacrew", "startlan", "settingsbutton", "credits", "quitbutton"
        };
        private static readonly HashSet<int> _dressed = new HashSet<int>();

        // ---- 每帧热点缓存 ----
        // Layout/DressAll/StripArrows 原来每帧对每个按钮都调 GetComponentsInChildren，
        // 每次调用都会 new 一个数组（6 个按钮 × 60 帧 ≈ 每秒 360 次分配外加一堆组件查找），
        // 主菜单挂着的时候这就是最脏的 GC 来源。这里在 Rebind 时清空、首次访问时抓一次就记住。
        private static readonly Dictionary<Button, RectTransform> _rectCache = new Dictionary<Button, RectTransform>();
        private static readonly Dictionary<Button, Image> _imageCache = new Dictionary<Button, Image>();
        private static readonly Dictionary<Button, CanvasGroup> _groupCache = new Dictionary<Button, CanvasGroup>();
        private static readonly Dictionary<Button, CanvasRenderer> _rendererCache = new Dictionary<Button, CanvasRenderer>();
        private static readonly Dictionary<Button, TextMeshProUGUI[]> _labelCache = new Dictionary<Button, TextMeshProUGUI[]>();
        // 按钮子树里的全部 Image（含装饰层）：BeforeRender 每帧都要过一遍，缓存数组避免每帧分配。
        private static readonly Dictionary<Button, Image[]> _decorCache = new Dictionary<Button, Image[]>();

        // 描边同理：主题重活每 0.25 秒会对每个按钮取一次 Outline，走的是原生组件查找（每次都要过一遍组件表）。
        // 抓到就记住，Rebind 时清空。
        private static readonly Dictionary<Button, Outline> _outlineCache = new Dictionary<Button, Outline>();

        // 按钮列置顶排序的节流闸：记住上次排过的画布 + 下次允许再扫的时刻。
        private static Canvas _orderedCanvas;
        private static float _nextCanvasOrder;

        // 场上画布的排序值快照。公告置顶和按钮列置顶都要回答「谁比我高」，
        // 原先两条路径各扫一次 FindObjectsOfType<Canvas>()，0.25 秒的心跳下等于每秒扫四五次全场。
        // 现在扫一次存下来给两边共用，0.5 秒更新一轮——层级高低变化本来就很慢。
        private static readonly List<Canvas> _peerCanvases = new List<Canvas>(48);
        private static float _peerScanNext;
        private static bool _peerScanReady;
        private static readonly Dictionary<Button, Vector2> _fittedSize = new Dictionary<Button, Vector2>();
        private static readonly Dictionary<Button, string> _rawText = new Dictionary<Button, string>();

        // 自定义文字接管前，按钮原本的文字。用户把配置清空时要靠它把原版文字还回去。
        private static readonly Dictionary<Button, string> _origText = new Dictionary<Button, string>();

        // 按钮 → 它的文本配置项。Rebind 时算一次，之后每帧只查表，不再每帧 ToLowerInvariant 分配字符串。
        private static readonly Dictionary<Button, BepInEx.Configuration.ConfigEntry<string>> _textEntries =
            new Dictionary<Button, BepInEx.Configuration.ConfigEntry<string>>();
        private static readonly Dictionary<Button, bool> _tinted = new Dictionary<Button, bool>();
        private static readonly TextMeshProUGUI[] _noLabels = new TextMeshProUGUI[0];
        private static float _nextRestack;
        // ==== 脏标记（性能优化）====
        // Layout/DressAll/StripArrows/ApplyTextOverrides 都是幂等写，原先每帧无条件跑一遍；
        // 现在只在主题切换、选中项变化、上浮/重排动画进行中，或距上次重刷超过 HeavyRefreshInterval 时执行。
        internal const float HeavyRefreshInterval = 0.25f;
        private static bool _themeDirty = true;
        private static float _nextHeavyRefresh;
        private static GameObject _lastSelected;
        internal static long HeavyRuns;

        /// <summary>DressAll 实际执行次数（性能探针用，只增不减）。</summary>
        internal static long DressRuns;

        /// <summary>主题切换时由插件调用，让主菜单在下一帧立刻重刷。</summary>
        // 重绑按钮集合后强制把整列重新置顶一次（不靠定时轮询）。
        /// <summary>主题切换时由插件调用，让界面在下一帧立刻按新主题重刷。</summary>
        internal static void MarkThemeDirty() { _themeDirty = true; }

        private static bool _forceRestack;
        private static float _fittedFont = -1f;
        private static readonly HashSet<TextMeshProUGUI> _fitLogged = new HashSet<TextMeshProUGUI>();
        private static Canvas _canvasRoot;

        // ---- 打开动画 ----
        // 在淡入之外再叠一层"从下方抬上来"的错落位移，纯视觉、不参与命中。
        // _animStart 为负数表示动画已结束，此时 OpenRise 第一行就返回 0，稳定后零开销。
        private static float _animStart = -99f;
        private static float _animDur = 0.2f;
        private static bool _fadeShown;
        private const float AnimRise = 14f;
        private const float AnimStagger = 0.022f;

        private static bool _ticked;

        internal static IEnumerator Loop()
        {
            while (true)
            {
                Tick();
                yield return null;
            }
        }
        internal static void Tick()
        {
            if (!_ticked)
            {
                _ticked = true;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] Tick 首帧 layout=" + LethalMenuUIPlugin.CfgLayout.Value);
                if (LethalMenuUIPlugin.CfgDumpUi.Value)
                {
                    try
                    {
                        System.IO.Directory.CreateDirectory(LethalMenuUIPlugin.DumpDir);
                        System.IO.File.WriteAllText(
                            System.IO.Path.Combine(LethalMenuUIPlugin.DumpDir, "diag_tick.txt"),
                            "menu_tick_first_frame time=" + Time.unscaledTime.ToString("F2"));
                    }
                    catch (System.Exception e)
                    {
                        LethalMenuUIPlugin.L.LogError("[LethalMenuUI] 写 diag_tick 失败: " + e);
                    }
                }
            }

            // 调试命令通道已移到 Runner 每帧统一轮询（EscUi/游戏内场景也要能用 esc:open 等指令，
            // 不能只在主菜单场景的 MenuUi.Tick 里轮询）。

            // Vanilla：原版不改变 —— 布局、文字、着色、公告置顶、淡入动画一律不执行，
            // 只把前两套主题可能留下的改动按快照还回原版。闸门必须放在 PollCmd 之后，
            // 否则 Vanilla 下连 theme:classic 都下发不进来，切回不去。
            if (ThemeUi.Vanilla)
            {
                RevertVanilla();
                PurgeDeadSnapshots();
                return;
            }
            _vanillaReverted = false;

            // 公告置顶不受"主菜单按钮布局"开关影响，单独一个配置项控制。
            AnnounceTopTick();

            if (!LethalMenuUIPlugin.CfgLayout.Value) return;

            // 扫描闸门只看时间戳，不能写成「_menu == null || 到期」：
            // 进游戏后场景里没有 MenuManager，_menu 长期是假 null，那个短路会让
            // 全场 FindObjectsOfType<MenuManager>() 每帧都跑一遍（实测白白烧掉 1.27ms/帧）。
            // 菜单消失时扫描周期自动缩到 1 秒，重新回到主菜单最多等 1 秒就接管回来。
            if (Time.unscaledTime >= _nextScan)
            {
                // 手上已经握着活着的 MenuManager 时，全场枚举可以放到 3 秒一次：
                // 这套对象只在进出主菜单时才变，1 秒一次纯属白扫。
                bool menuAlive = _menu != null && _menu.menuButtons != null && _menu.menuButtons.activeInHierarchy;
                _nextScan = Time.unscaledTime + (menuAlive ? 3f : 1f);
                // 场上可能同时挂着一套隐藏的 MenuManager（DontDestroyOnLoad 常驻的那份），
                // FindObjectOfType 抓到它的话所有改造都做在看不见的按钮上。优先挑真正显示着的那个。
                MenuManager found = null;
                var all = UnityEngine.Object.FindObjectsOfType<MenuManager>();
                _menuCount = all != null ? all.Length : 0;
                if (all != null)
                {
                    foreach (var mm in all)
                    {
                        if (mm == null) continue;
                        if (mm.menuButtons != null && mm.menuButtons.gameObject.activeSelf)
                        {
                            found = mm;
                            break;
                        }
                    }
                    if (found == null)
                    {
                        foreach (var mm in all)
                        {
                            if (mm != null && mm.menuButtons != null) { found = mm; break; }
                        }
                    }
                }
                if (found != _menu)
                {
                    _menu = found;
                    Rebind();
                }
            }

            if (_menu == null || _menu.menuButtons == null) return;

            // 别的模组（比如 BaconMemory）会在进主菜单后往 MainButtons 里插自己的按钮，
            // 插入时机晚于首次 Rebind，结果它留在原地压住 Credits。子物体数量一变就重新绑定。
            if (_menu.menuButtons.transform.childCount != _lastChildCount) Rebind();

            // 点 Host / Join a crew / Settings 之后，原版会打开独立面板（房间设置、房间列表、按键设置）。
            // 原版布局下菜单缩在左下角、面板铺在右侧，井水不犯河水；我们把按钮搬到屏幕正中还置了顶，
            // 就会糊在这些面板上面，面板上的输入框和按钮全点不动。所以子面板一开就让路，关掉再回来。
            // 让路改成淡出而不是瞬隐：原版子页面本身是淡入出现的，按钮瞬隐会在中间留出一段空档。
            if (SubPageOpen())
            {
                FadeTick(false);
                MaybeDiag();
                return;
            }
            if (!_menu.menuButtons.activeSelf)
            {
                _menu.menuButtons.SetActive(true);
                // 重新露面：位移动画的起点就从这一帧算，免得先原样闪一帧再抬上来。
                _animStart = Time.unscaledTime;
                _fadeShown = true;
            }

            if (!_menu.menuButtons.activeInHierarchy) return;

            // ==== 脏标记驱动的重活闸门 ====
            GameObject menuSelNow = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            bool menuSelChanged = !ReferenceEquals(menuSelNow, _lastSelected);
            if (menuSelChanged) _lastSelected = menuSelNow;

            float menuNow = Time.unscaledTime;
            bool menuAnimating = _animStart >= 0f || _forceRestack || menuNow < _nextRestack;
            bool menuHeavy = _themeDirty || menuSelChanged || menuAnimating || menuNow >= _nextHeavyRefresh;
            if (menuHeavy)
            {
                HeavyRuns++;
                Layout();
                DressAll();
                StripArrows();
                ApplyTextOverrides();
                _themeDirty = false;
                _nextHeavyRefresh = menuNow + HeavyRefreshInterval;
            }
            else
            {
                // 折叠小三角的点击检测必须保持每帧响应，单独留在这里（Layout 里也会调一次，两者互斥）。
                PollToggleClick();
            }

            FadeTick(true);

            MaybeDiag();
        }

        /// <summary>
        /// Vanilla 专用还原（幂等）：把本模组改过的东西按快照逐项还回原版。
        /// 顺序有讲究 —— 先摘掉自己造的东西（折叠小三角、按钮画布、公告置顶抬升），
        /// 再还几何与文字排版，最后外观交给 BaconStyle.Undress（它自己有独立快照）。
        /// 只在「从非 Vanilla 切到 Vanilla」的那一帧真干活，之后每帧进来只是一次布尔判断。
        /// </summary>
        private static void RevertVanilla()
        {
            if (_vanillaReverted) return;
            _vanillaReverted = true;

            // 1) 折叠小三角是本模组新建的物体，原版根本没有，藏起来。
            if (_foldToggle != null && _foldToggle.gameObject.activeSelf) _foldToggle.gameObject.SetActive(false);

            // 2) 公告面板被抬过的排序、被挪过的位置与缩放，一并还回去。
            RestoreCanvasOrder();

            // 3) 按钮几何：anchor / pivot / 尺寸 / 位置四件套。
            foreach (var kv in _nativeRects)
            {
                if (kv.Key == null) continue;
                kv.Value.Apply(RectOf(kv.Key));
            }

            // 4) 文字排版：文字框锚点尺寸、对齐、换行、溢出、字号、顶点渐变。
            foreach (var kv in _nativeText)
            {
                if (kv.Key == null) continue;
                kv.Value.Apply(kv.Key);
            }

            // 5) 文字本身：把剥掉箭头前缀之前的原文（"> Host"）写回去。
            foreach (var kv in _nativeLabels)
            {
                var button = kv.Key;
                var want = kv.Value;
                if (button == null || string.IsNullOrEmpty(want)) continue;
                var labels = LabelsOf(button);
                foreach (var l in labels)
                {
                    if (l != null && l.text != want) l.text = want;
                }
            }

            // 6) 按钮容器的嵌套画布：原版没有就整个摘掉，本来有就把参数照抄回去。
            if (_buttonCanvas != null)
            {
                var canvasGo = _buttonCanvas.gameObject;
                var raycaster = canvasGo.GetComponent<GraphicRaycaster>();
                if (!_nativeCanvasHad)
                {
                    UnityEngine.Object.Destroy(_buttonCanvas);
                    if (raycaster != null && !_nativeRaycasterHad) UnityEngine.Object.Destroy(raycaster);
                }
                else
                {
                    _buttonCanvas.overrideSorting = _nativeOverride;
                    _buttonCanvas.sortingOrder = _nativeOrder;
                    _buttonCanvas.additionalShaderChannels = _nativeChannels;
                    if (raycaster != null && !_nativeRaycasterHad) UnityEngine.Object.Destroy(raycaster);
                }
                _buttonCanvas = null;
            }

            // 7) 淡入淡出可能把整列压成半透明，还原时直接拉回不透明。
            if (_menu != null && _menu.menuButtons != null)
            {
                var group = _menu.menuButtons.GetComponent<CanvasGroup>();
                if (group != null && group.alpha < 1f) group.alpha = 1f;
            }

            // 8) 外观（底图、描边、字色、选中高亮、选中横线、原版装饰）由 DressAll 统一走 Undress。
            DressAll();

            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 已切回 Vanilla：布局/文字/画布/外观全部还原为原版。");
        }

        /// <summary>
        /// Vanilla 期间不做扫描，如果这中间菜单被场景重建过，快照里全是已销毁对象的空引用。
        /// 一发现按钮死掉就整套清空，切回 Classic 时按新对象重新抄原版基准，免得拿旧值糟蹋新对象。
        /// </summary>
        private static void PurgeDeadSnapshots()
        {
            bool dead = _menu == null;
            if (!dead)
            {
                for (int i = 0; i < _buttons.Count; i++)
                {
                    if (_buttons[i] == null) { dead = true; break; }
                }
            }
            if (!dead) return;

            _nativeRects.Clear();
            _nativeText.Clear();
            _nativeLabels.Clear();
            _origText.Clear();
            _rawText.Clear();
            _buttons.Clear();
            _menu = null;
            _themeDirty = true;
            _vanillaReverted = true;
            BaconStyle.ForgetAllNativeLook();
        }

        private static float _nextDiag;
        private static int _diagCount;
        private static bool _shot;

        // ---- 公告置顶 ----
        // 主菜单一进来游戏会弹自己的公告（NewsPanel：Welcome to Version XX + Continue）。
        // 它是 MenuContainer 的子节点，别的模组（比如 MoreCompany 的水印）往往在自己的 Canvas 上
        // 且层级更高，于是水印就压着公告。这里做两件事：
        //   1) 同层内把公告挪到最后一个兄弟，保证它压住本画布里的主菜单按钮与模组按钮；
        //   2) 抬升本画布的 sortingOrder 超过场景里其它画布，压过别家水印。
        // 公告关掉后把 sortingOrder 还原，不长期改别的模组观感。
        private static GameObject _newsPanel;
        private static float _nextAnnounce;
        private static Canvas _liftedCanvas;
        private static int _liftedOrder;
        private static bool _lifted;

        // 按钮列自己的嵌套画布：只靠 sibling 顺序抢层级，会被"每 0.25 秒重新置顶一次"的公告、
        // 别家模组的画布轮流压回来，点击落点也跟着变。给它一个独立 sortingOrder 才是稳定解。
        private static Canvas _buttonCanvas;
        private const int ButtonCanvasBaseOrder = 100;

        // ==== Vanilla 原版快照 ====
        // Vanilla 的定义是「本模组一行都不写」。可布局、文字排版、画布排序都是真被改过的，
        // 所以动手之前先把原版值抄下来，切回 Vanilla 时按这份逐项还原。
        // 快照只在「还没被本模组接管过」时记一次，之后主题来回切换都按同一份基准还原。
        private struct NativeRect
        {
            internal Vector2 AnchorMin;
            internal Vector2 AnchorMax;
            internal Vector2 Pivot;
            internal Vector2 SizeDelta;
            internal Vector2 Position;

            internal static NativeRect Of(RectTransform rect)
            {
                var snap = new NativeRect();
                if (rect == null) return snap;
                snap.AnchorMin = rect.anchorMin;
                snap.AnchorMax = rect.anchorMax;
                snap.Pivot = rect.pivot;
                snap.SizeDelta = rect.sizeDelta;
                snap.Position = rect.anchoredPosition;
                return snap;
            }

            internal void Apply(RectTransform rect)
            {
                if (rect == null) return;
                rect.anchorMin = AnchorMin;
                rect.anchorMax = AnchorMax;
                rect.pivot = Pivot;
                rect.sizeDelta = SizeDelta;
                rect.anchoredPosition = Position;
            }
        }

        private struct NativeText
        {
            internal Vector2 AnchorMin;
            internal Vector2 AnchorMax;
            internal Vector2 Pivot;
            internal Vector2 SizeDelta;
            internal Vector2 Position;
            internal TextAlignmentOptions Align;
            internal bool Wrap;
            internal TextOverflowModes Overflow;
            internal float FontSize;
            internal bool AutoSize;
            internal bool VertexGradient;

            internal static NativeText Of(TextMeshProUGUI label)
            {
                var snap = new NativeText();
                if (label == null) return snap;
                var rect = label.rectTransform;
                if (rect != null)
                {
                    snap.AnchorMin = rect.anchorMin;
                    snap.AnchorMax = rect.anchorMax;
                    snap.Pivot = rect.pivot;
                    snap.SizeDelta = rect.sizeDelta;
                    snap.Position = rect.anchoredPosition;
                }
                snap.Align = label.alignment;
                snap.Wrap = label.enableWordWrapping;
                snap.Overflow = label.overflowMode;
                snap.FontSize = label.fontSize;
                snap.AutoSize = label.enableAutoSizing;
                snap.VertexGradient = label.enableVertexGradient;
                return snap;
            }

            internal void Apply(TextMeshProUGUI label)
            {
                if (label == null) return;
                var rect = label.rectTransform;
                if (rect != null)
                {
                    rect.anchorMin = AnchorMin;
                    rect.anchorMax = AnchorMax;
                    rect.pivot = Pivot;
                    rect.sizeDelta = SizeDelta;
                    rect.anchoredPosition = Position;
                }
                label.alignment = Align;
                label.enableWordWrapping = Wrap;
                label.overflowMode = Overflow;
                label.enableAutoSizing = AutoSize;
                label.fontSize = FontSize;
                label.enableVertexGradient = VertexGradient;
            }
        }

        private static readonly Dictionary<Button, NativeRect> _nativeRects = new Dictionary<Button, NativeRect>();
        private static readonly Dictionary<TextMeshProUGUI, NativeText> _nativeText = new Dictionary<TextMeshProUGUI, NativeText>();

        /// <summary>剥离箭头前缀之前的原文，Vanilla 要连着 "&gt; " 一起还回去。</summary>
        private static readonly Dictionary<Button, string> _nativeLabels = new Dictionary<Button, string>();

        // 按钮容器的嵌套画布同样是本模组挂上去的，Vanilla 要摘干净：原本有没有 Canvas、
        // 原来的 overrideSorting / sortingOrder / 着色通道、有没有自带 Raycaster，全按快照办。
        private static bool _nativeCanvasHad;
        private static bool _nativeOverride;
        private static int _nativeOrder;
        private static AdditionalCanvasShaderChannels _nativeChannels;
        private static bool _nativeRaycasterHad;
        private static bool _vanillaReverted = true;

        // 公告面板被挪开前的原始位置/缩放，面板关掉或不再重叠时要还回去。
        private static RectTransform _newsRect;
        private static Vector2 _newsOrigPos;
        private static Vector3 _newsOrigScale = Vector3.one;
        private static bool _newsAdjusted;

        private static readonly Vector3[] _corners = new Vector3[4];

        private static void AnnounceTopTick()
        {
            // 按钮列的置顶画布与公告开关无关：主菜单一进来就得保证这排按钮点得动。
            // 放在节流最前面，公告关掉时也照常跟场上最高画布对齐。
            if (Time.unscaledTime < _nextAnnounce) return;
            _nextAnnounce = Time.unscaledTime + 0.25f;
            SyncButtonCanvasOrder();

            // 「显示公告」现在是一个按钮（[Debug] 分区）：点一次投一次请求，这里消费掉并显示一次公告。
            // 它不再是常开的开关，所以不参与下面那个置顶开关的判断。
            bool clicked = NewsForce.HasPending;

            // 公告面板已在主题黑名单（ThemeBlacklist）里：Classic / Minimal 下所有主题着色入口
            // （Dress / Tint / RefreshUnderline / DressAll / DressExtra）都会跳过 NewsPanel 整棵子树，
            // 因此这里不再对公告配色做任何补救——不快照、不回写，配色归游戏原版自己管。
            ThemeBlacklist.LogOnce();


            // 置顶逻辑关了、也没有按钮请求，就什么都不做，彻底不碰别的模组的层级。
            if (!LethalMenuUIPlugin.CfgAnnounceTop.Value && !clicked) return;

            if (_newsPanel == null && !ResolveNewsPanel()) return;

            if (clicked) ShowNewsOnce();

            if (!LethalMenuUIPlugin.CfgAnnounceTop.Value) return;

            if (!_newsPanel.activeInHierarchy)
            {
                RestoreCanvasOrder();
                return;
            }

            var t = _newsPanel.transform;
            if (t.parent != null && t.GetSiblingIndex() != t.parent.childCount - 1) t.SetAsLastSibling();

            LiftCanvas();
            // 公告刚被提到最后一个兄弟，按钮列这一瞬间反而被它压住了。
            // 以前没人把按钮提回来，于是两边每 0.25 秒互抢一次：视觉上闪，射线上点击落点也在两套界面之间跳。
            RestackButtons();
            ClampNewsPanel();
        }

        /// <summary>
        /// 按钮点一次，公告显示一次。
        /// 面板已经显示着的时候先关再开，让原生面板的 OnEnable 重放一遍（滚动归位、淡入照旧），
        /// 于是"点了几次"和"出现几次"能一一对上，而不是点了看不出反应。
        /// 重开之前先把上次为了避开按钮列挪过的位置/缩放还原，否则连着点会越挪越高。
        /// </summary>
        private static void ShowNewsOnce()
        {
            if (!NewsForce.TakePending()) return;
            if (_newsPanel == null) return;

            if (_newsAdjusted) RestoreNewsTransform();
            if (_newsPanel.activeSelf) _newsPanel.SetActive(false);
            _newsPanel.SetActive(true);
            NewsForce.NoteShown();
        }

        /// <summary>
        /// 把主菜单按钮容器重新提到同级末尾。和公告置顶必须在同一次调用里完成，
        /// 否则调用方各自置顶会在两次节流之间来回翻面。
        /// </summary>
        private static void RestackButtons()
        {
            if (_menu == null || _menu.menuButtons == null) return;
            var holder = _menu.menuButtons.transform;
            if (holder.parent != null && holder.GetSiblingIndex() != holder.parent.childCount - 1) holder.SetAsLastSibling();
        }

        /// <summary>
        /// 给主菜单按钮容器挂一个嵌套 Canvas 并强制 overrideSorting。
        /// 同画布内的兄弟顺序、别家模组自己建的画布、公告面板与半透明遮罩，靠 sibling 抢不稳定；
        /// 让这列按钮拥有独立 sortingOrder 后，渲染与射线命中都稳定排在它们之上。
        /// </summary>
        private static Canvas EnsureTopCanvas()
        {
            if (_menu == null || _menu.menuButtons == null) return null;
            var go = _menu.menuButtons;

            if (_buttonCanvas != null && _buttonCanvas.gameObject == go) return _buttonCanvas;

            var parentCanvas = go.GetComponentInParent<Canvas>();
            if (parentCanvas == null) return null;

            var cv = go.GetComponent<Canvas>();
            bool firstTouch = _buttonCanvas == null;
            if (cv == null)
            {
                // 原版这个容器没有 Canvas：记下「本来没有」，切回 Vanilla 时整个摘掉。
                if (firstTouch) _nativeCanvasHad = false;
                cv = go.AddComponent<Canvas>();
            }
            else if (firstTouch)
            {
                // 容器本来就有 Canvas（别的模组挂的）：只记原状态，还原时照抄。
                _nativeCanvasHad = true;
                _nativeOverride = cv.overrideSorting;
                _nativeOrder = cv.sortingOrder;
                _nativeChannels = cv.additionalShaderChannels;
            }

            // 关键时刻：Graphic 是按"最近的祖先 Canvas"注册进 GraphicRegistry 的。
            // 这个容器一旦自带 Canvas，里面的按钮就归新画布管了，父级那个 GraphicRaycaster
            // 再也查不到它们 —— 不补一个自己的 Raycaster，按钮会整体点不动。
            if (firstTouch)
            {
                var existed = go.GetComponent<GraphicRaycaster>();
                _nativeRaycasterHad = existed != null;
                if (existed == null) go.AddComponent<GraphicRaycaster>();
            }
            else if (go.GetComponent<GraphicRaycaster>() == null)
            {
                go.AddComponent<GraphicRaycaster>();
            }

            // TextMeshPro 依赖 uv1 通道，新建画布默认不带，不抄一遍父画布的通道文字会花。
            cv.additionalShaderChannels = parentCanvas.additionalShaderChannels | AdditionalCanvasShaderChannels.TexCoord1;
            if (!cv.overrideSorting) cv.overrideSorting = true;
            if (cv.sortingOrder < ButtonCanvasBaseOrder) cv.sortingOrder = ButtonCanvasBaseOrder;

            // 通道改过之后已有的 TMP 顶点缓存可能还是旧格式，重刷一遍，只在这一刻付一次代价。
            foreach (var tmp in go.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (tmp != null) tmp.SetVerticesDirty();
            }

            _buttonCanvas = cv;
            return cv;
        }

        /// <summary>把场上所有可能压住"我们"的画布收进快照，0.5 秒一轮，两条置顶路径共用。</summary>
        private static void ScanPeerCanvases()
        {
            if (_peerScanReady && Time.unscaledTime < _peerScanNext) return;
            _peerScanNext = Time.unscaledTime + 0.5f;
            _peerScanReady = true;
            _peerCanvases.Clear();
            var all = UnityEngine.Object.FindObjectsOfType<Canvas>();
            if (all == null) return;
            for (int i = 0; i < all.Length; i++)
            {
                var c = all[i];
                if (c == null || !c.isActiveAndEnabled) continue;
                // 根画布之间才比价；子画布只有显式 overrideSorting 时才可能压住别人。
                if (!c.isRootCanvas && !c.overrideSorting) continue;
                _peerCanvases.Add(c);
            }
        }

        /// <summary>按钮列排序值：永远比场上最高的 root 画布再高 10，低了点击和显示都会被别家压住。</summary>
        private static void SyncButtonCanvasOrder()
        {
            var cv = EnsureTopCanvas();
            if (cv == null) return;

            // 这个函数跟着公告的 0.25 秒心跳走。谁比谁高这件事变得很慢，0.5 秒一轮足够；
            // 但画布刚建出来（或换了一份）必须立刻排一次，所以用"上次排过的画布"做闸门，而不是单纯按时间。
            if (cv == _orderedCanvas && Time.unscaledTime < _nextCanvasOrder) return;
            _nextCanvasOrder = Time.unscaledTime + 0.5f;
            _orderedCanvas = cv;

            ScanPeerCanvases();
            int highest = int.MinValue;
            for (int i = 0; i < _peerCanvases.Count; i++)
            {
                var c = _peerCanvases[i];
                if (c == null || c == cv || !c.isRootCanvas) continue;   // 嵌套画布不参与比价，否则自己跟自己抬价
                if (c.sortingOrder > highest) highest = c.sortingOrder;
            }

            int want = highest == int.MinValue
                ? ButtonCanvasBaseOrder
                : Mathf.Clamp(highest + 10, ButtonCanvasBaseOrder, 3000);
            if (cv.sortingOrder != want) cv.sortingOrder = want;
        }

        /// <summary>RectTransform 的屏幕矩形（左下角 + 宽高），和 ScreenBox 同一套换算，只是给判断用。</summary>
        private static Rect ScreenRectOf(RectTransform rect)
        {
            if (rect == null) return new Rect(0f, 0f, 0f, 0f);
            var canvas = rect.GetComponentInParent<Canvas>();
            var cam = canvas != null && canvas.rootCanvas != null ? canvas.rootCanvas.worldCamera : null;
            rect.GetWorldCorners(_corners);
            Vector3 bl = RectTransformUtility.WorldToScreenPoint(cam, _corners[0]);
            Vector3 tr = RectTransformUtility.WorldToScreenPoint(cam, _corners[2]);
            return Rect.MinMaxRect(bl.x, bl.y, tr.x, tr.y);
        }

        /// <summary>整列主菜单按钮的屏幕并集矩形。</summary>
        private static Rect ButtonsScreenRect()
        {
            bool has = false;
            float xMin = 0f, yMin = 0f, xMax = 0f, yMax = 0f;
            foreach (var button in _buttons)
            {
                if (button == null || !button.gameObject.activeInHierarchy) continue;
                var rect = RectOf(button);
                if (rect == null) continue;
                var r = ScreenRectOf(rect);
                if (r.width <= 0f || r.height <= 0f) continue;
                if (!has)
                {
                    xMin = r.xMin; yMin = r.yMin; xMax = r.xMax; yMax = r.yMax;
                    has = true;
                }
                else
                {
                    if (r.xMin < xMin) xMin = r.xMin;
                    if (r.yMin < yMin) yMin = r.yMin;
                    if (r.xMax > xMax) xMax = r.xMax;
                    if (r.yMax > yMax) yMax = r.yMax;
                }
            }
            return has ? Rect.MinMaxRect(xMin, yMin, xMax, yMax) : new Rect(0f, 0f, 0f, 0f);
        }

        /// <summary>
        /// 公告面板与按钮列在屏幕上叠在一起时，把公告往上挪；顶到屏幕上沿还塞不下就整体缩小。
        /// 只动位置和缩放、不关显示，也不改别家模组的东西；不再重叠或面板关掉时原样还原。
        /// </summary>
        private static void ClampNewsPanel()
        {
            if (_newsPanel == null) return;
            var rt = _newsPanel.transform as RectTransform;
            if (rt == null) return;

            if (_newsRect != rt)
            {
                _newsRect = rt;
                _newsOrigPos = rt.anchoredPosition;
                _newsOrigScale = rt.localScale;
                _newsAdjusted = false;
            }

            var news = ScreenRectOf(rt);
            var btns = ButtonsScreenRect();
            if (news.width <= 0f || news.height <= 0f || btns.width <= 0f || btns.height <= 0f) return;

            // 铺满整屏的容器（公告本体是它的子节点）不能挪：挪它等于把整块 UI 顶出屏幕，
            // 这种情况只靠按钮画布的 sortingOrder 压住，不动几何。
            if (news.height >= Screen.height * 0.8f) return;

            bool overlap = news.yMin < btns.yMax && btns.yMin < news.yMax
                           && news.xMin < btns.xMax && btns.xMin < news.xMax;
            if (!overlap)
            {
                if (_newsAdjusted) RestoreNewsTransform();
                return;
            }

            float scaleFactor = 1f;
            var canvas = rt.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.scaleFactor > 0.01f) scaleFactor = canvas.scaleFactor;

            float shiftY = (btns.yMax - news.yMin + 8f) / scaleFactor;        // 需要往上挪的本地位
            float room = Mathf.Max(0f, Screen.height - news.yMax) / scaleFactor; // 上方还剩多少本地位
            float useShift = Mathf.Min(shiftY, room);

            var target = _newsOrigPos + new Vector2(0f, useShift);
            if (Vector2.Distance(rt.anchoredPosition, target) > 0.5f) rt.anchoredPosition = target;

            float remain = shiftY - useShift;
            if (remain > 1f)
            {
                // 上方空间不够，按剩余重叠高度等比缩小，下限 0.55（再小公告就读不清了）。
                float fit = Mathf.Clamp((news.height - remain * scaleFactor) / news.height, 0.55f, 1f);
                var sc = new Vector3(_newsOrigScale.x * fit, _newsOrigScale.y * fit, _newsOrigScale.z);
                if ((rt.localScale - sc).sqrMagnitude > 0.0001f) rt.localScale = sc;
            }
            else if ((rt.localScale - _newsOrigScale).sqrMagnitude > 0.0001f)
            {
                rt.localScale = _newsOrigScale;
            }

            _newsAdjusted = true;
        }

        /// <summary>把公告面板挪过的位置和缩放还回去。</summary>
        private static void RestoreNewsTransform()
        {
            if (_newsRect != null)
            {
                if (Vector2.Distance(_newsRect.anchoredPosition, _newsOrigPos) > 0.5f) _newsRect.anchoredPosition = _newsOrigPos;
                if ((_newsRect.localScale - _newsOrigScale).sqrMagnitude > 0.0001f) _newsRect.localScale = _newsOrigScale;
            }
            _newsAdjusted = false;
        }

        /// <summary>诊断用：把公告面板当前的外观摊平，验证两套主题下每个图形的实际颜色。</summary>
        internal static string DumpNewsState()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== 公告面板外观 ===");
            sb.AppendLine("time=" + Time.unscaledTime.ToString("F1")
                          + " theme=" + (ThemeUi.CurrentName)
                          + " announceTop=" + LethalMenuUIPlugin.CfgAnnounceTop.Value);
            if (_newsPanel == null && !ResolveNewsPanel())
            {
                sb.AppendLine("NewsPanel 未找到（主菜单可能还没建好）。");
                sb.AppendLine(NewsForce.DumpState());
                return sb.ToString();
            }

            sb.AppendLine("panel=" + _newsPanel.name
                          + " activeSelf=" + _newsPanel.activeSelf
                          + " activeInHierarchy=" + _newsPanel.activeInHierarchy
                          + " sibling=" + _newsPanel.transform.GetSiblingIndex()
                          + "/" + (_newsPanel.transform.parent != null ? _newsPanel.transform.parent.childCount : 0));
            var canvas = _newsPanel.GetComponentInParent<Canvas>();
            if (canvas != null) sb.AppendLine("canvas=" + canvas.name + " sortingOrder=" + canvas.sortingOrder);

            var imgs = _newsPanel.GetComponentsInChildren<Image>(true);
            sb.AppendLine("-- Image (" + imgs.Length + ") --");
            for (int i = 0; i < imgs.Length; i++)
            {
                var im = imgs[i];
                var rt = im.transform as RectTransform;
                sb.AppendLine(string.Format("{0}  color=({1:F3},{2:F3},{3:F3},{4:F3})  size={5}x{6}  raycast={7}",
                    NewsPathOf(im.transform), im.color.r, im.color.g, im.color.b, im.color.a,
                    rt != null ? Mathf.RoundToInt(rt.rect.width) : 0,
                    rt != null ? Mathf.RoundToInt(rt.rect.height) : 0,
                    im.raycastTarget));
            }

            var texts = _newsPanel.GetComponentsInChildren<TMP_Text>(true);
            var scrolls = _newsPanel.GetComponentsInChildren<ScrollRect>(true);
            sb.AppendLine("-- ScrollRect (" + scrolls.Length + ") --");
            for (int i = 0; i < scrolls.Length; i++)
            {
                var sr = scrolls[i];
                var vpr = sr.viewport != null ? sr.viewport.rect : new Rect();
                var ctr = sr.content != null ? sr.content.rect : new Rect();
                sb.AppendLine(string.Format("{0}  viewportH={1:F0} contentH={2:F0} normY={3:F3} vertical={4} scrollable={5}",
                    NewsPathOf(sr.transform), vpr.height, ctr.height,
                    sr.verticalNormalizedPosition, sr.vertical, ctr.height > vpr.height + 1f));
            }

            // 层级与位置：公告自己的屏幕矩形，证明换肤没动过 RectTransform，公告也没被按钮列压住。
            var newsRt = _newsPanel.transform as RectTransform;
            if (newsRt != null)
            {
                var corners = new Vector3[4];
                newsRt.GetWorldCorners(corners);
                sb.AppendLine(string.Format("newsScreen=({0:F0},{1:F0})-({2:F0},{3:F0})  pos=({4:F1},{5:F1}) scale=({6:F3},{7:F3})",
                    corners[0].x, corners[0].y, corners[2].x, corners[2].y,
                    newsRt.anchoredPosition.x, newsRt.anchoredPosition.y,
                    newsRt.localScale.x, newsRt.localScale.y));
            }

            sb.AppendLine("-- Canvas 排序（公告自己往上数） --");
            var newsCanvases = _newsPanel.GetComponentsInParent<Canvas>(true);
            for (int i = 0; i < newsCanvases.Length; i++)
            {
                sb.AppendLine(newsCanvases[i].name + " sortingOrder=" + newsCanvases[i].sortingOrder
                              + " overrideSorting=" + newsCanvases[i].overrideSorting);
            }

            sb.AppendLine("-- TMP_Text (" + texts.Length + ") --");
            for (int i = 0; i < texts.Length; i++)
            {
                var tx = texts[i];
                sb.AppendLine(string.Format("{0}  color=({1:F3},{2:F3},{3:F3},{4:F3})  text={5}",
                    NewsPathOf(tx.transform), tx.color.r, tx.color.g, tx.color.b, tx.color.a,
                    string.IsNullOrEmpty(tx.text) ? "<空>" : tx.text.Replace("\n", " / ")));
            }

            var outs = _newsPanel.GetComponentsInChildren<Outline>(true);
            sb.AppendLine("-- Outline (" + outs.Length + ") --");
            for (int i = 0; i < outs.Length; i++)
            {
                var o = outs[i];
                sb.AppendLine(string.Format("{0}  effect=({1:F3},{2:F3},{3:F3},{4:F3})",
                    NewsPathOf(o.transform), o.effectColor.r, o.effectColor.g, o.effectColor.b, o.effectColor.a));
            }

            sb.AppendLine(NewsForce.DumpState());
            return sb.ToString();
        }

        private static string NewsPathOf(Transform t)
        {
            if (t == null) return "<null>";
            var sb = new System.Text.StringBuilder(t.name);
            var cur = t.parent;
            while (cur != null && cur != _newsPanel.transform)
            {
                sb.Insert(0, cur.name + "/");
                cur = cur.parent;
            }

            return sb.ToString();
        }

        /// <summary>从 MenuManager 上把公告面板（NewsPanel）找出来并缓存，找不到返回 false。</summary>
        /// <summary>
        /// 公告面板此刻能不能显示：主菜单已经建好，公告面板也找得到。
        /// 定时显示公告的计时器只在这种时候走表，避免在主菜单之外空转、把请求堆在队列里，
        /// 回头一进主菜单就连续弹好几次。
        /// </summary>
        internal static bool NewsReady
        {
            get { return _menu != null && (_newsPanel != null || ResolveNewsPanel()); }
        }

        private static bool ResolveNewsPanel()
        {
            if (_newsPanel != null) return true;
            if (_menu == null) return false;
            if (_subPages.Count == 0) CacheSubPages();
            for (int i = 0; i < _subPages.Count; i++)
            {
                if (_subPages[i].Key != "NewsPanel") continue;
                _newsPanel = _subPages[i].Value;
                break;
            }
            return _newsPanel != null;
        }

        private static void LiftCanvas()
        {
            var canvas = _menu != null ? _menu.GetComponentInParent<Canvas>() : null;
            if (canvas == null) return;
            var root = canvas.rootCanvas != null ? canvas.rootCanvas : canvas;

            // 只跟"别的画布"比高低，同一画布内的子 Canvas 不参与，否则会自己跟自己抬价。
            // 画布清单走共享快照，不再自己扫一遍全场。
            ScanPeerCanvases();
            int highest = int.MinValue;
            for (int i = 0; i < _peerCanvases.Count; i++)
            {
                var c = _peerCanvases[i];
                if (c == null || c == root) continue;
                if (c.rootCanvas == root) continue;
                if (c.sortingOrder > highest) highest = c.sortingOrder;
            }
            if (highest == int.MinValue) return;

            if (!_lifted || _liftedCanvas != root)
            {
                _liftedOrder = root.sortingOrder;
                _liftedCanvas = root;
                _lifted = true;
            }

            int want = highest + 1;
            if (root.sortingOrder < want) root.sortingOrder = want;
        }

        private static void RestoreCanvasOrder()
        {
            // 公告关了或不再需要置顶时，把它被挪的位置/缩放也一并还回去。
            if (_newsAdjusted) RestoreNewsTransform();
            if (!_lifted || _liftedCanvas == null) return;
            if (_liftedCanvas.sortingOrder != _liftedOrder) _liftedCanvas.sortingOrder = _liftedOrder;
            _lifted = false;
            _liftedCanvas = null;
        }

        /// <summary>
        /// 诊断转储的节流闸。Diag 里会 ForceUpdateCanvases + 拼几十行字符串 + 落盘，
        /// 原来每 2 秒跑一次，常驻主菜单时等于周期性强制重建整个画布，正是"打开动画一顿一顿"的黑手。
        /// 现在头几次照旧密集（调位置时靠它核对坐标），之后降到 30 秒一次。
        /// </summary>
        private static void MaybeDiag()
        {
            if (Time.unscaledTime < _nextDiag) return;

            _diagCount++;
            _nextDiag = Time.unscaledTime + (_diagCount <= 5 ? 2f : 30f);
            Diag();
        }

        /// <summary>把一个 RectTransform 换算成屏幕左下角坐标 + 尺寸，方便外部按坐标点它。</summary>
        private static string ScreenBox(RectTransform rect)
        {
            if (rect == null) return "scr=-";
            var canvas = rect.GetComponentInParent<Canvas>();
            var cam = canvas != null && canvas.rootCanvas != null ? canvas.rootCanvas.worldCamera : null;
            Vector3 bl = RectTransformUtility.WorldToScreenPoint(cam, rect.TransformPoint(new Vector3(rect.rect.xMin, rect.rect.yMin)));
            Vector3 tr = RectTransformUtility.WorldToScreenPoint(cam, rect.TransformPoint(new Vector3(rect.rect.xMax, rect.rect.yMax)));
            return "scr=" + (int)bl.x + "," + (int)bl.y + " " + (int)(tr.x - bl.x) + "x" + (int)(tr.y - bl.y);
        }

        /// <summary>把当前按钮坐标写到文件，绕过日志过滤，便于外部核对改造是否生效。</summary>
        private static void Diag()
        {
            // 调试转储只在 DumpUiTree 打开时才跑，发布环境不落任何文件。
            if (!LethalMenuUIPlugin.CfgDumpUi.Value) return;

            try
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("time=" + Time.unscaledTime.ToString("F2"));
                sb.AppendLine("menu=" + (_menu != null) + " buttons=" + _buttons.Count + " offsetX=" + CenterOffset().ToString("F2") + " screen=" + Screen.width + "x" + Screen.height);
                sb.AppendLine("sub=" + SubPageOpen() + " menus=" + _menuCount + " frame=" + Time.frameCount);
                sb.AppendLine("ext=" + _extOpen + " panel=" + _extPanel);
                if (_buttons.Count > 0 && _buttons[0] != null)
                {
                    var root = _buttons[0].transform.root;
                    var cv = _buttons[0].GetComponentInParent<Canvas>();
                    sb.AppendLine("  root=" + root.name + " canvas=" + (cv != null ? cv.name : "-") + " canvasOn=" + (cv != null && cv.isActiveAndEnabled) + " btnWorld=" + _buttons[0].transform.position.ToString());
                    sb.AppendLine("  forceSelf=" + _menu.menuButtons.activeSelf + " forceInHier=" + _menu.menuButtons.activeInHierarchy);
                }
                sb.AppendLine("hitLast=" + _lastToggleHit);
                sb.AppendLine("extraCount=" + _extra.Count + " expanded=" + _expanded + " toggle=" + (_foldToggle != null && _foldToggle.gameObject.activeSelf));
                if (_menu != null && _menu.menuButtons != null)
                {
                    var mb = _menu.menuButtons.gameObject;
                    sb.AppendLine("holder menuButtons=" + mb.name + " self=" + mb.activeSelf + " inHier=" + mb.activeInHierarchy
                        + " parent=" + (mb.transform.parent != null ? mb.transform.parent.name + "(self=" + mb.transform.parent.gameObject.activeSelf + ")" : "-")
                        + " menuGO=" + _menu.gameObject.name + " menuInHier=" + _menu.gameObject.activeInHierarchy
                        + " scene=" + _menu.gameObject.scene.name + " id=" + _menu.GetInstanceID());
                }
                if (_menu != null && _subPages.Count == 0) CacheSubPages();
                foreach (var pair in _subPages)
                {
                    var go = pair.Value;
                    sb.AppendLine("  panel " + pair.Key + "=" + (go != null && go.activeInHierarchy) + (SubPageBlocking.Contains(pair.Key) ? " (blocking)" : ""));
                }
                foreach (var b in _extra)
                {
                    if (b == null) { sb.AppendLine("  extra <null>"); continue; }
                    var r2e = (RectTransform)b.transform;
                    sb.AppendLine("  extra " + b.name + " active=" + b.gameObject.activeInHierarchy + " pos=" + r2e.anchoredPosition.ToString() + " size=" + r2e.sizeDelta.ToString() + " " + ScreenBox(r2e));
                }
                if (_foldToggle != null)
                {
                    var r2t = (RectTransform)_foldToggle.transform;
                    sb.AppendLine("  toggle active=" + _foldToggle.gameObject.activeInHierarchy + " pos=" + r2t.anchoredPosition.ToString() + " size=" + r2t.sizeDelta.ToString() + " " + ScreenBox(r2t));
                }
                foreach (var b in _buttons)
                {
                    if (b == null) { sb.AppendLine("  <null>"); continue; }
                    var r = b.GetComponent<RectTransform>();
                    var label = b.GetComponentInChildren<TextMeshProUGUI>(true);
                    sb.AppendLine("  " + b.name
                        + " active=" + b.gameObject.activeInHierarchy
                        + " parent=" + (r != null && r.parent != null ? r.parent.name : "-")
                        + " pos=" + (r != null ? r.anchoredPosition.ToString() : "-")
                        + " anchor=" + (r != null ? r.anchorMin.ToString() : "-")
                        + " size=" + (r != null ? r.sizeDelta.ToString() : "-")
                        + " labelSize=" + (label != null ? label.rectTransform.sizeDelta.ToString() : "-")
                        + " fs=" + (label != null ? label.fontSize.ToString("F1") : "-")
                        + " text=" + (label != null ? label.text : "-"));
                }
                foreach (var b in _buttons)
                {
                    if (b == null) continue;
                    var img = b.GetComponent<UnityEngine.UI.Image>();
                    if (img != null) sb.AppendLine("  color " + b.name + "=" + img.color);
                }

                // 屏幕上到底看不看得见，anchoredPosition 是说不清的：容器可能带遮罩裁掉、同级 UI 可能盖住、
                // 兄弟顺序决定谁在上层。这里把每个按钮的真实屏幕矩形、层级顺序和容器遮罩一次性记下来。
                try
                {
                    Canvas.ForceUpdateCanvases();
                    var holder = _menu != null && _menu.menuButtons != null ? _menu.menuButtons.transform as RectTransform : null;
                    if (holder != null)
                    {
                        sb.AppendLine("holder=" + holder.name + " rect=" + holder.rect
                            + " masked=" + (holder.GetComponent<UnityEngine.UI.RectMask2D>() != null || holder.GetComponent<UnityEngine.UI.Mask>() != null)
                            + " children=" + holder.childCount);
                    }
                    var canvas = _menu != null ? _menu.GetComponentInParent<Canvas>() : null;
                    if (canvas != null)
                    {
                        var cr = canvas.rootCanvas.transform as RectTransform;
                        sb.AppendLine("canvas scale=" + canvas.scaleFactor.ToString("F2") + " rect=" + (cr != null ? cr.rect.ToString() : "-"));
                    }
                    var corners = new Vector3[4];
                    Camera cam = canvas != null ? canvas.worldCamera : null;
                    foreach (var b in _buttons)
                    {
                        if (b == null) continue;
                        var r = b.GetComponent<RectTransform>();
                        if (r == null) continue;
                        r.GetWorldCorners(corners);
                        var lo = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
                        var hi = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
                        var cg = b.GetComponent<CanvasGroup>();
                        var cr2 = b.GetComponent<CanvasRenderer>();
                        var img2 = b.GetComponent<UnityEngine.UI.Image>();
                        var lb = b.GetComponentInChildren<TextMeshProUGUI>(true);
                        sb.AppendLine("  screen " + b.name
                            + " x=" + lo.x.ToString("F0") + ".." + hi.x.ToString("F0")
                            + " y=" + lo.y.ToString("F0") + ".." + hi.y.ToString("F0")
                            + " sibling=" + r.GetSiblingIndex() + "/" + (r.parent != null ? r.parent.childCount : 0)
                            + " scale=" + r.lossyScale.ToString()
                            + " alpha=" + (cr2 != null ? cr2.GetAlpha().ToString("F2") : "-")
                            + " cg=" + (cg != null ? cg.alpha.ToString("F2") : "null")
                            + " imgOn=" + (img2 != null ? (img2.enabled + "@" + img2.color.ToString()) : "-")
                            + " lblCol=" + (lb != null ? lb.color.ToString() : "-")
                            + " lblOn=" + (lb != null ? lb.enabled.ToString() : "-")
                            + " lblText=" + (lb != null ? lb.text : "-"));
                        var allLabels = b.GetComponentsInChildren<TextMeshProUGUI>(true);
                        var detail = new System.Text.StringBuilder("  labels " + b.name + " n=" + allLabels.Length + " ");
                        foreach (var l in allLabels)
                        {
                            string face = "-";
                            if (l.fontMaterial != null && l.fontMaterial.HasProperty("_FaceColor"))
                                face = l.fontMaterial.GetColor("_FaceColor").ToString();
                            detail.Append("[" + l.name + " col=" + l.color + " grad=" + l.enableVertexGradient + " face=" + face + " en=" + l.enabled + "] ");
                        }
                        sb.AppendLine(detail.ToString());
                    }

                    // 把 MainButtons 子树里所有有颜色的可见 Graphic 全列出来，
                    // 用来找出"多出来的那个橙色块"到底是谁。
                    // 用射线在屏幕左中下几个高度打点，直接问"这里到底压着谁"。
                    var gr2 = canvas != null ? canvas.rootCanvas.GetComponent<GraphicRaycaster>() : null;
                    if (gr2 != null)
                    {
                        var es = EventSystem.current;
                        foreach (var frac in new[] { 0.10f, 0.14f, 0.18f, 0.22f })
                        {
                            var ped = new PointerEventData(es)
                            {
                                position = new Vector2(Screen.width * 0.5f, Screen.height * frac)
                            };
                            var hits2 = new List<RaycastResult>();
                            gr2.Raycast(ped, hits2);
                            sb.AppendLine("ray h=" + frac.ToString("F2") + " n=" + hits2.Count);
                            int k2 = 0;
                            foreach (var h2 in hits2)
                            {
                                if (k2++ >= 8) break;
                                sb.AppendLine("    hit " + PathOf(h2.gameObject.transform) + " depth=" + h2.depth);
                            }
                        }
                    }

                    var holderRt = canvas != null ? canvas.rootCanvas.transform as RectTransform : null;
                    if (holderRt != null)
                    {
                        int dumped = 0;
                        foreach (var g in holderRt.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                        {
                            if (g == null || dumped >= 70) break;
                            var gc = g.color;
                            if (gc.a < 0.05f) continue;
                            var gr = g.rectTransform;
                            gr.GetWorldCorners(corners);
                            var glo = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
                            var ghi = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
                            sb.AppendLine("  gfx " + PathOf(g.transform)
                                + " t=" + g.GetType().Name
                                + " col=" + gc
                                + " en=" + g.enabled
                                + " act=" + g.gameObject.activeInHierarchy
                                + " x=" + glo.x.ToString("F0") + ".." + ghi.x.ToString("F0")
                                + " y=" + glo.y.ToString("F0") + ".." + ghi.y.ToString("F0"));
                            dumped++;
                        }
                    }
                }
                catch (Exception e)
                {
                    ThemeUi.LogIfChanged("[LethalMenuUI] 主菜单渲染前钩子异常已被兜住：" + e.GetType().Name);
                }
                System.IO.File.WriteAllText(System.IO.Path.Combine(LethalMenuUIPlugin.DumpDir, "diag_menu.txt"), sb.ToString());

                DumpOverlaps();

                if (!_shot)
                {
                    _shot = true;
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(LethalMenuUIPlugin.DumpDir, "shot_menu.png"));
                }
            }
            catch (System.Exception e)
            {
                LethalMenuUIPlugin.L.LogError("[LethalMenuUI] Diag 失败: " + e);
            }
        }

        /// <summary>
        /// 按钮排的淡入淡出。整块挂在容器自己的 CanvasGroup 上，子按钮各自的 alpha 照旧由 Layout 拉满，
        /// 两者相乘，所以不影响原来"Host 卡在 alpha=0 看不见"的修复。
        /// 淡到完全透明才真正 SetActive(false)，否则透明按钮还会吃鼠标射线，把子面板底部的按钮挡住。
        /// </summary>
        private static void FadeTick(bool show)
        {
            var go = _menu != null && _menu.menuButtons != null ? _menu.menuButtons : null;
            if (go == null) return;

            if (_menuGroup == null || _menuGroup.gameObject != go)
            {
                _menuGroup = go.GetComponent<CanvasGroup>();
                if (_menuGroup == null) _menuGroup = go.AddComponent<CanvasGroup>();
                _menuAlpha = _menuGroup.alpha;
            }

            float fadeIn = LethalMenuUIPlugin.CfgFade != null ? LethalMenuUIPlugin.CfgFade.Value : 0f;
            float fadeOut = LethalMenuUIPlugin.CfgFadeOut != null ? LethalMenuUIPlugin.CfgFadeOut.Value : 0f;
            // 淡出和淡入分开配：进子页面时子页面是同时出现的，淡出拖得越久，两套界面糊在一起的时间越长；
            // 返回时子页面已经先关掉了，淡入再慢也不会重叠，所以这里的时长可以分开调。
            float dur = show ? fadeIn : fadeOut;
            float target = show ? 1f : 0f;

            // 打开动画的时长跟淡入绑在一起（略短一点，让位移先收住），配置改淡入时长动画跟着走。
            _animDur = Mathf.Max(0.16f, fadeIn * 1.35f);

            if (dur <= 0.001f) _menuAlpha = target;
            else _menuAlpha = Mathf.MoveTowards(_menuAlpha, target, Time.unscaledDeltaTime / dur);

            if (Mathf.Abs(_menuGroup.alpha - _menuAlpha) > 0.001f) _menuGroup.alpha = _menuAlpha;

            // 每次从"藏"翻到"显"都重新起一次错落上浮，子页面返回时也不会生硬。
            if (show && !_fadeShown) _animStart = Time.unscaledTime;
            _fadeShown = show;

            // 半透明状态不该再抢点击，否则淡出过程中还能误点到已经"看不见"的按钮。
            bool clickable = show && _menuAlpha > 0.5f;
            if (_menuGroup.blocksRaycasts != clickable) _menuGroup.blocksRaycasts = clickable;
            if (_menuGroup.interactable != clickable) _menuGroup.interactable = clickable;

            if (!show && _menuAlpha <= 0.001f)
            {
                // 藏干净了就把动画状态清掉，下次出现重新开始，别让残留进度直接跳到位。
                _animStart = -99f;
                if (go.activeSelf) go.SetActive(false);
            }
        }

        private static void Rebind()
        {
            _themeDirty = true;
            _lastSelected = null;
            _buttons.Clear();
            _extra.Clear();
            _dressed.Clear();

            // 换了按钮集合，所有按按钮做键的缓存都得丢，否则会对着已经不在列里的按钮读旧数据。
            _rectCache.Clear();
            _imageCache.Clear();
            _groupCache.Clear();
            _rendererCache.Clear();
            _labelCache.Clear();
            _decorCache.Clear();
            _fittedSize.Clear();
            _rawText.Clear();
            _tinted.Clear();
            // 按钮集合换了：过渡状态的起点颜色全部作废，下一帧按新实例重新落位。
            BaconStyle.ClearPlates();
            _outlineCache.Clear();
            // 排除名单的判定缓存也挂在实例上，换了按钮集合就得重算。
            ThemeBlacklist.InvalidateCache();
            // 克隆按钮的外观快照按实例记账：场景重载后旧实例已经销毁，那几条要清掉；
            // 还活着的按钮不能清，否则「原版长什么样」就丢了，切回 Classic 只能靠兜底配色。
            RemoveDeadExtraLooks();
            _canvasRoot = null;

            if (_menu == null || _menu.menuButtons == null) return;

            var root = _menu.menuButtons.transform;

            // 子物体里有两类按钮：原版自己那 6 个，以及别的模组（LethalConfig 之类）Clone 出来塞进来的。
            // 原生按钮照旧排在中间那一竖列；克隆按钮不进主列，改由 Quit 右边的小三角控制显隐。
            foreach (Transform child in root)
            {
                // 小三角是自己造的，别把自己也当成菜单按钮收进去。
                if (child.name.StartsWith("LethalMenuUI", StringComparison.OrdinalIgnoreCase)) continue;

                var button = child.GetComponent<Button>();
                if (button == null) continue;

                if (IsNativeButton(child.name)) _buttons.Add(button);
                else _extra.Add(button);
            }

            // 顺序必须稳定：Layout 是拿列表下标算纵向位置的，而 SetAsLastSibling 每帧都在改
            // sibling 下标，直接按层级顺序排会让整列按钮每轮翻个面（Host 跑到中间去）。
            // 这里按名字固定成"Host 最上、Quit 最下"。
            var ordered = new List<Button>(_buttons.Count);
            foreach (var key in OrderKeys)
            {
                foreach (var b in _buttons)
                {
                    if (b == null || ordered.Contains(b)) continue;
                    if (b.name.ToLowerInvariant().StartsWith(key)) ordered.Add(b);
                }
            }
            foreach (var b in _buttons)
            {
                if (b != null && !ordered.Contains(b)) ordered.Add(b);
            }
            _buttons.Clear();
            _buttons.AddRange(ordered);

            // 克隆按钮的先后也固定下来，免得每次重绑顺序乱跳。
            _extra.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            if (_extra.Count == 0) _expanded = false;

            // 按钮 → 文本配置项，绑一次用到底。克隆出来的按钮不在这张表里，文字不会被改。
            _textEntries.Clear();
            foreach (var b in _buttons)
            {
                if (b == null) continue;
                var e = TextEntryFor(b.name);
                if (e != null) _textEntries[b] = e;
            }

            _lastChildCount = root.childCount;
            LethalMenuUIPlugin.L.LogInfo($"[LethalMenuUI] 主菜单按钮已绑定 {_buttons.Count} 个，克隆按钮 {_extra.Count} 个");
            LogExtraIdentity();

            // 普通 Update 里改颜色会被原版的 LateUpdate 再改回去（Host 专用黑色），
            // 只有渲染前这一刻写才不会被覆盖。
            Canvas.willRenderCanvases -= BeforeRender;
            Canvas.willRenderCanvases += BeforeRender;

            // Host 的文字原版另有处理（材质被乘成黑色，改顶点色也压不住），
            // 干脆自己叠一层同字号文字，把原文字藏起来，绕开它。
            foreach (var b in _buttons)
            {
                string n = b.name.ToLowerInvariant();
                if (n.Contains("host") && !n.Contains("lan")) EnsureOwnLabel(b);
            }

            // 场景重载后 MenuManager 可能换了一个实例，本机缓存的子面板表还指着旧对象（已是假 null），
            // 而 CacheSubPages 只在表为空时才重建 —— 表不清就会永久停在"没有任何子面板开着"，
            // 于是打开主机设置/房间列表时按钮不让路，直接跟原版面板叠在一起。
            _subPages.Clear();
            _newsPanel = null;
            _newsRect = null;
            _newsAdjusted = false;
            _buttonCanvas = null;
            _forceRestack = true;
            EnsureTopCanvas();
            SyncButtonCanvasOrder();
        }

        private static TextMeshProUGUI _ownHostLabel;
        private static TextMeshProUGUI _hostSourceLabel;

        // Host 自建文字独占一份材质：不碰字体默认材质，避免刷面色时连累其它文字。
        private static Material _ownHostMaterial;

        private static string PathOf(Transform t)
        {
            var sb = new System.Text.StringBuilder(t.name);
            var p = t.parent;
            int guard = 0;
            while (p != null && guard++ < 6)
            {
                sb.Insert(0, p.name + "/");
                p = p.parent;
            }
            return sb.ToString();
        }

        /// <summary>
        /// Vanilla：把主菜单 Host 的文字交回原版那一层。原版那层会自己写渐变配色，
        /// 本模组只在 Classic / Minimal 下才用自己的替身接管，Vanilla 一律不许留痕迹。
        /// </summary>
        private static void RestoreOwnLabel()
        {
            if (_hostSourceLabel != null && !_hostSourceLabel.enabled)
            {
                _hostSourceLabel.enabled = true;
            }

            if (_ownHostLabel != null && _ownHostLabel.gameObject.activeSelf)
            {
                _ownHostLabel.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 找一个「兄弟按钮」的文字标签当排版模板。主菜单那几个按钮是同一批 Prefab，
        /// 它们的文字才是用户眼里的基准样式；Host 那层不要抄自己原来的（原版给它单独调过容器）。
        /// </summary>
        private static TMP_Text FindSiblingMenuLabel(Button host, TMP_Text self)
        {
            if (host == null) return null;
            var parent = host.transform.parent;
            if (parent == null) return null;

            var buttons = parent.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                var b = buttons[i];
                if (b == null || b == host) continue;
                var labels = b.GetComponentsInChildren<TextMeshProUGUI>(true);
                for (int j = 0; j < labels.Length; j++)
                {
                    var l = labels[j];
                    if (l == null || l == self) continue;
                    if (l.name == "LethalMenuUIHostLabel") continue;
                    if (string.IsNullOrEmpty(l.text)) continue;
                    return l;
                }
            }

            return null;
        }

        private static TextMeshProUGUI EnsureOwnLabel(Button host)
        {
            // Vanilla：原版不改变 —— 不做 Host 文字替换，原版那层文字（含它自己的渐变配色）原样显示。
            if (ThemeUi.Vanilla)
            {
                RestoreOwnLabel();
                return null;
            }

            if (_ownHostLabel != null)
            {
                if (!_ownHostLabel.gameObject.activeSelf)
                {
                    _ownHostLabel.gameObject.SetActive(true);
                }

                if (_hostSourceLabel != null && _hostSourceLabel.enabled)
                {
                    _hostSourceLabel.enabled = false;
                }

                return _ownHostLabel;
            }

            TextMeshProUGUI src = null;
            foreach (var candidate in host.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (candidate == _ownHostLabel) continue;
                src = candidate;
                break;
            }
            if (src == null) return null;
            _hostSourceLabel = src;

            // 关键：不能再挂在原标签的父级（原版是 "Text Area" 那种带偏移的容器）上，
            // 也不能照抄原标签的 rect —— 原版 Host 文字的 rect 本身就偏左，
            // 抄过来就会得到"第一个按钮文字不居中"。这里直接挂到按钮本体，锚点/轴心全居中。
            var go = new GameObject("LethalMenuUIHostLabel", typeof(RectTransform));
            go.transform.SetParent(host.transform, false);
            var rt = (RectTransform)go.transform;
            var center = new Vector2(0.5f, 0.5f);
            rt.anchorMin = center;
            rt.anchorMax = center;
            rt.pivot = center;
            rt.anchoredPosition = Vector2.zero;

            var hostRect = host.GetComponent<RectTransform>();
            float hostWidth = hostRect != null && hostRect.rect.width > 1f ? hostRect.rect.width : 240f;
            float hostHeight = hostRect != null && hostRect.rect.height > 1f ? hostRect.rect.height : 28f;
            rt.sizeDelta = new Vector2(Mathf.Max(10f, hostWidth - 12f), hostHeight);

            var tmp = go.AddComponent<TextMeshProUGUI>();

            // 关键修复：自建这层以前只抄 font / fontSize / alignment，其余排版属性全是 TMP 默认值，
            // 于是同一个菜单里第一项字更细、字距更紧、基线偏低 —— 兄弟按钮的标签是带着原版字重、
            // 字距、行距、margin 和 SDF 描边外扩的，这一层一条都没继承。
            // 现在改成「以兄弟按钮的标签为模板整体克隆」，模板拿不到才退回原标签 src。
            var template = FindSiblingMenuLabel(host, src);
            var from = template != null ? template : src;

            if (from.font != null) tmp.font = from.font;
            tmp.fontStyle = from.fontStyle;
            tmp.fontSize = from.fontSize;
            tmp.characterSpacing = from.characterSpacing;
            tmp.wordSpacing = from.wordSpacing;
            tmp.lineSpacing = from.lineSpacing;
            tmp.margin = from.margin;
            // 描边不跟随模板：模板带着原版 SDF 外扩，中文字形压上去会发粗发虚。
            // 整排按钮在 PaintLabels 里统一压到 0，这里也直接给 0，免得第一帧闪一下粗字。
            tmp.outlineWidth = 0f;
            tmp.outlineColor = from.outlineColor;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            tmp.text = src.text;

            // 克隆完立刻登记进 FontGuard 的豁免名单：这层字是 LethalMenuUI 自己造的，属性已经是目标值，
            // 再让 RestoreStyle / RestoreSpacing / RestoreEdge 按快照掰一遍，只会把它掰回 TMP 默认值。
            FontGuard.Exempt(tmp);

            // 一次性诊断：把「模板」和「原标签」的字形参数都打出来，
            // 以后若还有肉眼能看出的差异，看这一行就知道差在哪个属性上，不必再猜。
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] HostClone template=" + (template != null ? template.name : "<none>")
                                   + " font=" + (from.font != null ? from.font.name : "null")
                                   + " size=" + from.fontSize.ToString("F2")
                                   + " style=" + from.fontStyle
                                   + " cspace=" + from.characterSpacing.ToString("F2")
                                   + " wspace=" + from.wordSpacing.ToString("F2")
                                   + " lspace=" + from.lineSpacing.ToString("F2")
                                   + " margin=" + from.margin
                                   + " outline=" + from.outlineWidth.ToString("F3")
                                   + " srcsize=" + src.fontSize.ToString("F2")
                                   + " srcoutline=" + src.outlineWidth.ToString("F3"));

            // Host 颜色和旁边按钮不一致的真正原因在这一行下面：
            // 自建这层文字默认继承字体材质，而那套材质的面色（_FaceColor）被原版调成了偏黄的值，
            // 于是同样的橙字乘上去就比旁边按钮更黄更暗。这里给 Host 一份独占材质并把面色刷白，
            // 让它和其余按钮一样「白底材质 × 纯顶点色」，颜色只由一个变量决定。
            try
            {
                var srcMat = from.fontSharedMaterial != null ? from.fontSharedMaterial : tmp.fontSharedMaterial;
                if (srcMat != null)
                {
                    _ownHostMaterial = new Material(srcMat);
                    _ownHostMaterial.name = "LethalMenuUIHostLabelMat";
                    if (_ownHostMaterial.HasProperty("_FaceColor"))
                    {
                        _ownHostMaterial.SetColor("_FaceColor", Color.white);
                    }
                    tmp.fontSharedMaterial = _ownHostMaterial;
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] Host 独立材质创建失败: " + e.Message);
            }

            tmp.enableVertexGradient = false;
            tmp.color = HostLabelColor();
            rt.SetAsLastSibling();

            src.enabled = false;
            _ownHostLabel = tmp;
            return tmp;
        }

        /// <summary>
        /// 主菜单按钮文字的统一样板色。旁边那几个按钮在实测截图里是 (253,100,22) 一带的主题橙，
        /// 也就是 Minimal 的 Accent；Host 之前用的是另一套常量，于是同一个菜单里两种橙。
        /// 这里统一取主题强调色，两个主题下都能和兄弟按钮对上。
        /// </summary>
        private static Color HostLabelColor()
        {
            // 实测导出：兄弟按钮在 Minimal 下是 AccentText(1.000,0.560,0.240)，
            // 而这里原先返回 Accent(0.996,0.396,0.086)，顶点色差一档，肉眼能分出来。
            // 所以跟着兄弟按钮走；Classic 主题维持原来的橙。
            return ThemeUi.Minimal ? ThemeUi.AccentText : BaconStyle.Orange;
        }

        /// <summary>
        /// 命令行验证用：把 Host 自建文字和旁边按钮文字的实测颜色、材质面参数打出来，
        /// 一眼就能看出差异是出在顶点色还是出在材质上。
        /// </summary>
        internal static string DumpHostColors()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("== 主菜单按钮文字颜色 ==");

            void Line(Button b)
            {
                if (b == null) return;
                var labels = b.GetComponentsInChildren<TextMeshProUGUI>(true);
                string lowerName = b.name.ToLowerInvariant();
                string tag = (lowerName.Contains("host") && !lowerName.Contains("lan")) ? "[HOST]" : "[BTN ]";
                if (labels == null || labels.Length == 0)
                {
                    sb.AppendLine(tag + " " + b.name + " -> 无文字组件");
                    return;
                }
                foreach (var l in labels)
                {
                    if (l == null) continue;
                    Color face = Color.clear;
                    string matName = l.fontSharedMaterial != null ? l.fontSharedMaterial.name : "null";
                    if (l.fontSharedMaterial != null && l.fontSharedMaterial.HasProperty("_FaceColor"))
                    {
                        face = l.fontSharedMaterial.GetColor("_FaceColor");
                    }
                    var crDbg = l.canvasRenderer;
                    var crCol = crDbg != null ? crDbg.GetColor() : Color.clear;
                    sb.AppendLine(tag + " " + b.name + " -> label=" + l.name
                        + " enabled=" + l.enabled
                        + " color=" + l.color.r.ToString("F3") + "," + l.color.g.ToString("F3") + "," + l.color.b.ToString("F3")
                        + " cr=" + crCol.r.ToString("F3") + "," + crCol.g.ToString("F3") + "," + crCol.b.ToString("F3") + "," + crCol.a.ToString("F3")
                        + " grad=" + l.enableVertexGradient
                        + " mat=" + matName
                        + " face=" + face.r.ToString("F3") + "," + face.g.ToString("F3") + "," + face.b.ToString("F3")
                        + " font=" + (l.font != null ? l.font.name : "null"));
                }
            }

            for (int i = 0; i < _buttons.Count; i++) Line(_buttons[i]);
            for (int i = 0; i < _extra.Count; i++) Line(_extra[i]);

            string text = sb.ToString();
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] Host 颜色对比:\n" + text);
            try
            {
                var dir = LethalMenuUIPlugin.DumpDir;
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "hostcolor.txt"), text);
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] hostcolor.txt 写入失败: " + e.Message);
            }
            return text;
        }

        /// <summary>
        /// 原版会在按钮被选中 / 悬停时把底图 sprite 塞回来（UISprite 是一圈绿色描边），
        /// 于是主菜单里只有 Host 一个按钮长出一圈绿框，和旁边几个纯文字按钮完全不搭。
        /// 这里在渲染前把它们统一压掉：自身 Image 不留 sprite，子级的 SelectionHighlight 一并关掉。
        /// </summary>
        private static void SuppressOriginalDecor(Button button)
        {
            // 立刻改之前先把原值抄下来：这一步会置空底图 sprite、关掉装饰 Image，
            // 抄晚了就只能抄到"已经被我们改过的样子"，Vanilla 再也还不回去。
            BaconStyle.PrepareNative(button);

            var image = ImageOf(button);
            if (image != null && image.sprite != null)
            {
                // 原版选中/悬停时会往底图上塞回 UISprite（一圈绿色描边）。
                // Classic 要保住主题的圆角九宫格：发现被塞回别的 sprite 就立刻换回圆角；
                // Minimal / Vanilla 维持原逻辑（无 sprite 的纯色热区）。
                if (ThemeUi.Styled && !ThemeUi.Minimal)
                {
                    ThemeUi.ApplyRounded(image, RoundRadius.Md);
                }
                else
                {
                    image.sprite = null;
                    image.type = Image.Type.Simple;
                }
            }

            Image[] images;
            if (!_decorCache.TryGetValue(button, out images))
            {
                images = button.GetComponentsInChildren<Image>(true);
                _decorCache[button] = images;
            }

            for (int i = 0; i < images.Length; i++)
            {
                var child = images[i];
                if (child == null || child == image)
                {
                    continue;
                }

                string name = child.name;
                if (name.StartsWith("LethalMenuUI", StringComparison.Ordinal)
                    || name.IndexOf("Underline", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                // 底下挂着文字的容器不动，免得把标签一起关掉。
                if (child.GetComponentInChildren<TextMeshProUGUI>(true) != null)
                {
                    continue;
                }

                if (child.raycastTarget)
                {
                    child.raycastTarget = false;
                }

                if (child.enabled)
                {
                    child.enabled = false;
                }

                if (child.gameObject.activeSelf)
                {
                    child.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>渲染前最后一刻强制按钮底色与文字颜色，压住原版的覆盖。</summary>
        private static void BeforeRender()
        {
            // Vanilla：外观全部交回原版，渲染前一个颜色都不压。
            if (!ThemeUi.Styled) return;

            if (_buttons.Count == 0) return;
            foreach (var button in _buttons)
            {
                if (button == null || !button.gameObject.activeInHierarchy) continue;

                var image = ImageOf(button);
                if (image != null)
                {
                    if (!image.enabled) image.enabled = true;
                    var want = (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == button.gameObject)
                        ? BaconStyle.Hover : BaconStyle.Normal;
                    if (image.color != want) image.color = want;
                }

                SuppressOriginalDecor(button);

                if (LabelsOf(button).Length == 0) continue;
                PaintLabels(button);
            }

            for (int i = 0; i < _extra.Count; i++)
            {
                var extra = _extra[i];
                if (extra == null || !extra.gameObject.activeInHierarchy) continue;
                SuppressOriginalDecor(extra);
            }

            if (_ownHostLabel != null)
            {
                // 每帧兜一层：原版 LateUpdate 会往这几个字段里塞回自己的值，
                // 顶点色、渐变开关、材质面色三样任意一样被改回去，Host 就会和旁边按钮不一样。
                if (_ownHostLabel.enableVertexGradient) _ownHostLabel.enableVertexGradient = false;

                if (_ownHostMaterial != null && _ownHostMaterial.HasProperty("_FaceColor"))
                {
                    var face = _ownHostMaterial.GetColor("_FaceColor");
                    if (face.r < 0.99f || face.g < 0.99f || face.b < 0.99f)
                    {
                        _ownHostMaterial.SetColor("_FaceColor", Color.white);
                        _ownHostLabel.SetMaterialDirty();
                    }
                }

                var wantHost = HostLabelColor();
                if (_ownHostLabel.color != wantHost)
                {
                    _ownHostLabel.color = wantHost;
                    _ownHostLabel.SetVerticesDirty();
                }

                if (_hostSourceLabel != null && _hostSourceLabel.text != _ownHostLabel.text)
                    _ownHostLabel.text = _hostSourceLabel.text;
            }
        }

        /// <summary>
        /// Host 按钮的文字被原版做成了"黑色 + 顶点渐变色"，只改 color 或 _FaceColor 都压不住，
        /// 必须把渐变关掉、把颜色和材质面色一起写，才能真的显示成橙色。
        /// </summary>
        private static void PaintLabels(Button button)
        {
            // 每帧都会调用：用缓存的标签数组，不再每帧 GetComponentsInChildren 分配新数组。
            var labels = LabelsOf(button);
            foreach (var label in labels)
            {
                if (label == null) continue;

                if (label.enableVertexGradient) label.enableVertexGradient = false;

                // 颜色被"顶点色 × 材质面颜色"乘了两次：材质面若是暗色，再橙的顶点色也会被压成黑/暗红。
                // 所以材质面统一还原成白色，真正决定文字颜色的是顶点色。
                var shared = label.fontSharedMaterial;
                if (shared != null && shared.HasProperty("_FaceColor"))
                {
                    var face = shared.GetColor("_FaceColor");
                    if (face.r < 0.99f || face.g < 0.99f || face.b < 0.99f)
                    {
                        shared.SetColor("_FaceColor", Color.white);
                        label.SetMaterialDirty();
                    }
                }

                // 原版主菜单按钮会按「选中/未选中」给文字叠一层 CanvasRenderer 乘色（选中亮、未选中压暗），
                // 只写 label.color 压不住它。这里把乘色一并归白，文字亮度只由主题字色决定。
                var cr = label.canvasRenderer;
                if (cr != null)
                {
                    var tint = cr.GetColor();
                    if (tint.r < 0.99f || tint.g < 0.99f || tint.b < 0.99f || tint.a < 0.99f)
                    {
                        cr.SetColor(Color.white);
                    }
                }

                if (label.color != BaconStyle.Orange)
                {
                    label.color = BaconStyle.Orange;
                    label.SetVerticesDirty();
                }

                // 统一字形：主菜单这排按钮的原版 SDF 描边本来就不一致 —— 「建立主机」「加入游戏」
                // 这两项是 0，后面几项带着外扩描边。英文笔画简单看不出来，中文笔画一旦被外扩，
                // 就会发粗、边缘发虚，五个按钮看着像两种字体。
                // 所以这里一律压到 0，让整排都回到「干净细字」，再把 0 收进 FontGuard 快照当基准。
                if (label.outlineWidth > 0.001f)
                {
                    label.outlineWidth = 0f;
                    label.SetMaterialDirty();
                }

                var outlineMat = label.fontMaterial;

                if (outlineMat != null && outlineMat.HasProperty("_OutlineWidth"))
                {
                    var outlineNow = outlineMat.GetFloat("_OutlineWidth");

                    if (outlineNow > 0.001f)
                    {
                        outlineMat.SetFloat("_OutlineWidth", 0f);
                        label.SetMaterialDirty();
                    }
                }

                FontGuard.AdoptEdge(label);
            }
        }

        private static readonly Vector3[] _cornerRoot = new Vector3[4];
        private static readonly Vector3[] _cornerHolder = new Vector3[4];

        /// <summary>
        /// 计算按钮所在容器中心相对画布中心的水平偏移（局部单位）。
        /// MainButtons 是 stretch 锚点、本身并不在画布正中，只把按钮 anchor 设成 0.5 仍会偏右，
        /// 因此需要这个补偿量，按钮才能落在屏幕正中。
        /// </summary>
        private static float CenterOffset()
        {
            try
            {
                if (_menu == null || _menu.menuButtons == null) return 0f;

                // GetComponentInParent 每帧一次也是白花，canvas 只要不换菜单就不会变。
                if (_canvasRoot == null) _canvasRoot = _menu.GetComponentInParent<Canvas>();
                var canvas = _canvasRoot;
                if (canvas == null) return 0f;
                var root = canvas.rootCanvas.transform as RectTransform;
                var holder = _menu.menuButtons.transform as RectTransform;
                if (root == null || holder == null) return 0f;

                root.GetWorldCorners(_cornerRoot);
                holder.GetWorldCorners(_cornerHolder);
                float rootCenter = (_cornerRoot[0].x + _cornerRoot[2].x) * 0.5f;
                float holderCenter = (_cornerHolder[0].x + _cornerHolder[2].x) * 0.5f;
                float scale = canvas.scaleFactor <= 0f ? 1f : canvas.scaleFactor;
                return (rootCenter - holderCenter) / scale;
            }
            catch
            {
                return 0f;
            }
        }

        /// <summary>
        /// 把按钮文字框固定成「宽=按钮宽-12、高=按钮高」并关掉自动换行。
        /// 原版文字框是 stretch 锚点，一旦只把 anchor.x 改成 0.5 而宽度塌陷，
        /// TMP 就会每行塞一个字，看起来就是"竖着排"，这里必须显式给回宽度。
        /// </summary>
        private static void FitLabel(TextMeshProUGUI label, float width, float height)
        {
            if (label == null) return;

            // 动排版之前先抄一份原版文字框：锚点、尺寸、对齐、换行、溢出、字号、顶点渐变，
            // Vanilla 要逐项还回去（原版菜单字是带顶点渐变的，只还颜色对不上）。
            if (!_nativeText.ContainsKey(label)) _nativeText[label] = NativeText.Of(label);

            var rect = label.rectTransform;
            var anchor = new Vector2(0.5f, 0.5f);
            if (rect.anchorMin != anchor || rect.anchorMax != anchor)
            {
                rect.anchorMin = anchor;
                rect.anchorMax = anchor;
            }
            var pivot = new Vector2(0.5f, 0.5f);
            if (rect.pivot != pivot) rect.pivot = pivot;
            if (rect.anchoredPosition != Vector2.zero) rect.anchoredPosition = Vector2.zero;

            var size = new Vector2(Mathf.Max(10f, width - 12f), height);
            if (rect.sizeDelta != size) rect.sizeDelta = size;

            if (label.enableWordWrapping) label.enableWordWrapping = false;
            if (label.alignment != TextAlignmentOptions.Center) label.alignment = TextAlignmentOptions.Center;
            if (label.overflowMode != TextOverflowModes.Overflow) label.overflowMode = TextOverflowModes.Overflow;

            // 各按钮原字号并不统一（Host 19、其余 15），旧实现为了"看起来整齐"统一拉到 18，
            // 但这等于改字号：中文字形在不同字号下的笔画粗细与字重观感会明显不同（放大后偏粗）。
            // 现在只认用户显式配置，未配置时一律跟随每个按钮自己的原版字号。
            float fontSize = LethalMenuUIPlugin.CfgFontSize.Value;
            if (!_fitLogged.Add(label))
            {
                // 一次性诊断：记下 LethalMenuUI 动手之前的字号与矩形，用于区分「原版字号」和「被改过的字号」。
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] FitLabel " + label.name + " size=" + label.fontSize.ToString("F2")
                                       + " auto=" + (label.enableAutoSizing ? "Y" : "N")
                                       + " style=" + label.fontStyle + " box=" + width.ToString("F0") + "x" + height.ToString("F0"));
            }
            FontGuard.ApplySize(label, fontSize);
        }

        // ---- 组件缓存 ----
        // 统一"首次访问抓一次、之后读字典"。GetComponent 在 Unity 里是一次托管到原生的往返，
        // 每帧对 6 个按钮各调 4 次就是每秒 1440 次，纯属白烧。
        private static RectTransform RectOf(Button button)
        {
            if (button == null) return null;
            RectTransform value;
            if (_rectCache.TryGetValue(button, out value)) return value;
            value = button.GetComponent<RectTransform>();
            _rectCache[button] = value;
            return value;
        }

        private static Image ImageOf(Button button)
        {
            if (button == null) return null;
            Image value;
            if (_imageCache.TryGetValue(button, out value)) return value;
            value = button.GetComponent<Image>();
            _imageCache[button] = value;
            return value;
        }

        /// <summary>描边缓存版：主题重活按 0.25 秒一轮反复要它，没必要每轮都过一遍组件表。</summary>
        private static Outline OutlineOf(Button button)
        {
            if (button == null) return null;
            Outline value;
            if (_outlineCache.TryGetValue(button, out value)) return value;
            value = button.GetComponent<Outline>();
            // 只缓存真的存在的描边：Dress 会在首次接管时给按钮挂上 Outline，
            // 若把 null 也记下来，之后就一直看不到这条描边了。
            if (value != null) _outlineCache[button] = value;
            return value;
        }

        /// <summary>给按钮新挂了描边之后调用：把缓存里"还没有描边"的结论丢掉。</summary>
        internal static void ForgetOutline(Button button)
        {
            if (button != null) _outlineCache.Remove(button);
        }

        private static CanvasGroup GroupOf(Button button)
        {
            if (button == null) return null;
            CanvasGroup value;
            if (_groupCache.TryGetValue(button, out value)) return value;
            value = button.GetComponent<CanvasGroup>();
            _groupCache[button] = value;
            return value;
        }

        private static CanvasRenderer RendererOf(Button button)
        {
            if (button == null) return null;
            CanvasRenderer value;
            if (_rendererCache.TryGetValue(button, out value)) return value;
            value = button.GetComponent<CanvasRenderer>();
            _rendererCache[button] = value;
            return value;
        }

        /// <summary>按钮下挂的全部文字（含 Host 那层隐藏的子标签）。首次调用后缓存数组，不再每帧 new。</summary>
        private static TextMeshProUGUI[] LabelsOf(Button button)
        {
            if (button == null) return _noLabels;
            TextMeshProUGUI[] value;
            if (_labelCache.TryGetValue(button, out value)) return value;
            value = button.GetComponentsInChildren<TextMeshProUGUI>(true);
            if (value == null) value = _noLabels;
            _labelCache[button] = value;
            return value;
        }

        /// <summary>
        /// 错落上浮的纵向偏移（负值表示还压在原位下方）。动画跑完就把 _animStart 归位，
        /// 之后每帧只做一次 `_animStart &lt; 0` 的比较，没有额外开销。
        /// </summary>
        private static float OpenRise(int index, int total)
        {
            if (_animStart < 0f) return 0f;

            float t = (Time.unscaledTime - _animStart - index * AnimStagger) / _animDur;
            if (t >= 1f)
            {
                if (index >= total - 1) _animStart = -99f;
                return 0f;
            }
            if (t <= 0f) return -AnimRise;

            float inv = 1f - t;
            return -AnimRise * inv * inv * inv;   // ease-out cubic：起步快、落位软
        }

        /// <summary>底部居中竖排：最下面的按钮贴底，向上依次排开。</summary>
        private static void Layout()
        {
            // 二道保险：Vanilla 下连布局函数都不进场（Tick 已在更外层早退）。
            if (!ThemeUi.LayoutOn) return;

            // 按钮容器一旦被场景重建，嵌套画布要跟着补回来，否则层级又退回"谁最后 SetAsLastSibling 谁在上"。
            EnsureTopCanvas();

            float bottom = LethalMenuUIPlugin.CfgBottom.Value;
            float spacing = LethalMenuUIPlugin.CfgRowSpacing.Value;
            float offsetX = CenterOffset();

            int visible = 0;
            foreach (var button in _buttons)
            {
                if (button != null && button.gameObject.activeInHierarchy) visible++;
            }
            if (visible == 0) return;

            int index = 0;
            foreach (var button in _buttons)
            {
                if (button == null || !button.gameObject.activeInHierarchy) continue;

                var rect = RectOf(button);
                if (rect == null) continue;

                // 动手之前先抄一份原版几何：切回 Vanilla 时 anchor / pivot / 尺寸 / 位置要原样还回去。
                if (!_nativeRects.ContainsKey(button)) _nativeRects[button] = NativeRect.Of(rect);

                var anchor = new Vector2(0.5f, 0f);
                if (rect.anchorMin != anchor || rect.anchorMax != anchor) rect.anchorMin = rect.anchorMax = anchor;
                var pivot = new Vector2(0.5f, 0.5f);
                if (rect.pivot != pivot) rect.pivot = pivot;

                // 行距小于按钮高度时文字会上下串在一起，这里把高度压到行距之内。
                float height = LethalMenuUIPlugin.CfgButtonHeight.Value;
                float width = LethalMenuUIPlugin.CfgButtonWidth.Value;
                if (spacing > 0f) height = Mathf.Min(height, spacing - 4f);
                var size = new Vector2(width, height);
                if (rect.sizeDelta != size) rect.sizeDelta = size;

                // 打开动画：整列自下而上错落抬到位，位移混进 anchoredPosition，不额外加成 RectTransform 层级。
                float y = bottom + (visible - 1 - index) * spacing + OpenRise(index, visible);
                var pos = rect.anchoredPosition;
                if (Mathf.Abs(pos.x - offsetX) > 0.01f || Mathf.Abs(pos.y - y) > 0.01f)
                {
                    rect.anchoredPosition = new Vector2(offsetX, y);
                }

                // Host 那段是自叠的第二层文字（LethalMenuUIHostLabel），只取第一层会漏掉它，
                // 于是它一直带着原版那个偏左的 rect，看起来"第一个选项文字不居中"。
                // 尺寸没变化就不必再掰一遍：FitLabel 里每次写属性都会让 TMP 重新排版，
                // 每帧无条件刷 6~12 个标签等于让整个主菜单每秒重排几十次。
                Vector2 fitted;
                bool refit = !_fittedSize.TryGetValue(button, out fitted) || fitted.x != width || fitted.y != height
                             || Mathf.Abs(_fittedFont - LethalMenuUIPlugin.CfgFontSize.Value) > 0.01f;
                if (refit)
                {
                    _fittedFont = LethalMenuUIPlugin.CfgFontSize.Value;
                    _fittedSize[button] = new Vector2(width, height);
                    foreach (var lab in LabelsOf(button)) FitLabel(lab, width, height);
                }

                // 原版菜单给按钮做过淡入，最上面那个（Host）经常卡在 alpha=0，
                // 位置正确却完全看不见，这里每帧把可见性拉满。
                var group = GroupOf(button);
                if (group != null && group.alpha < 0.99f)
                {
                    group.alpha = 1f;
                    group.blocksRaycasts = true;
                }
                var renderer = RendererOf(button);
                if (renderer != null && renderer.GetAlpha() < 0.99f) renderer.SetAlpha(1f);

                index++;
            }

            // SetAsLastSibling 每调一次都会重排同级链表、让父级 LayoutRebuilder 变脏，
            // 而"必须抢到最上层"这一诉求真正发生的时刻只有别的面板插进来那一下。
            // 所以：容器被压住时立刻处理；动画期间每帧处理（位置才跟得上）；
            // 稳定后不再定时重排 —— 原来那档 8Hz 兜底等于每秒打乱 8 次兄弟链，
            // 按钮高亮/选中态和点击落点都会被它带得一顿一顿，层级问题交给按钮自己的 sortingOrder。
            var holderRect = _menu != null && _menu.menuButtons != null ? _menu.menuButtons.transform : null;
            bool holderPressed = holderRect != null && holderRect.parent != null &&
                                 holderRect.GetSiblingIndex() != holderRect.parent.childCount - 1;
            bool restack = holderPressed || _animStart >= 0f || _forceRestack;

            if (restack)
            {
                _forceRestack = false;
                _nextRestack = Time.unscaledTime + 0.125f;

                // 容器本身若被同级面板压住，子按钮再怎么置顶也露不出来，整块提到最上层。
                if (holderPressed) holderRect.SetAsLastSibling();

                // 置顶必须逆序调：每调一次就排到最上层，顺向调完 Quit 在最上、Host 反而还压在最底，
                // 于是最上面那个按钮被新闻面板之类盖住看不见。逆序后最早的 Host 才真正在最上层。
                for (int i = _buttons.Count - 1; i >= 0; i--)
                {
                    var b = _buttons[i];
                    if (b != null && b.gameObject.activeInHierarchy) b.transform.SetAsLastSibling();
                }
            }

            // 克隆按钮区（Quit 右边的小三角 + 展开出来的一列）也跟着一起摆、一起置顶。
            LayoutFold(offsetX, bottom, spacing);
            PollToggleClick();
            if (restack)
            {
                for (int i = _extra.Count - 1; i >= 0; i--)
                {
                    var b = _extra[i];
                    if (b != null && b.gameObject.activeInHierarchy) b.transform.SetAsLastSibling();
                }
                if (_foldToggle != null && _foldToggle.gameObject.activeInHierarchy)
                {
                    _foldToggle.transform.SetAsLastSibling();
                }
            }
        }

        private const float FoldToggleSize = 26f;
        private const float FoldToggleGap = 12f;
        private const float FoldColumnGap = 10f;

        /// <summary>
        /// 别的模组 Clone 出来的按钮（LethalConfig 之类）不再挤进主列：
        /// Quit 右边放一个小三角，点开才在右列把它们展开。
        /// </summary>
        /// <summary>
        /// 主菜单按钮对合成鼠标事件不买账（游戏自己的按钮也只认键盘/首次激活后的真实点击），
        /// 所以这个三角不靠 EventSystem：直接读鼠标位置做矩形命中，稳一点。
        /// </summary>
        private static void PollToggleClick()
        {
            if (_foldToggle == null) return;
            if (!_foldToggle.gameObject.activeInHierarchy) return;

            Vector2 mouse;
            var mouseDevice = UnityEngine.InputSystem.Mouse.current;
            if (mouseDevice == null)
            {
                _lastToggleHit = "mouseDevice=null";
                return;
            }
            mouse = mouseDevice.position.ReadValue();
            bool down = mouseDevice.leftButton.wasPressedThisFrame || mouseDevice.rightButton.wasPressedThisFrame;
            _lastToggleHit = "mouse=" + (int)mouse.x + "," + (int)mouse.y + " down=" + down;
            if (!down) return;

            var rect = (RectTransform)_foldToggle.transform;
            var canvas = rect.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            bool hit = RectTransformUtility.RectangleContainsScreenPoint(rect, mouse, cam);
            _lastToggleHit = "hit=" + hit + " mouse=" + (int)mouse.x + "," + (int)mouse.y;
            if (hit) ToggleFold();
        }

        /// <summary>
        /// 自动化验证用的小钩子：dumps\cmd.txt 里写 click:HostButton 就会直接 Invoke 那个按钮的 onClick
        /// （这游戏主菜单对合成鼠标事件不响应，只能从内部触发）。执行完自动删文件。
        /// </summary>
        internal static void PollCmd()
        {
            if (Time.unscaledTime < _nextCmdPoll) return;
            _nextCmdPoll = Time.unscaledTime + 0.5f;
            try
            {
                string path = CmdFilePath;
                if (!System.IO.File.Exists(path)) return;
                var text = System.IO.File.ReadAllText(path).Trim();
                System.IO.File.Delete(path);
                if (text.Length == 0) return;

                if (text.StartsWith("click:", System.StringComparison.OrdinalIgnoreCase))
                {
                    var key = text.Substring(6).Trim();
                    Button target = null;
                    for (int i = 0; i < _buttons.Count && target == null; i++)
                        if (MatchName(_buttons[i], key)) target = _buttons[i];
                    for (int i = 0; i < _extra.Count && target == null; i++)
                        if (MatchName(_extra[i], key)) target = _extra[i];
                    if (target == null && _foldToggle != null && MatchName(_foldToggle, key)) target = _foldToggle;

                    // 子页面里的按钮（Back / Confirm 等）不在主列表里，兜底全场景找一遍。
                    if (target == null)
                    {
                        var any = UnityEngine.Object.FindObjectsOfType<Button>(true);
                        for (int i = 0; i < any.Length && target == null; i++)
                        {
                            if (any[i] == null || !any[i].isActiveAndEnabled) continue;
                            if (MatchName(any[i], key)) target = any[i];
                        }
                    }

                    if (target != null && target.onClick != null)
                    {
                        target.onClick.Invoke();
                        LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd click -> " + target.name);
                    }
                    else LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] cmd click 未找到按钮: " + key);
                }
                else if (text.Equals("shot", System.StringComparison.OrdinalIgnoreCase))
                {
                    _shotSeq++;
                    var file = System.IO.Path.Combine(LethalMenuUIPlugin.DumpDir, "shot_cmd_" + _shotSeq + ".png");
                    ScreenCapture.CaptureScreenshot(file);
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd shot -> " + file);
                }
                else if (text.StartsWith("clicktext:", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 按「按钮上显示的文字」点：LethalConfig 面板里的模组列表项、页签都是这种按钮。
                    var needle = text.Substring(10).Trim();
                    var all = UnityEngine.Object.FindObjectsOfType<Button>(true);
                    Button byText = null;
                    for (int i = 0; i < all.Length && byText == null; i++)
                    {
                        var b = all[i];
                        if (b == null || !b.isActiveAndEnabled) continue;
                        var label = b.GetComponentInChildren<TMP_Text>(true);
                        if (label == null || string.IsNullOrEmpty(label.text)) continue;
                        if (label.text.IndexOf(needle, System.StringComparison.OrdinalIgnoreCase) >= 0) byText = b;
                    }

                    if (byText != null && byText.onClick != null)
                    {
                        byText.onClick.Invoke();
                        LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd clicktext -> " + byText.name + " / " + needle);
                    }
                    else LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] cmd clicktext 未找到按钮: " + needle);
                }
                else if (text.StartsWith("clickxy:", System.StringComparison.OrdinalIgnoreCase))
                {
                    // Real pointer click at screen pixels, so hot-zone overlap can be proven or disproven.
                    var raw = text.Substring(8).Trim();
                    var parts = raw.Split(',');
                    float cx, cy;
                    if (parts.Length == 2
                        && float.TryParse(parts[0].Trim(), out cx)
                        && float.TryParse(parts[1].Trim(), out cy)
                        && EventSystem.current != null)
                    {
                        var ped = new PointerEventData(EventSystem.current) { position = new Vector2(cx, cy) };
                        var hits = new List<RaycastResult>();
                        EventSystem.current.RaycastAll(ped, hits);
                        // Unity input module walks the raycast list and clicks the first object that actually
                        // implements a click handler, so a plain backdrop Panel must not stop the search.
                        GameObject handler = null;
                        var names = new System.Text.StringBuilder();
                        for (int hi = 0; hi < hits.Count; hi++)
                        {
                            if (hits[hi].gameObject == null) continue;
                            if (names.Length > 0) names.Append(" > ");
                            names.Append(hits[hi].gameObject.name);
                            if (handler == null)
                            {
                                handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[hi].gameObject);
                            }
                        }
                        LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd clickxy (" + cx + "," + cy + ") hits=" + hits.Count
                            + " chain=" + names
                            + " click=" + (handler != null ? handler.name : "<none>"));
                        if (handler != null)
                        {
                            ExecuteEvents.Execute(handler, ped, ExecuteEvents.pointerClickHandler);
                        }
                    }
                    else LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] cmd clickxy 参数无效: " + raw);
                }
                else if (text.Equals("scrollprobe", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 滚动探针：输出视口/内容/命中区间与当前 scroll/target，不改变位置。
                    PlayerCardUi.DebugScroll(0f, "probe");
                }
                else if (text.StartsWith("scroll:", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 滚轮同源驱动：命令行直接喂滚动档数，绕开鼠标事件层。
                    float dy;
                    if (float.TryParse(text.Substring(7).Trim(), out dy))
                        PlayerCardUi.DebugScroll(dy, "cmd");
                    else LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] cmd scroll 参数无效: " + text);
                }
                else if (text.Equals("dumpcolor", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 颜色对拍：把 Host 与兄弟按钮文字的顶点色 / 材质面色倒出来，判断差异来源。
                    DumpHostColors();
                }
                else if (text.Equals("dumesc", System.StringComparison.OrdinalIgnoreCase))
                {
                    // ESC 暂停菜单结构导出：定位根节点、按钮树、QuickMenuManager 字段引用与当前选中项。
                    EscUi.Dump(LethalMenuUIPlugin.DumpDir);
                }
                else if (text.Equals("escgeo", System.StringComparison.OrdinalIgnoreCase))
                {
                    // ESC 几何导出：把根 / 玩家列表底板 / 每个主面板按钮的世界矩形写盘，用来定位「谁压住谁」。
                    var geo = EscUi.Geo(LethalMenuUIPlugin.DumpDir);
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd escgeo -> " + geo);
                }
                else if (text.StartsWith("esc:", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 验证用：模拟按键在部分环境会被游戏输入层吞掉，这里直接让游戏自己开/关暂停菜单。
                    var v = text.Substring(4).Trim();
                    string msg;
                    if (v.Equals("playerlist", System.StringComparison.OrdinalIgnoreCase))
                    {
                        // 验证用：切换 ESC 面板里原版「玩家列表 / 邀请好友」那块子节点的显隐，
                        // 单人环境下也能把它调出来截图核对。
                        msg = EscUi.TogglePlayerListForTest();
                    }
                    else
                    {
                        msg = v.Equals("close", System.StringComparison.OrdinalIgnoreCase)
                            ? EscUi.CloseForTest()
                            : EscUi.OpenForTest();
                    }
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd esc -> " + msg);
                }
                else if (text.Equals("dumpmain", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 主菜单文本导出：用来定位错误提示弹窗（错误 / 无法载入大厅 / 你是否处于离线状态）挂在哪个节点。
                    var file = EscUi.DumpMain(LethalMenuUIPlugin.DumpDir);
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd dumpmain -> " + file);
                }
                else if (text.Equals("fonts", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 字体护栏诊断：逐条列出字体资源 / 字号 / 字重 / 描边 / 字距 / 材质的原版与当前值，
                    // 直接回答「中文字体到底被改了什么」。
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd fonts -> " + FontGuard.Dump(LethalMenuUIPlugin.DumpDir));
                }
                else if (text.Equals("dumptips", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 按键指引运行时诊断：确认偏淡来自文字色还是上层 CanvasGroup 透明度。
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd dumptips -> " + ControlTipsUi.Dump(LethalMenuUIPlugin.DumpDir));
                }
                else if (text.Equals("dumpcanvas", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 整屏导出：右侧按键指引这类常驻 UI 不挂在主菜单/暂停菜单的树下，
                    // 只有把每个根 Canvas（含未激活）整棵导出才能定位它的真实节点与文字属性。
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd dumpcanvas -> " + DumpRootCanvases());
                }
                else if (text.Equals("uioverlap", System.StringComparison.OrdinalIgnoreCase)
                    || text.StartsWith("uioverlap:", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 重叠扫描：文本压字、文本被后绘制的实心图盖住，直接给节点路径与覆盖率。
                    // 用法 uioverlap:tag@界面根关键字，带上 @ 就只扫该界面子树，
                    // 否则游戏内 HUD 的全屏提示会和菜单糊成一片，结果没法看。
                    string scanArg = text.Length > 10 ? text.Substring(10).Trim() : "scan";
                    string scanTag = scanArg;
                    string scanRoot = null;
                    int at = scanArg.IndexOf('@');
                    if (at >= 0)
                    {
                        scanTag = scanArg.Substring(0, at).Trim();
                        scanRoot = scanArg.Substring(at + 1).Trim();
                    }

                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd uioverlap -> " + UiOverlap.Scan(LethalMenuUIPlugin.DumpDir, scanTag, scanRoot));
                }
                else if (text.Equals("loadpreview", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 调试用：真实加载窗口只有一两秒，抓图容易错过；这里强制开关自建载入条，
                    // 在主菜单静态画面上核对「状态提示 vs 菜单项」的字号、亮度、间距层级。
                    LoadingUi.TogglePreview();
                }
                else if (text.Equals("loadscreen", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 调试用：手动开/关原版载入屏，复现游戏激活它的那一刻，验证 watcher 是否接管。
                    LoadingUi.ToggleNativeForDebug();
                }
                else if (text.Equals("dumpnotice", System.StringComparison.OrdinalIgnoreCase))
                {
                    var file = NoticeUi.Dump(LethalMenuUIPlugin.DumpDir);
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd dumpnotice -> " + file);
                }
                else if (text.StartsWith("notice:", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 验证用：把错误提示弹窗直接显示出来，两套主题各截一张图核对外观。
                    var v = text.Substring(7).Trim();
                    string msg;
                    if (v.Equals("hide", System.StringComparison.OrdinalIgnoreCase))
                    {
                        msg = NoticeUi.HideForTest();
                    }
                    else
                    {
                        msg = NoticeUi.ShowForTest(v.Equals("show", System.StringComparison.OrdinalIgnoreCase) || v.Length == 0
                            ? "错误，无法载入大厅\\n你是否处于离线状态？"
                            : v.Replace("|", "\n"));
                    }

                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd notice -> " + msg);
                }
                else if (text.Equals("dumpcfg", System.StringComparison.OrdinalIgnoreCase))
                {
                    var file = System.IO.Path.Combine(LethalMenuUIPlugin.DumpDir, "cfgmeta.txt");
                    System.IO.File.WriteAllText(file, ConfigLocale.DumpAll(), new System.Text.UTF8Encoding(false));
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd dumpcfg -> " + file);
                }
                else if (text.StartsWith("theme:", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 验证三套主题下的外观：不需要用手去点面板里的下拉，命令行直接切。
                    var v = text.Substring(6).Trim();
                    if (v.Equals("Minimal", System.StringComparison.OrdinalIgnoreCase))
                    {
                        LethalMenuUIPlugin.CfgTheme.Value = "Minimal";
                    }
                    else if (v.Equals("Vanilla", System.StringComparison.OrdinalIgnoreCase))
                    {
                        LethalMenuUIPlugin.CfgTheme.Value = "Vanilla";
                    }
                    else
                    {
                        LethalMenuUIPlugin.CfgTheme.Value = "Classic";
                    }
                    MarkThemeDirty();
                    SettingsUi.MarkThemeDirty();
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd theme -> " + LethalMenuUIPlugin.CfgTheme.Value);
                }
                else if (text.StartsWith("lang:", System.StringComparison.OrdinalIgnoreCase))
                {
                    var v = text.Substring(5).Trim();
                    if (v.Equals("Auto", System.StringComparison.OrdinalIgnoreCase)) LethalMenuUIPlugin.CfgLanguage.Value = "Auto";
                    else if (v.Equals("English", System.StringComparison.OrdinalIgnoreCase)) LethalMenuUIPlugin.CfgLanguage.Value = "English";
                    else LethalMenuUIPlugin.CfgLanguage.Value = "Chinese";
                    ConfigLocale.Invalidate();
                    ConfigLocale.LogSummary();
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd lang -> " + LethalMenuUIPlugin.CfgLanguage.Value);
                }
                else if (text.Equals("news", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 等价于在配置面板里点一次「显示公告」按钮。
                    NewsForce.RequestShow("cmd");
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd news -> 已投递一次显示请求，累计点击 " + NewsForce.Clicks);
                }
                else if (text.StartsWith("autonews:", System.StringComparison.OrdinalIgnoreCase))
                {
                    // 验证「每隔五秒显示一次公告」这个持久开关：不用手点面板，命令行直接改配置值。
                    var v = text.Substring(9).Trim();
                    bool on = v.Equals("on", System.StringComparison.OrdinalIgnoreCase)
                              || v.Equals("true", System.StringComparison.OrdinalIgnoreCase)
                              || v.Equals("1", System.StringComparison.OrdinalIgnoreCase);
                    if (LethalMenuUIPlugin.CfgAutoNews != null) LethalMenuUIPlugin.CfgAutoNews.Value = on;
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd autonews -> " + (LethalMenuUIPlugin.CfgAutoNews != null && LethalMenuUIPlugin.CfgAutoNews.Value));
                }
                else if (text.Equals("newsstate", System.StringComparison.OrdinalIgnoreCase))
                {
                    var file = System.IO.Path.Combine(LethalMenuUIPlugin.DumpDir, "newsstate.txt");
                    System.IO.File.WriteAllText(file, DumpNewsState(), new System.Text.UTF8Encoding(false));
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] cmd newsstate -> " + file);
                }
            }
            catch (System.Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] cmd 执行失败: " + e.Message);
            }
        }

        /// <summary>
        /// 把当前所有"活着"的控件（Button/输入框/滑条）换算成屏幕矩形，两两查重叠，
        /// 用来确认点完 Host/Settings 之后的页面里按键不再互相压住。
        /// </summary>
        private static void DumpOverlaps()
        {
            var sb = new System.Text.StringBuilder();
            try
            {
                var sels = UnityEngine.Object.FindObjectsOfType<Selectable>(true);
                var names = new List<string>();
                var rects = new List<Rect>();

                sb.AppendLine("time=" + Time.unscaledTime.ToString("F1") + " sub=" + SubPageOpen());
                foreach (var s in sels)
                {
                    if (s == null || !s.isActiveAndEnabled) continue;
                    var rt = s.transform as RectTransform;
                    if (rt == null) continue;

                    var cv = s.GetComponentInParent<Canvas>();
                    Camera cam = cv != null && cv.renderMode != RenderMode.ScreenSpaceOverlay ? cv.worldCamera : null;
                    var corners = new Vector3[4];
                    rt.GetWorldCorners(corners);
                    Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
                    Vector2 max = new Vector2(float.MinValue, float.MinValue);
                    for (int i = 0; i < 4; i++)
                    {
                        var sp = RectTransformUtility.WorldToScreenPoint(cam, corners[i]);
                        min = Vector2.Min(min, sp);
                        max = Vector2.Max(max, sp);
                    }
                    var r = new Rect(min.x, min.y, max.x - min.x, max.y - min.y);
                    if (r.width < 6f || r.height < 6f) continue;

                    string label = s.name + "(" + ShortType(s) + ")";
                    names.Add(label);
                    rects.Add(r);
                    sb.AppendLine("  ui " + label + " x=" + (int)r.xMin + ".." + (int)r.xMax + " y=" + (int)r.yMin + ".." + (int)r.yMax);
                }

                for (int i = 0; i < rects.Count; i++)
                {
                    for (int j = i + 1; j < rects.Count; j++)
                    {
                        float w = Mathf.Min(rects[i].xMax, rects[j].xMax) - Mathf.Max(rects[i].xMin, rects[j].xMin);
                        float h = Mathf.Min(rects[i].yMax, rects[j].yMax) - Mathf.Max(rects[i].yMin, rects[j].yMin);
                        if (w > 2f && h > 2f)
                            sb.AppendLine("  OVL " + names[i] + " × " + names[j] + " 重叠=" + (int)w + "x" + (int)h);
                    }
                }
                sb.AppendLine("uiCount=" + rects.Count);
            }
            catch (System.Exception e)
            {
                sb.AppendLine("DumpOverlaps 失败: " + e.Message);
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(LethalMenuUIPlugin.DumpDir, "diag_ovl2.txt"), sb.ToString());
        }

        private static string ShortType(Selectable s)
        {
            var t = s.GetType().Name;
            if (t == "Button") return "Btn";
            if (t.IndexOf("InputField", System.StringComparison.OrdinalIgnoreCase) >= 0) return "Input";
            if (t.IndexOf("Slider", System.StringComparison.OrdinalIgnoreCase) >= 0) return "Slider";
            if (t.IndexOf("Toggle", System.StringComparison.OrdinalIgnoreCase) >= 0) return "Toggle";
            return t;
        }

        private static bool MatchName(Button b, string key)
        {
            if (b == null || string.IsNullOrEmpty(key)) return false;
            if (string.Equals(b.name, key, System.StringComparison.OrdinalIgnoreCase)) return true;
            if (b.name.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;

            // 克隆按钮的名字是 QuitButton(Clone)，只有显示文本能区分它到底是哪个模组的入口。
            var t = b.GetComponentInChildren<TextMeshProUGUI>(true);
            return t != null && !string.IsNullOrEmpty(t.text)
                && t.text.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void LayoutFold(float offsetX, float bottom, float spacing)
        {
            bool fold = LethalMenuUIPlugin.CfgFoldExtra.Value;
            bool hasExtra = _extra.Count > 0 && _menu != null && _menu.menuButtons != null;

            if (hasExtra) EnsureFoldToggle(_menu.menuButtons.transform);

            float width = LethalMenuUIPlugin.CfgButtonWidth.Value;

            if (_foldToggle != null)
            {
                bool showToggle = hasExtra;
                if (_foldToggle.gameObject.activeSelf != showToggle) _foldToggle.gameObject.SetActive(showToggle);

                if (showToggle)
                {
                    var rect = (RectTransform)_foldToggle.transform;
                    var size = new Vector2(FoldToggleSize, FoldToggleSize);
                    if (rect.sizeDelta != size) rect.sizeDelta = size;
                    var want = new Vector2(offsetX + width * 0.5f + FoldToggleGap + FoldToggleSize * 0.5f, bottom);
                    if (rect.anchoredPosition != want) rect.anchoredPosition = want;

                    if (_foldGlyph != null)
                    {
                        var glyph = _expanded ? Glyph(ref _glyphClose, false) : Glyph(ref _glyphOpen, true);
                        if (_foldGlyph.text != glyph) _foldGlyph.text = glyph;
                        // Vanilla：折叠三角是本模组自建控件，原版没有对应物，但也不能带主题橙，用纯白当原版字色。
                        if (ThemeUi.Vanilla)
                        {
                            if (_foldGlyph.color != Color.white) _foldGlyph.color = Color.white;
                        }
                        else if (_foldGlyph.color != BaconStyle.Orange)
                        {
                            _foldGlyph.color = BaconStyle.Orange;
                        }
                    }

                    var image = _foldToggle.targetGraphic as Image;
                    if (image != null && !ThemeUi.Vanilla)
                    {
                        bool selected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == _foldToggle.gameObject;
                        var want2 = selected ? BaconStyle.Hover : BaconStyle.Normal;
                        if (image.color != want2) image.color = want2;
                    }
                }
            }

            // 折叠功能关掉时就是"一直展开"，位置仍在右列，避免主列越排越长顶到屏幕外。
            bool show = hasExtra && (!fold || _expanded);

            float extraWidth = Mathf.Max(140f, width * 0.82f);
            float extraHeight = LethalMenuUIPlugin.CfgButtonHeight.Value;
            if (spacing > 0f) extraHeight = Mathf.Min(extraHeight, spacing - 4f);

            float extraX = offsetX + width * 0.5f + FoldToggleGap + FoldToggleSize + FoldColumnGap + extraWidth * 0.5f;

            for (int i = 0; i < _extra.Count; i++)
            {
                var b = _extra[i];
                if (b == null) continue;

                if (b.gameObject.activeSelf != show) b.gameObject.SetActive(show);
                if (!show) continue;

                var rect = RectOf(b);
                if (rect == null) continue;

                var anchor = new Vector2(0.5f, 0f);
                if (rect.anchorMin != anchor || rect.anchorMax != anchor) rect.anchorMin = rect.anchorMax = anchor;
                var pivot = new Vector2(0.5f, 0.5f);
                if (rect.pivot != pivot) rect.pivot = pivot;

                var size = new Vector2(extraWidth, extraHeight);
                if (rect.sizeDelta != size) rect.sizeDelta = size;

                var pos = new Vector2(extraX, bottom + i * spacing);
                if (rect.anchoredPosition != pos) rect.anchoredPosition = pos;

                var group = GroupOf(b);
                if (group != null && group.alpha < 0.99f)
                {
                    group.alpha = 1f;
                    group.blocksRaycasts = true;
                }

                Vector2 fitted;
                bool refit = !_fittedSize.TryGetValue(b, out fitted) || fitted.x != extraWidth || fitted.y != extraHeight
                             || Mathf.Abs(_fittedFont - LethalMenuUIPlugin.CfgFontSize.Value) > 0.01f;
                if (refit)
                {
                    _fittedFont = LethalMenuUIPlugin.CfgFontSize.Value;
                    _fittedSize[b] = new Vector2(extraWidth, extraHeight);
                    foreach (var lab in LabelsOf(b)) FitLabel(lab, extraWidth, extraHeight);
                }
            }
        }

        /// <summary>原生菜单按钮判定：名字对得上就是原版那 6 个，带 (Clone) 或对不上的都算别的模组塞进来的。</summary>
        private static bool IsNativeButton(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;

            bool cloned = name.IndexOf("(Clone)", System.StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (var n in ButtonNames)
            {
                if (string.Equals(name, n, System.StringComparison.OrdinalIgnoreCase)) return true;
                if (!cloned && name.StartsWith(n, System.StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>造那个小三角（幂等）：套用同一套暗红底橙字样式，点了就展开/收起克隆按钮。</summary>
        private static void EnsureFoldToggle(Transform holder)
        {
            if (_foldToggle != null || holder == null) return;

            var go = new GameObject("LethalMenuUI.FoldToggle", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(holder, false);

            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(FoldToggleSize, FoldToggleSize);

            var button = go.GetComponent<Button>();
            var image = go.GetComponent<Image>();
            image.sprite = null;
            image.type = Image.Type.Simple;
            image.color = ThemeUi.Vanilla ? ThemeUi.Clear : BaconStyle.Normal;
            image.raycastTarget = true;

            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.selectedColor = Color.white;
            colors.pressedColor = Color.white;
            colors.colorMultiplier = 1f;
            button.colors = colors;
            button.onClick.AddListener(ToggleFold);

            var labelGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(go.transform, false);
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = labelRect.anchorMax = new Vector2(0.5f, 0.5f);
            labelRect.pivot = new Vector2(0.5f, 0.5f);
            labelRect.sizeDelta = new Vector2(FoldToggleSize, FoldToggleSize);
            labelRect.anchoredPosition = Vector2.zero;

            var glyph = labelGo.GetComponent<TextMeshProUGUI>();
            var source = _buttons.Count > 0 && _buttons[0] != null
                ? _buttons[0].GetComponentInChildren<TextMeshProUGUI>(true)
                : null;
            if (source != null)
            {
                glyph.font = source.font;
                if (source.fontSharedMaterial != null) glyph.fontSharedMaterial = source.fontSharedMaterial;
            }
            glyph.fontSize = 16f;
            glyph.color = ThemeUi.Vanilla ? Color.white : BaconStyle.Orange;
            glyph.alignment = TextAlignmentOptions.Center;
            glyph.enableWordWrapping = false;
            glyph.overflowMode = TextOverflowModes.Overflow;
            glyph.raycastTarget = false;
            glyph.text = Glyph(ref _glyphOpen, true);

            _foldGlyph = glyph;
            _foldToggle = button;
        }

        private static float _foldToggleAt = -99f;

        private static void ToggleFold()
        {
            // 同一次物理点击会被两条通道各触发一次：PollToggleClick（按下帧，读鼠标矩形）
            // 和 Button.onClick（抬起帧，EventSystem）。两次切换等于原地没动，表现就是
            // "点一次没反应、要连点两下"。这里做个去抖，只认第一次。
            float now = Time.unscaledTime;
            if (now - _foldToggleAt < 0.3f) return;
            _foldToggleAt = now;

            _expanded = !_expanded;
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 克隆按钮折叠状态: " + (_expanded ? "展开" : "收起"));
        }

        private static readonly char[] FoldGlyphOpen = { '\u25B6', '\u25B8', '\u25BA', '>' };
        private static readonly char[] FoldGlyphClose = { '\u25BC', '\u25BE', '\u25BF', 'v' };

        /// <summary>挑一个字体里真有的小三角，缺字就退回 ASCII，免得显示成方块。</summary>
        private static string Glyph(ref string cached, bool open)
        {
            if (!string.IsNullOrEmpty(cached)) return cached;

            var candidates = open ? FoldGlyphOpen : FoldGlyphClose;
            var font = _foldGlyph != null ? _foldGlyph.font : null;
            if (font != null)
            {
                foreach (var c in candidates)
                {
                    if (font.HasCharacter(c))
                    {
                        cached = c.ToString();
                        return cached;
                    }
                }
            }
            cached = candidates[candidates.Length - 1].ToString();
            return cached;
        }

        private static readonly string[] SubPageFields =
        {
            "HostSettingsScreen", "joinCrewButtonContainer", "serverListUIContainer", "KeybindsPanel",
            "PleaseConfirmChangesSettingsPanel", "lanWarningContainer",
            "hostSettingsPanel", "leaderboardContainer", "loadingScreen", "NewsPanel", "menuNotification"
        };

        // 只有确定"开着就必然盖住菜单"的面板才参与让路判断，其余仅记录到诊断里。
        private static readonly HashSet<string> SubPageBlocking = new HashSet<string>
        {
            // 注意：joinCrewButtonContainer 指向 MainButtons/JoinACrew，它一直是激活的；
            // 一旦当成子页面判据，我们 hide 主按钮 -> 它跟着 inactive -> 判定翻假 -> 又显示，
            // 每帧来回抖，主菜单按钮会闪。房间列表看 serverListUIContainer 就够。
            "HostSettingsScreen", "serverListUIContainer", "KeybindsPanel",
            "PleaseConfirmChangesSettingsPanel", "lanWarningContainer"
        };

        private static readonly List<KeyValuePair<string, GameObject>> _subPages = new List<KeyValuePair<string, GameObject>>();

        private static void CacheSubPages()
        {
            _subPages.Clear();
            if (_menu == null) return;

            var type = _menu.GetType();
            foreach (var name in SubPageFields)
            {
                try
                {
                    var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    var go = field != null ? field.GetValue(_menu) as GameObject : null;
                    if (go != null) _subPages.Add(new KeyValuePair<string, GameObject>(name, go));
                }
                catch (Exception e)
                {
                    ThemeUi.LogIfChanged("[LethalMenuUI] 主菜单子页检测异常已被兜住：" + e.GetType().Name);
                }
            }
        }

        /// <summary>是否有原版的子面板正开着（房间设置、房间列表、按键设置等）。</summary>
        private static Transform _settingsPage;
        private static Transform _creditsPage;

        private static bool SubPageOpen()
        {
            if (_menu == null) return false;
            if (_subPages.Count == 0) CacheSubPages();

            // MenuManager 没有 SettingsPanel 字段，只能按路径摸；设置页开着的时候
            // 它的 Back/Confirm 正好压在我们移到底部中央的那排按钮上。
            if (_settingsPage == null)
            {
                var holder = _menu.menuButtons != null ? _menu.menuButtons.transform.parent : _menu.transform;
                if (holder != null) _settingsPage = holder.Find("SettingsPanel");
            }
            if (_settingsPage != null && _settingsPage.gameObject.activeInHierarchy) return true;

            // Credits 页同样是铺满整屏的独立面板，它的 Back 按钮和滚动区正好在我们那排按钮下面，
            // 不让路就点不动（也看不清字幕）。
            if (_creditsPage == null)
            {
                var holder2 = _menu.menuButtons != null ? _menu.menuButtons.transform.parent : _menu.transform;
                if (holder2 != null) _creditsPage = holder2.Find("CreditsPanel");
            }
            if (_creditsPage != null && _creditsPage.gameObject.activeInHierarchy) return true;

            foreach (var pair in _subPages)
            {
                if (!SubPageBlocking.Contains(pair.Key)) continue;
                var go = pair.Value;
                if (go != null && go.activeInHierarchy) return true;
            }

            // LethalConfig 之类的第三方模组面板不在 MenuManager 的字段里，按名字扫场景。
            if (ExternalPanelOpen()) return true;

            return false;
        }

        private static float _nextExtScan;
        private static bool _extOpen;
        private static string _extPanel = "-";

        /// <summary>
        /// 第三方模组（典型是 LethalConfig）会在主菜单实例化自己的整屏面板，这些对象既不是 MenuManager
        /// 的字段，也不在 MainButtons 下面，拿不到引用，只能按名字在场景里找。
        /// 找不到就会出事：我们把按钮顶到最上层，那排按钮正好压在面板底部的 [Close]/[Apply] 上，点不动。
        /// </summary>
        // ==== 外部面板探测（性能优化）====
        // 原先每 0.2s 调一次 Resources.FindObjectsOfTypeAll<Transform>()，每次都要分配一个
        // 包含全部 Transform（数千个）的数组，是主菜单里最稳定的 GC 来源。
        // 现在把"名字命中 LethalConfig/ConfigMenu"的 Transform 缓存起来，0.2s 只检查缓存的 activeInHierarchy；
        // 全量扫描降到 0.5s 一次，外部面板打开期间完全不扫描。
        private static Transform[] _extCandidates;
        private static bool _extScanned;
        private static float _nextExtDeepScan;
        private static readonly Transform[] NoTransforms = new Transform[0];
        // 外部面板（LethalConfig 配置页等）全量扫描间隔：早先 0.5s 一次，每次
        // Resources.FindObjectsOfTypeAll<Transform>() 都会分配几千元素的数组，
        // 是主菜单每帧托管分配的主要来源。改成低频兜底，靠候选失效即时重扫。
        private const float ExtDeepScanInterval = 8f;

        private static bool ExternalPanelOpen()
        {
            if (Time.unscaledTime < _nextExtScan)
            {
                return _extOpen;
            }

            _nextExtScan = Time.unscaledTime + 0.2f;

            // 只在「从没扫过」或「兜底间隔到了」时做全量扫描，避免每 0.2s 一次的资源遍历。
            bool needDeepScan = !_extOpen
                && (!_extScanned || Time.unscaledTime >= _nextExtDeepScan);
            if (needDeepScan)
            {
                _extScanned = true;
                _nextExtDeepScan = Time.unscaledTime + ExtDeepScanInterval;
                try
                {
                    Transform[] all = Resources.FindObjectsOfTypeAll<Transform>();
                    List<Transform> keep = new List<Transform>(8);
                    for (int i = 0; i < all.Length; i++)
                    {
                        Transform t = all[i];
                        if (t == null) continue;
                        if (!t.gameObject.scene.IsValid()) continue;
                        string n = t.name;
                        if (n.IndexOf("LethalConfig", StringComparison.OrdinalIgnoreCase) >= 0
                            || n.IndexOf("ConfigMenu", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            keep.Add(t);
                        }
                    }

                    _extCandidates = keep.Count > 0 ? keep.ToArray() : NoTransforms;
                }
                catch (Exception e)
                {
                    _extCandidates = NoTransforms;
                    ThemeUi.LogIfChanged("外部面板扫描失败：" + e.GetType().Name);
                }
            }

            _extOpen = false;
            _extPanel = "-";

            Transform[] cands = _extCandidates;
            if (cands != null)
            {
                int alive = 0;
                for (int i = 0; i < cands.Length; i++)
                {
                    Transform t = cands[i];
                    if (t == null) continue;
                    alive++;

                    GameObject go = t.gameObject;
                    if (!go.activeInHierarchy) continue;

                    RectTransform rt = t as RectTransform;
                    if (rt != null && (rt.rect.width < Screen.width * 0.25f || rt.rect.height < Screen.height * 0.25f))
                    {
                        continue;
                    }

                    _extOpen = true;
                    _extPanel = t.name;
                    break;
                }

                // 候选全部失效（场景重载把这些对象销毁了）：丢掉缓存并立刻允许重扫，
                // 否则会一直拿着已销毁的引用，外部面板再也检测不到。
                if (alive == 0 && cands.Length > 0)
                {
                    _extCandidates = null;
                    _nextExtDeepScan = 0f;
                }
            }

            return _extOpen;
        }

        private static void DressAll()
        {
            DressRuns++;

            // Vanilla：外观不接管。已经上过妆的按钮按快照还回原版，并清掉「已上妆 / 已上色」缓存，
            // 这样之后再切到 Classic / Minimal，下一帧就能重新 Dress，不需要重建 UI。
            if (!ThemeUi.Styled)
            {
                // Host 文字替身也一并撤掉，原版那层重新显示。
                RestoreOwnLabel();

                for (int i = 0; i < _buttons.Count; i++)
                {
                    var button = _buttons[i];
                    if (button == null) continue;
                    if (ThemeBlacklist.IsExcluded(button)) continue;
                    BaconStyle.Undress(button);
                }

                for (int i = 0; i < _extra.Count; i++)
                {
                    var extra = _extra[i];
                    if (extra == null) continue;
                    if (ThemeBlacklist.IsExcluded(extra)) continue;
                    // DressExtra 在非 Minimal 主题下走的就是「按快照还原」，正好等于原版外观。
                    DressExtra(extra, false);
                }

                _dressed.Clear();
                _tinted.Clear();
                // 回 Vanilla 时过渡状态一并作废，避免切回 Styled 后从上一套主题的颜色爬过来。
                BaconStyle.ClearPlates();
                return;
            }

            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;

            // 底图与描边改由 Tint 内部的过渡状态机托管：这里每帧调用一次，
            // 目标没变时 Tint 只做两次数值比对就返回，真正动色的那 160ms 才写 Image.color。
            // （原先的「脏检查 + 每 0.5s 兜底重刷」已由状态机接管，瞬切手感也一并去掉。）

            foreach (var button in _buttons)
            {
                if (button == null) continue;

                // 黑名单整棵子树跳过：底图 alpha、描边、字色、字距、高亮、横线一个都不写。
                if (ThemeBlacklist.IsExcluded(button)) continue;

                // 当前是否处于选中/键盘焦点态：底边线亮度与底块亮度都按它取值，提前算一次共用。
                bool highlight = selected != null && selected == button.gameObject;

                int id = button.GetInstanceID();
                if (_dressed.Add(id))
                {
                    BaconStyle.Dress(button);
                    // Dress 可能换上新的 Image 当 targetGraphic，缓存当场作废重抓。
                    _imageCache.Remove(button);
                    _labelCache.Remove(button);
                }

                // 原版会把按钮的底图 Image 关掉（imgOn=False），只留文字，于是"暗红底"永远看不到；
                // 它还会把主按钮（Host）的文字染成纯黑，黑底黑字等于消失。这两件事都要每帧纠正。
                var image = ImageOf(button);
                if (image != null)
                {
                    if (!image.enabled) image.enabled = true;

                    // Minimal 主题没有底色块：底图必须保持全透明，这里绝不能再把 alpha 拉回 1，
                    // 否则屏幕上会重新出现一块实心色块。底图依然 raycastTarget，热区不变。
                    // Classic 底块本身带 0.96 透明度（半透出背景），只有被原版压到近乎全透明时才拉回常态色。
                    if (!ThemeUi.Minimal)
                    {
                        if (image.color.a < 0.5f)
                        {
                            image.color = BaconStyle.Normal;
                        }

                        // 热切主题（Minimal → Classic）时 Dress 不会重跑，这里兜底把圆角九宫格补回来。
                        if (image.sprite != ThemeUi.RoundSprite() || image.type != Image.Type.Sliced)
                        {
                            ThemeUi.ApplyRounded(image, RoundRadius.Md);
                        }
                    }

                    // 边框：Classic 静息压到 62% 橙、悬停/选中满亮；Minimal 描边全透明（等于无边框）。
                    var outline = OutlineOf(button);
                    if (outline != null)
                    {
                        var wantBorder = BaconStyle.BorderFor(highlight);
                        if (outline.effectColor != wantBorder) outline.effectColor = wantBorder;
                    }
                }

                var labels = LabelsOf(button);
                var label = labels.Length > 0 ? labels[0] : null;
                if (label != null)
                {
                    // 字号只允许来自用户显式配置（ButtonFontSize），默认为 0 表示跟随原版。
                    // 旧实现在配置为 0 时会兜底写 18，等于把原版字号换掉，中文字形随之变形，已去掉。
                    float cfgSize = LethalMenuUIPlugin.CfgFontSize.Value;
                    FontGuard.ApplySize(label, cfgSize);
                    for (int i = 0; i < labels.Length; i++)
                    {
                        if (labels[i] == null) continue;

                        // 字色一律裸橙：以前只压第一个标签，副标签漏在外面就会出现深浅不齐。
                        if (labels[i].color != BaconStyle.Orange) labels[i].color = BaconStyle.Orange;

                        // 字形相关属性一律恢复原版：字距、字重、字体资源、描边（材质层）。
                        // 主题只负责颜色；动字形会让本地化中文看起来变粗、发虚、发光。
                        FontGuard.RestoreSpacing(labels[i]);
                        FontGuard.RestoreStyle(labels[i]);
                        BaconStyle.ApplyTextEdge(labels[i], ThemeUi.Minimal);
                    }

                    // 不可用按钮（例如「邀请好友加入」）会被 Button 的 ColorTint 乘成半透明橙，
                    // 纯黑底上几乎读不出来。Minimal 下把过渡掐掉、把残留的乘色清回白色，
                    // 选中与否只由文字下方的横杠表达，字色不再随可用性变暗。
                    if (ThemeUi.Minimal)
                    {
                        if (button.transition != Selectable.Transition.None)
                        {
                            button.transition = Selectable.Transition.None;
                            _tinted.Remove(button);
                        }

                        for (int i = 0; i < labels.Length; i++)
                        {
                            if (labels[i] == null) continue;
                            var cr = labels[i].canvasRenderer;
                            if (cr == null) continue;
                            var tint = cr.GetColor();
                            if (tint.a < 0.99f || tint.r < 0.99f || tint.g < 0.99f || tint.b < 0.99f)
                            {
                                cr.SetColor(Color.white);
                            }
                        }
                    }
                }

                // 每帧推进一次过渡：目标变化才真的动，静止后仅两次数值比对。
                _tinted[button] = highlight;
                BaconStyle.Tint(button, highlight);

                // 选中横线放在最后：先把底色/描边/字色都压好，再决定这条线要不要露出来。
                BaconStyle.RefreshUnderline(button, highlight, label);
            }

            // 克隆按钮（LethalConfig 之类塞进主菜单的入口，界面上显示为「模组配置」）也要跟主题走。
            // 它不是本模组造的，Rebind 把它归进 _extra，从来没被 Dress 过，于是 Minimal 下整屏只剩它一块深红底。
            foreach (var extra in _extra)
            {
                if (extra == null) continue;
                DressExtra(extra, selected != null && selected == extra.gameObject);
            }
        }

        /// <summary>克隆按钮的原版外观快照：切回 Vanilla 时按这份快照逐项还原。</summary>
        private sealed class ExtraLook
        {
            internal Color Image;
            internal Sprite Sprite;
            internal Image.Type ImgType;
            internal Color Border;
            internal bool HasOutline;
            internal Selectable.Transition Transition;
            internal Color LabelColor;
            internal float Spacing;
            internal string RawText;
        }

        private static readonly Dictionary<Button, ExtraLook> _extraLook = new Dictionary<Button, ExtraLook>();

        // 本模组为克隆按钮补挂的 Outline（原版克隆按钮有的没有描边）：Vanilla 还原时连组件一起摘掉。
        private static readonly HashSet<Button> _extraOutlineAdded = new HashSet<Button>();

        /// <summary>
        /// 克隆按钮的主题接管。这些按钮是别的模组（LethalConfig 等）在主菜单里 Clone 原版按钮造出来的，
        /// 天生带原版那套深红底块 + 橙框，且不在 _buttons 里，之前一直没进主题体系。
        /// 0.0.2 起 Classic 与 Minimal 都按统一主题处理：
        ///   Classic：圆角暗色底块 + 主题橙细边 + 高亮橙字，与原生按钮完全同款；
        ///   Minimal：底图/描边全透明 + 裸橙字 + 选中横线。
        /// Vanilla：按快照逐项还原。
        /// 功能面一律不动：Image 仍是按钮的 targetGraphic 且 raycastTarget 保持 true（热区尺寸不变），
        /// RectTransform 不碰（位置不变），onClick 不碰（点击照旧展开/收起模组配置面板）。
        /// </summary>
        private static void DressExtra(Button button, bool selected)
        {
            if (button == null) return;
            if (ThemeBlacklist.IsExcluded(button)) return;

            var image = button.targetGraphic as Image;
            if (image == null) image = button.GetComponent<Image>();

            var outline = OutlineOf(button);
            var labels = LabelsOf(button);
            var label = labels.Length > 0 ? labels[0] : null;

            ExtraLook look;
            if (!_extraLook.TryGetValue(button, out look) || look == null)
            {
                // 第一次碰到这个按钮时它还是原版样子，先把外观记下来。
                look = new ExtraLook();
                look.Image = image != null ? image.color : Color.clear;
                look.Sprite = image != null ? image.sprite : null;
                look.ImgType = image != null ? image.type : Image.Type.Simple;
                look.Border = outline != null ? outline.effectColor : Color.clear;
                look.HasOutline = outline != null;
                look.Transition = button.transition;
                look.LabelColor = label != null ? label.color : Color.clear;
                look.Spacing = label != null ? label.characterSpacing : 0f;
                look.RawText = label != null ? label.text : null;
                _extraLook[button] = look;
            }

            if (!ThemeUi.Styled)
            {
                // Vanilla：整个还原回快照（原版外观一个字都不改）。
                if (_extraOutlineAdded.Remove(button))
                {
                    var added = button.GetComponent<Outline>();
                    if (added != null) UnityEngine.Object.Destroy(added);
                    outline = null;
                    _outlineCache.Remove(button);
                }

                if (image != null)
                {
                    if (image.sprite != look.Sprite) image.sprite = look.Sprite;
                    if (image.type != look.ImgType) image.type = look.ImgType;
                    if (image.color != look.Image) image.color = look.Image;
                }

                if (outline != null)
                {
                    if (outline.effectColor != look.Border) outline.effectColor = look.Border;
                    if (!outline.enabled) outline.enabled = true;
                }

                if (button.transition != look.Transition) button.transition = look.Transition;

                if (label != null)
                {
                    if (label.color != look.LabelColor) label.color = look.LabelColor;
                    if (Mathf.Abs(label.characterSpacing - look.Spacing) > 0.01f) label.characterSpacing = look.Spacing;
                    if (!string.IsNullOrEmpty(look.RawText) && label.text != look.RawText) label.text = look.RawText;
                }

                BaconStyle.RefreshUnderline(button, false, label);
                return;
            }

            bool minimal = ThemeUi.Minimal;

            if (image != null)
            {
                if (!image.enabled) image.enabled = true;
                // 热区全靠这张 Image：透明但仍吃点击，尺寸一点没变。
                if (!image.raycastTarget) image.raycastTarget = true;
                // 不关过渡的话，鼠标一移上去 Button 就把 highlightedColor 乘回来，深红块又冒出来了。
                if (button.transition != Selectable.Transition.None) button.transition = Selectable.Transition.None;

                if (minimal)
                {
                    ThemeUi.ApplySquare(image);
                    if (image.color != ThemeUi.Clear) image.color = ThemeUi.Clear;
                }
                else
                {
                    ThemeUi.ApplyRounded(image, RoundRadius.Md);
                    var wantFill = selected ? ThemeUi.Tokens.PlateHover : ThemeUi.Tokens.PlateIdle;
                    if (image.color != wantFill) image.color = wantFill;
                }
            }

            // Classic 克隆按钮若原本没有描边，补挂一层主题细边（记在 _extraOutlineAdded 里，Vanilla 时摘掉）。
            if (outline == null && !minimal)
            {
                outline = button.gameObject.AddComponent<Outline>();
                outline.effectDistance = new Vector2(ThemeUi.StrokeWidthHairline, -ThemeUi.StrokeWidthHairline);
                outline.useGraphicAlpha = true;
                _extraOutlineAdded.Add(button);
                _outlineCache.Remove(button);
            }

            if (outline != null)
            {
                var wantBorder = minimal ? ThemeUi.Clear : ((selected) ? ThemeUi.Tokens.Outline : ThemeUi.Tokens.OutlineVariant);
                if (outline.effectColor != wantBorder) outline.effectColor = wantBorder;
                if (!outline.enabled) outline.enabled = true;
            }

            // 克隆按钮自带原版的选中高亮图形：两套主题都由我们自己的底块/横线表达选中，收起原版高亮。
            var highlight = button.transform.Find("SelectionHighlight");
            if (highlight != null && highlight.gameObject.activeSelf) highlight.gameObject.SetActive(false);

            for (int i = 0; i < labels.Length; i++)
            {
                var l = labels[i];
                if (l == null) continue;
                if (l.color != ThemeUi.AccentText) l.color = ThemeUi.AccentText;
                // 主题只改字色，字距/字重/描边照旧恢复原版（克隆按钮的字体同样属于本地化中文）。
                FontGuard.RestoreSpacing(l);
                FontGuard.RestoreStyle(l);
                FontGuard.RestoreEdge(l);

                // 原生按钮都剥掉了 "> " 前缀，克隆按钮也要剥，否则同一列字对不齐。
                var raw = (i == 0 && !string.IsNullOrEmpty(look.RawText)) ? look.RawText : l.text;
                if (!string.IsNullOrEmpty(raw))
                {
                    var want = raw.TrimStart();
                    if (want.StartsWith(">"))
                    {
                        want = want.Substring(1).TrimStart();
                    }
                    if (want != l.text) l.text = want;
                }
            }

            BaconStyle.RefreshUnderline(button, minimal && selected, label);
        }

        /// <summary>清掉已经销毁的克隆按钮快照，还活着的一条都不动。</summary>
        private static void RemoveDeadExtraLooks()
        {
            if (_extraLook.Count == 0) return;

            var dead = new List<Button>();
            foreach (var pair in _extraLook)
            {
                if (pair.Key == null) dead.Add(pair.Key);
            }

            for (int i = 0; i < dead.Count; i++) _extraLook.Remove(dead[i]);
        }

        /// <summary>
        /// 把克隆按钮的身份写进日志：名字、父级、层级路径、文本、组件构成。
        /// 「模组配置」是别的模组造的对象，没有源码可查，只能实机把层级和组件摊开来看清楚它是什么。
        /// </summary>
        private static void LogExtraIdentity()
        {
            if (_extra.Count == 0) return;

            foreach (var b in _extra)
            {
                if (b == null) continue;

                var label = b.GetComponentInChildren<TextMeshProUGUI>(true);
                var image = b.GetComponent<Image>();
                var outline = b.GetComponent<Outline>();
                var rt = b.transform as RectTransform;

                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 克隆按钮识别: name=" + b.name
                    + " path=" + PathOf(b.transform)
                    + " parent=" + (b.transform.parent != null ? b.transform.parent.name : "-")
                    + " sibling=" + b.transform.GetSiblingIndex() + "/" + (b.transform.parent != null ? b.transform.parent.childCount : 0)
                    + " text=" + (label != null ? label.text : "-")
                    + " 字号=" + (label != null ? label.fontSize.ToString("F1") : "-")
                    + " image=" + (image != null ? image.color.ToString() : "无")
                    + " outline=" + (outline != null ? outline.effectColor.ToString() : "无")
                    + " transition=" + b.transition
                    + " size=" + (rt != null ? rt.sizeDelta.ToString() : "-")
                    + " onClick持久监听=" + b.onClick.GetPersistentEventCount());
            }
        }

        /// <summary>去掉原版按钮文字前的 "&gt; " 标记，保留纯文字。</summary>
        private static void StripArrows()
        {
            if (!LethalMenuUIPlugin.CfgStripArrow.Value) return;

            foreach (var button in _buttons)
            {
                if (button == null) continue;

                // 文字被自定义配置接管了就别再剥前缀，否则用户自己写的 "> " 会被当成原版标记吃掉。
                BepInEx.Configuration.ConfigEntry<string> entry;
                if (_textEntries.TryGetValue(button, out entry) && !string.IsNullOrEmpty(entry.Value)) continue;

                var labels = LabelsOf(button);
                var label = labels.Length > 0 ? labels[0] : null;
                if (label == null) continue;

                var text = label.text;
                if (string.IsNullOrEmpty(text)) continue;

                // 头一次看到的这段文字就是"原版原文"（含 "> " 前缀），存一份给 Vanilla 还原用。
                if (!_nativeLabels.ContainsKey(button)) _nativeLabels[button] = text;

                // 文字没变就别再 TrimStart：那是每帧 6 次字符串分配，白给 GC 交学费。
                string seen;
                if (_rawText.TryGetValue(button, out seen) && seen == text) continue;
                _rawText[button] = text;

                var trimmed = text.TrimStart();
                if (trimmed.StartsWith(">")) trimmed = trimmed.Substring(1).TrimStart();
                if (trimmed != text)
                {
                    label.text = trimmed;
                }
            }
        }

        /// <summary>
        /// 按按钮名找到它对应的文本配置项。不是原版那 6 个按钮（比如别的模组克隆出来的）就返回 null，
        /// 免得把第三方按钮的文字也一起改掉。
        /// </summary>
        private static BepInEx.Configuration.ConfigEntry<string> TextEntryFor(string buttonName)
        {
            if (string.IsNullOrEmpty(buttonName)) return null;

            var n = buttonName.ToLowerInvariant();
            if (n.StartsWith("hostbutton")) return LethalMenuUIPlugin.CfgTextHost;
            if (n.StartsWith("joinacrew")) return LethalMenuUIPlugin.CfgTextJoin;
            if (n.StartsWith("startlan")) return LethalMenuUIPlugin.CfgTextLan;
            if (n.StartsWith("settingsbutton")) return LethalMenuUIPlugin.CfgTextSettings;
            if (n.StartsWith("credits")) return LethalMenuUIPlugin.CfgTextCredits;
            if (n.StartsWith("quitbutton")) return LethalMenuUIPlugin.CfgTextQuit;
            return null;
        }

        /// <summary>
        /// 把配置里的自定义文字顶到按钮上。每帧只做几次字符串比较，文字没变就一次赋值都不做；
        /// 配置留空表示「用游戏原文」，这时把接管前记下的原文还回去。
        /// </summary>
        private static void ApplyTextOverrides()
        {
            // Vanilla：原版不改变 —— 自定义文字同样属于"改变"，一笔都不写。
            if (ThemeUi.Vanilla) return;

            foreach (var button in _buttons)
            {
                if (button == null) continue;

                BepInEx.Configuration.ConfigEntry<string> entry;
                if (!_textEntries.TryGetValue(button, out entry)) continue;

                var labels = LabelsOf(button);
                if (labels.Length == 0) continue;

                string custom = entry.Value;
                string want;
                if (string.IsNullOrEmpty(custom))
                {
                    // 没填自定义文字：把接管前记下的原文还回去（不猜原文，只还自己存过的）。
                    if (!_origText.TryGetValue(button, out want)) continue;
                    _origText.Remove(button);
                    _rawText.Remove(button);   // 还原后交回 StripArrows 正常处理
                    if (string.IsNullOrEmpty(want)) continue;
                }
                else
                {
                    // 第一次接管时把原版文字记下来，用户将来清空配置就靠它还原。
                    if (!_origText.ContainsKey(button)) _origText[button] = FirstText(labels);
                    // 顺手写进脏检查缓存，别让 StripArrows 把用户自己写的 "> " 当原版标记剥掉。
                    _rawText[button] = custom;
                    want = custom;
                }

                // Host 有两个标签（原版那层被藏起来 + 自己叠的一层），只写一个会被同步逻辑覆盖回去，
                // 所以这里整组一起写。
                foreach (var l in labels)
                {
                    if (l == null) continue;
                    if (l.text != want) l.text = want;
                }
            }
        }

        /// <summary>按钮上第一段非空的文字，用来当作"原版文字"存档。</summary>
        private static string FirstText(TextMeshProUGUI[] labels)
        {
            if (labels == null) return null;
            foreach (var l in labels)
            {
                if (l != null && !string.IsNullOrEmpty(l.text)) return l.text;
            }
            return null;
        }
    }

    /// <summary>
    /// 启动界面改造：标题与线上/局域网按钮、确认按钮统一水平居中。
    /// </summary>
    internal static class LaunchUi
    {
        private static PreInitSceneScript _script;
        private static float _nextScan;

        internal static IEnumerator Loop()
        {
            while (true)
            {
                Tick();
                yield return null;
            }
        }
        internal static void Tick()
        {
            TickCalls++;

            // Vanilla：原版不改变 —— 启动页的标题居中、在线/局域网按钮横排同样是「改变」，
            // 这里与主菜单保持同一套口径，一笔都不写。
            if (!LethalMenuUIPlugin.CfgCenterLaunch.Value || ThemeUi.Vanilla) return;

            // 横排开关一改，下一帧就得重排，不能让用户等一个巡检周期。
            bool horizontalNow = LethalMenuUIPlugin.CfgLaunchHorizontal.Value;
            if (horizontalNow != _lastHorizontal)
            {
                _lastHorizontal = horizontalNow;
                _nextApply = 0f;
            }

            // 扫描要花 0.3ms 左右，绝不能每帧来一次。留意这里不能写 `_script == null || 到点`：
            // 一旦启动页消失（进主菜单），_script 永远是 null，那个短路会让扫描退回每帧一次，
            // 实测正是它把启动页分项卡在 0.36ms/帧。找不到脚本时只是把巡检间隔缩短，靠时间戳兜住。
            float now = Time.unscaledTime;
            if (now >= _nextScan)
            {
                PerfProbe.SubStart();
                // 没抓到脚本用 0.25 秒的短间隔（启动页一出现立刻接管），抓到后降到 1 秒巡检。
                _nextScan = now + (_script == null ? 0.25f : 1f);
                var found = UnityEngine.Object.FindObjectOfType<PreInitSceneScript>();
                if (found != _script)
                {
                    _script = found;
                    _modePanel = null;
                    _onlineBtn = null;
                    _lanBtn = null;
                    _confirmLabel = null;
                    _nextApply = 0f;
                }
                PerfProbe.SubStop(PerfProbe.SecLaunchScan);
            }
            if (_script == null) { StatNoScript++; return; }

            // 启动页的排版是静态的：锚点、尺寸一旦定下来，每帧再算一遍纯属白热。
            // 改成「需要时立刻排一次，之后每 0.5 秒巡检一次」，分辨率变化或面板被重建
            // 也能在一个巡检周期内自愈。
            if (now < _nextApply) { StatThrottle++; return; }
            _nextApply = now + SettleInterval;
            LaunchRuns++;
            if (!_gateLogged)
            {
                _gateLogged = true;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 启动页排版改为巡检模式，间隔 " + SettleInterval.ToString("F2") + "s");
            }

            CenterText(_script.headerText);

            var container = _script.launchSettingsPanelsContainer;
            if (container != null)
            {
                // Transform.Find 是字符串路径查找，每帧 3 次纯属白花，抓到一次就存下来。
                if (_modePanel == null) _modePanel = container.transform.Find("LANOrOnline");
                if (_modePanel != null)
                {
                    if (_onlineBtn == null) _onlineBtn = _modePanel.Find("OnlineButton");
                    if (_lanBtn == null) _lanBtn = _modePanel.Find("LANButton");
                    if (LethalMenuUIPlugin.CfgLaunchHorizontal.Value) LayoutHorizontal(_modePanel);
                    else
                    {
                        CenterTitle(_modePanel);
                        CenterButton(_onlineBtn);
                        CenterButton(_lanBtn);
                    }
                }
            }

            var confirm = _script.continueButton;
            if (confirm != null)
            {
                CenterButton(confirm.transform);
                // GetComponentInChildren 每帧调用会分配数组，抓到引用存下来。
                if (_confirmLabel == null) _confirmLabel = confirm.GetComponentInChildren<TextMeshProUGUI>(true);
                CenterText(_confirmLabel);
            }

            if (Time.unscaledTime >= _nextDiag)
            {
                // 启动界面同样有诊断转储（含拼串和落盘），头几次密集，之后降到 30 秒。
                _nextDiag = Time.unscaledTime + (_diagCount < 3 ? 1f : 30f);
                _diagCount++;
                Diag(container != null ? container.transform : null);
            }
        }

        private static Transform _modePanel;
        private static Transform _onlineBtn;
        private static Transform _lanBtn;
        private static float _nextDiag;
        private static int _diagCount;
        private static bool _shot;

        // 巡检周期：启动界面排好后每 0.5 秒复核一次，够快能自愈，又不至于每帧重排。
        private const float SettleInterval = 0.5f;
        private static float _nextApply;
        private static bool _lastHorizontal;
        private static TMP_Text _confirmLabel;
        private static bool _gateLogged;

        // 真正执行启动页排版的累计次数，供性能探针核对节流是否生效。
        internal static long LaunchRuns;
        internal static long TickCalls;
        internal static long StatNoScript;
        internal static long StatThrottle;

        private static void Diag(Transform container)
        {
            if (!LethalMenuUIPlugin.CfgDumpUi.Value) return;

            try
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("time=" + Time.unscaledTime.ToString("F2"));
                var header = _script.headerText;
                sb.AppendLine("header=" + (header != null ? header.text + " pos=" + header.rectTransform.anchoredPosition + " size=" + header.rectTransform.sizeDelta + " align=" + header.alignment + " wrap=" + header.enableWordWrapping + " fs=" + header.fontSize.ToString("F1") + " anchor=" + header.rectTransform.anchorMin : "null"));
                if (container != null)
                {
                    var panel = container.Find("LANOrOnline");
                    sb.AppendLine("panel=" + (panel != null));
                    if (panel != null)
                    {
                        foreach (var nm in new string[] { "OnlineButton", "LANButton" })
                        {
                            var t = panel.Find(nm);
                            var r = t as RectTransform;
                            sb.AppendLine("  " + nm + " " + (r != null ? "pos=" + r.anchoredPosition + " size=" + r.sizeDelta + " anchor=" + r.anchorMin + " pivot=" + r.pivot : "null"));
                            var lb = t != null ? t.GetComponentInChildren<TMPro.TextMeshProUGUI>(true) : null;
                            sb.AppendLine("    label " + (lb != null ? "text=" + lb.text + " size=" + lb.rectTransform.sizeDelta + " fs=" + lb.fontSize.ToString("F1") + " wrap=" + lb.enableWordWrapping + " align=" + lb.alignment : "null"));
                        }
                        for (int i = 0; i < panel.childCount; i++)
                        {
                            var ch = panel.GetChild(i);
                            var lbl = ch.GetComponent<TMPro.TextMeshProUGUI>();
                            if (lbl != null) sb.AppendLine("  title " + ch.name + " pos=" + lbl.rectTransform.anchoredPosition + " align=" + lbl.alignment + " anchor=" + lbl.rectTransform.anchorMin);
                        }
                    }
                }
                System.IO.File.WriteAllText(System.IO.Path.Combine(LethalMenuUIPlugin.DumpDir, "diag_launch.txt"), sb.ToString());

                if (!_shot)
                {
                    _shot = true;
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(LethalMenuUIPlugin.DumpDir, "shot_launch.png"));
                }
            }
            catch (Exception e)
            {
                ThemeUi.LogIfChanged("[LethalMenuUI] 主菜单着色异常已被兜住：" + e.GetType().Name);
            }
        }

        /// <summary>
        /// 水平排列：左边「线上模式」、右边「局域网」，两键同一水平线；(推荐) 标签下沉到线上键正下方一行。
        /// 最上面那一行留给 "Launch mode:" 标题，所以整块从上到下依次是：标题 → 模式按钮行 → (推荐) → 确认按钮。
        /// </summary>
        private static void LayoutHorizontal(Transform panel)
        {
            var online = _onlineBtn as RectTransform;
            var lan = _lanBtn as RectTransform;
            if (online == null || lan == null) return;

            // 两个键都按同一标准尺寸排，否则一宽一窄排出来的行会歪。原版约 160x24。
            float width = Mathf.Max(Extent(online.rect.width, 160f, 2000f), Extent(lan.rect.width, 160f, 2000f));
            float height = Mathf.Min(Mathf.Max(Extent(online.rect.height, 26f, 200f), Extent(lan.rect.height, 26f, 200f)), 40f);
            float gap = Mathf.Max(0f, LethalMenuUIPlugin.CfgLaunchGap.Value);

            // 原版是上下两行（相差约 46px），这里取两者 y 的中点当行基准，改完整体不会往上/往下跳。
            float rowY = Mathf.Round((online.anchoredPosition.y + lan.anchoredPosition.y) * 0.5f);
            float step = width * 0.5f + gap * 0.5f;

            PlaceButton(online, new Vector2(-step, rowY), width, height);
            PlaceButton(lan, new Vector2(step, rowY), width, height);

            // 标题顶到模式行上方，留 8px 内间距 + 半行高。
            CenterTitleAt(panel, rowY + height * 0.5f + 8f + 12f);

            // (推荐) 原版横挂在「线上」按钮内部 x=120 处，水平居中后正好压住 "Online" 字样。
            // 这里把它收窄成按钮同宽、贴到线上键下沿外面一行，垂直分层后就不会互相压字。
            var rec = FindRecommended(panel, online);
            if (rec != null)
            {
                var center = new Vector2(0.5f, 0.5f);
                if (rec.pivot != center) rec.pivot = center;
                if (rec.anchorMin != center) rec.anchorMin = center;
                if (rec.anchorMax != center) rec.anchorMax = center;
                var size = new Vector2(width, 14f);
                if (rec.sizeDelta != size) rec.sizeDelta = size;

                // 它是 OnlineButton 的子节点，坐标就相对按钮中心，直接往下压半个按钮高 + 间距。
                var pos = new Vector2(0f, -(height * 0.5f + 9f));
                if ((rec.anchoredPosition - pos).sqrMagnitude > 0.01f) rec.anchoredPosition = pos;

                var label = rec.GetComponent<TextMeshProUGUI>();
                if (label != null)
                {
                    if (label.alignment != TextAlignmentOptions.Center) label.alignment = TextAlignmentOptions.Center;
                    if (label.enableWordWrapping) label.enableWordWrapping = false;
                }
            }
        }

        /// <summary>(推荐) 标签挂在按钮内部；真找不到再去面板和上一层兜底。</summary>
        private static RectTransform FindRecommended(Transform panel, Transform online)
        {
            var inButton = online != null ? online.Find("recommendedText") as RectTransform : null;
            if (inButton != null) return inButton;

            if (panel != null)
            {
                var direct = panel.Find("recommendedText") as RectTransform;
                if (direct != null) return direct;
                if (panel.parent != null) return panel.parent.Find("recommendedText") as RectTransform;
            }
            return null;
        }

        private static float Extent(float value, float fallback, float max)
        {
            if (value <= 1f || value > max) return fallback;
            return value;
        }

        /// <summary>把按钮摆到指定锚点位置 + 统一尺寸，并顺手把里面的文字居中收好。</summary>
        private static void PlaceButton(RectTransform rect, Vector2 pos, float width, float height)
        {
            if (rect == null) return;

            var center = new Vector2(0.5f, 0.5f);
            if (rect.pivot != center) rect.pivot = center;
            if (rect.anchorMin != center) rect.anchorMin = center;
            if (rect.anchorMax != center) rect.anchorMax = center;

            var size = new Vector2(width, height);
            if (rect.sizeDelta != size) rect.sizeDelta = size;
            if ((rect.anchoredPosition - pos).sqrMagnitude > 0.01f) rect.anchoredPosition = pos;

            // Online/LAN 里各有一份文字（选中态显示带 ">" 的那份），全部居中并压进按钮宽度内。
            // (Recommended) 由 LayoutHorizontal 单独摆位，这里跳过，免得两边写法不同每帧互相对着改。
            var labels = rect.GetComponentsInChildren<TextMeshProUGUI>(true);
            if (labels != null)
            {
                foreach (var label in labels)
                {
                    if (label == null) continue;
                    if (label.transform.name.StartsWith("recommended", System.StringComparison.OrdinalIgnoreCase)) continue;
                    CenterText(label);
                }
            }
        }

        /// <summary>标题放到指定高度（面板局部坐标），x 居左/右都归到中间。</summary>
        private static void CenterTitleAt(Transform panel, float y)
        {
            if (panel == null) return;
            for (int i = 0; i < panel.childCount; i++)
            {
                var label = panel.GetChild(i).GetComponent<TextMeshProUGUI>();
                if (label == null) continue;
                CenterText(label);
                var rect = label.rectTransform;
                var pos = rect.anchoredPosition;
                if (Mathf.Abs(pos.y - y) > 0.5f) rect.anchoredPosition = new Vector2(pos.x, y);
            }
        }

        /// <summary>"Launch mode:" 标题：面板下直属的文本，居中显示。</summary>
        private static void CenterTitle(Transform panel)
        {
            for (int i = 0; i < panel.childCount; i++)
            {
                var child = panel.GetChild(i);
                var label = child.GetComponent<TextMeshProUGUI>();
                if (label == null) continue;
                CenterText(label);
            }
        }

        private static void CenterText(TMP_Text label)
        {
            if (label == null) return;
            var rect = label.rectTransform;

            // 原版文字框多是 stretch 锚点，宽高只存在于 rect 里：
            // 1) 只改 anchor 不补 sizeDelta → 宽度塌陷成 0，TMP 就一个字一行竖着排；
            // 2) 上下也是 stretch 时 rect.height 是个极大值（实测 217080），写回 sizeDelta 会把框撑爆。
            float fontSize = label.fontSize > 0.5f ? label.fontSize : 24f;
            float width = rect.rect.width;
            if (width <= 1f) width = rect.sizeDelta.x;
            if (width <= 1f || width > 2000f) width = 600f;
            float height = rect.rect.height;
            if (height <= 1f) height = rect.sizeDelta.y;
            float maxHeight = fontSize * 1.8f;
            if (height <= 1f || height > maxHeight) height = maxHeight;

            // 这几行必须条件写：anchor/pivot/sizeDelta 一旦被写，Unity 立刻把整个 Canvas 标脏，
            // 而这些值稳定后每帧都是同一份，无条件写等于每帧强制重建一次布局，白白吃掉帧时间。
            var center = new Vector2(0.5f, 0.5f);
            if (rect.pivot != center) rect.pivot = center;
            if (rect.anchorMin != center) rect.anchorMin = center;
            if (rect.anchorMax != center) rect.anchorMax = center;
            var size = new Vector2(width, height);
            if (rect.sizeDelta != size) rect.sizeDelta = size;

            var pos = rect.anchoredPosition;
            if (Mathf.Abs(pos.x) > 0.5f) rect.anchoredPosition = new Vector2(0f, pos.y);

            if (label.alignment != TextAlignmentOptions.Center) label.alignment = TextAlignmentOptions.Center;
            if (label.enableWordWrapping) label.enableWordWrapping = false;
            if (label.overflowMode != TextOverflowModes.Overflow) label.overflowMode = TextOverflowModes.Overflow;
        }

        private static void CenterButton(Transform button)
        {
            if (button == null) return;
            var rect = button as RectTransform;
            if (rect == null) return;

            // 按钮本体同样要保住尺寸，否则改了 anchor 后整块会缩成一条线；高度也要夹，避免 stretch 巨大值撑爆。
            float width = rect.rect.width;
            if (width <= 1f) width = rect.sizeDelta.x;
            if (width <= 1f || width > 2000f) width = 320f;
            float height = rect.rect.height;
            if (height <= 1f) height = rect.sizeDelta.y;
            if (height <= 1f || height > 200f) height = 30f;

            var center = new Vector2(0.5f, 0.5f);
            if (rect.pivot != center) rect.pivot = center;
            if (rect.anchorMin != center) rect.anchorMin = center;
            if (rect.anchorMax != center) rect.anchorMax = center;
            var size = new Vector2(width, height);
            if (rect.sizeDelta != size) rect.sizeDelta = size;

            var pos = rect.anchoredPosition;
            if (Mathf.Abs(pos.x) > 0.5f) rect.anchoredPosition = new Vector2(0f, pos.y);

            CenterText(button.GetComponentInChildren<TextMeshProUGUI>(true));
        }
    }
}

















