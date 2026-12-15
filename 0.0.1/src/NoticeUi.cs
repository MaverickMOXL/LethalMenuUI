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
    /// 主题策略：不做主题化。Classic 与 Minimal 一律用首次见到的原值逐项还原，
    /// 即无论玩家选哪套主题，这个弹窗的观感都与未装模组时完全一致（原版深红底、橙字、原版按钮）。
    /// 只回写颜色与 enabled，不改文字内容、不改任何 RectTransform、不增删层级，所以位置、热区、
    /// 点击功能与显示/隐藏逻辑都保持原版。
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
                _panel = panelT.GetComponent<Image>();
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

        private static void Apply()
        {
            if (_root != null)
            {
                RefreshRefs();
            }

            // 提示弹窗不做主题化：这里恒走"还原原版"路径，Minimal 下也保持原版外观。
            // 原版脚本会在显示瞬间改写颜色，所以每个扫描周期仍把原值写回去，只做纠正不做改造。
            Fade(_buttonImage, _buttonImageColor);
            Fade(_selection, _selectionColor);
            Solid(_frame, _frameColor, _frameEnabled);
            Solid(_outer, _outerColor, _outerEnabled);
            Solid(_redFrame, _redColor, _redEnabled);

            // 底块：原版深红半透明底，两套主题都保持原值。
            if (_panel != null)
            {
                var want = _panelColor;
                if (_panel.color != want)
                {
                    _panel.color = want;
                }
            }

            if (_body != null)
            {
                // TMP 字形颜色 = 顶点色 × 材质 FaceColor，两者都还原原值，字形色即原版橙。
                var want = _bodyColor;
                if (_body.color != want)
                {
                    _body.color = want;
                }
                SetFace(_body, _bodyFace);
            }

            if (_buttonLabel != null)
            {
                var want = _buttonLabelColor;
                if (_buttonLabel.color != want)
                {
                    _buttonLabel.color = want;
                }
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
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 提示弹窗保持原版样式（不随主题改装），当前主题=" + _appliedTheme
                    + " 框=" + EscUi.ColorOf(_frame != null ? _frame.color : Color.clear)
                    + " 底=" + EscUi.ColorOf(_panel != null ? _panel.color : Color.clear)
                    + " 红框=" + EscUi.ColorOf(_redFrame != null ? _redFrame.color : Color.clear)
                    + " 文字=" + EscUi.ColorOf(_body != null ? _body.color : Color.clear)
                    + " 按钮字=" + EscUi.ColorOf(_buttonLabel != null ? _buttonLabel.color : Color.clear)
                    + " 选中条=" + EscUi.ColorOf(_selection != null ? _selection.color : Color.clear)
                    + " 按钮底=" + EscUi.ColorOf(_buttonImage != null ? _buttonImage.color : Color.clear));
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
