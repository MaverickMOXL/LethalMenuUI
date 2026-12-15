using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

namespace LethalMenuUI
{
    /// <summary>
    /// 本地化字体护栏。
    ///
    /// LethalMenuUI 只允许改「颜色」。字号、字重（FontStyles）、材质描边（outlineWidth / outlineColor）
    /// 任何一项被动过，中文字形都会变粗或出现发光边——本地化插件换上的中文字体本身笔画更密，
    /// SDF 描边一加宽，笔画间隙就被填平，观感就是「加粗一档 + 边缘发亮」。
    ///
    /// 所以这里把三类会改字形的属性集中收口：首次碰到某个 TMP 时抓一次原版快照，
    /// 之后所有模块只允许「恢复原版」，不再往原版字上写字号 / 字重 / 描边。
    /// 唯一例外是配置里显式把 ButtonFontSize 设成大于 0（ApplySize 会照办）。
    /// </summary>
    internal static class FontGuard
    {
        private sealed class Snap
        {
            internal float Size;
            internal FontStyles Style;
            internal float OutlineWidth;
            internal Color OutlineColor;
            internal TMP_FontAsset Font;
            internal float Spacing;
            internal bool Auto;
            internal float AutoMin;
            internal float AutoMax;
        }

        private static readonly Dictionary<TMP_Text, Snap> _snap = new Dictionary<TMP_Text, Snap>();

        // 豁免名单：LethalMenuUI 自己合成的文字层（例如主菜单 Host 的 LethalMenuUIHostLabel）不是原版标签，
        // 它的排版属性是从兄弟按钮整体克隆来的「已是目标值」，再让 Restore* 按快照掰一遍只会把它
        // 掰回 TMP 默认值（字重、字距、描边全丢），所以在名单里的标签一律跳过恢复。
        private static readonly HashSet<TMP_Text> _exempt = new HashSet<TMP_Text>();

        internal static void Exempt(TMP_Text label)
        {
            if (label != null) _exempt.Add(label);
        }

        internal static bool IsExempt(TMP_Text label)
        {
            return label != null && _exempt.Contains(label);
        }

        /// <summary>
        /// 把标签「当前」的描边参数收进快照，让 RestoreEdge 以它为新基准。
        /// 用在「LethalMenuUI 主动统一字形」之后：先把描边压到目标值，再 Adopt，
        /// 否则每帧 RestoreEdge 会按第一次见到时的旧描边把它掰回去。
        /// </summary>
        internal static void AdoptEdge(TMP_Text label)
        {
            if (label == null || IsExempt(label))
            {
                return;
            }
            Snap snap = Get(label);
            snap.OutlineWidth = label.outlineWidth;
            snap.OutlineColor = label.outlineColor;
        }

        // 历史版本写死过的描边宽度。快照若命中这些值，说明抓到的是被自己污染过的状态，
        // 按原版 0 处理，避免「回退」回退到一个假基准。
        // 历史版本给主菜单统一写死过的字号（原版 Host 19、局域网 17、其余 15），命中即视为污染。
        private const float LegacyMenuSize = 18f;

        private const float LegacyMenuOutline = 0.30f;
        private const float LegacyTipOutline = 0.38f;

        // 历史版本写死过的字距（characterSpacing）。同样属于字形改动：中文字形是方块，
        // 拉开字距整行就散了。命中这些值的快照按各自原版值处理。
        private const float LegacyMenuSpacing = 12f;
        private const float LegacyTipSpacing = 18f;
        private const float LegacyTabSpacing = 8f;
        private const float TabSpacingOriginal = 3f;

        private static Snap Get(TMP_Text label)
        {
            Snap snap;
            if (_snap.TryGetValue(label, out snap))
            {
                return snap;
            }

            snap = new Snap
            {
                Size = label.fontSize,
                Style = label.fontStyle,
                OutlineWidth = label.outlineWidth,
                OutlineColor = label.outlineColor,
                Font = label.font,
                Spacing = label.characterSpacing,
                Auto = label.enableAutoSizing,
                AutoMin = label.fontSizeMin,
                AutoMax = label.fontSizeMax
            };

            bool black = snap.OutlineColor.r < 0.02f && snap.OutlineColor.g < 0.02f && snap.OutlineColor.b < 0.02f;
            bool legacy = Mathf.Abs(snap.OutlineWidth - LegacyMenuOutline) < 0.005f
                          || Mathf.Abs(snap.OutlineWidth - LegacyTipOutline) < 0.005f;
            if (black && legacy)
            {
                snap.OutlineWidth = 0f;
            }

            if (Mathf.Abs(snap.Spacing - LegacyMenuSpacing) < 0.01f || Mathf.Abs(snap.Spacing - LegacyTipSpacing) < 0.01f)
            {
                snap.Spacing = 0f;
            }
            else if (Mathf.Abs(snap.Spacing - LegacyTabSpacing) < 0.01f)
            {
                snap.Spacing = TabSpacingOriginal;
            }

            _snap[label] = snap;
            return snap;
        }

        /// <summary>只恢复描边（材质层），不动字号字重。返回 true 表示确实写回了值。</summary>
        internal static bool RestoreEdge(TMP_Text label)
        {
            if (label == null || IsExempt(label))
            {
                return false;
            }

            var snap = Get(label);
            bool wrote = false;
            if (Mathf.Abs(label.outlineWidth - snap.OutlineWidth) > 0.005f)
            {
                label.outlineWidth = snap.OutlineWidth;
                wrote = true;
            }

            if (label.outlineColor != snap.OutlineColor)
            {
                label.outlineColor = snap.OutlineColor;
                wrote = true;
            }

            return wrote;
        }

        /// <summary>只恢复字重。</summary>
        internal static bool RestoreStyle(TMP_Text label)
        {
            if (label == null || IsExempt(label))
            {
                return false;
            }

            var snap = Get(label);
            if (label.fontStyle != snap.Style)
            {
                label.fontStyle = snap.Style;
                return true;
            }

            return false;
        }

        /// <summary>恢复字体资源（防止任何路径把中文换成兜底字体）。</summary>
        internal static bool RestoreFont(TMP_Text label)
        {
            if (label == null || IsExempt(label))
            {
                return false;
            }

            var snap = Get(label);
            if (snap.Font != null && label.font != snap.Font)
            {
                label.font = snap.Font;
                return true;
            }

            return false;
        }

        /// <summary>只恢复字距（characterSpacing）。字距同样改字形排布，不允许被主题改动。</summary>
        internal static bool RestoreSpacing(TMP_Text label)
        {
            if (label == null || IsExempt(label))
            {
                return false;
            }

            var snap = Get(label);
            if (Mathf.Abs(label.characterSpacing - snap.Spacing) > 0.01f)
            {
                label.characterSpacing = snap.Spacing;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 字号收口：want 小于等于 0 表示「跟随原版」，直接恢复快照；want 大于 0 才允许覆盖。
        /// 返回最终生效的字号。
        /// </summary>
        internal static float ApplySize(TMP_Text label, float want)
        {
            if (label == null)
            {
                return 0f;
            }

            var snap = Get(label);

            // 自动字号也要一起冻结。原版按钮文字开了 Auto Size（Host 19、其余 15 就是它按各自
            // 矩形算出来的，不是写死的常量），LethalMenuUI 改了按钮宽高之后 TMP 会自己重算出一个更大的
            // 字号，屏幕上的中文字就被"放大变粗"——这条路径不写 fontSize，光盯 fontSize 查不出来。
            // 关掉自动字号并把原版实际渲染值写死，字形观感才真正不动。
            if (label.enableAutoSizing)
            {
                label.enableAutoSizing = false;
                label.fontSizeMin = snap.AutoMin;
                label.fontSizeMax = snap.AutoMax;
            }

            // want<=0 时的原则：不主动写字号，只在发现「历史污染值」时才回退。
            // 原版每个按钮的字号并不相同（Host 19、局域网 17、其余 15），且 TMP 会在自身适配
            // 逻辑里改动它，一律回写快照反而会把原版字号按错，所以这里只清历史遗留的 18。
            float target = want > 0f ? want : (Mathf.Abs(label.fontSize - LegacyMenuSize) < 0.01f ? snap.Size : label.fontSize);
            if (Mathf.Abs(label.fontSize - target) > 0.01f)
            {
                label.fontSize = target;
            }

            return target;
        }

        /// <summary>恢复原版的自动字号开关（Classic 分支用）。</summary>
        internal static bool RestoreAutoSize(TMP_Text label)
        {
            if (label == null || IsExempt(label))
            {
                return false;
            }

            var snap = Get(label);
            bool wrote = false;
            if (label.enableAutoSizing != snap.Auto)
            {
                label.enableAutoSizing = snap.Auto;
                wrote = true;
            }

            if (Mathf.Abs(label.fontSizeMin - snap.AutoMin) > 0.01f)
            {
                label.fontSizeMin = snap.AutoMin;
                wrote = true;
            }

            if (Mathf.Abs(label.fontSizeMax - snap.AutoMax) > 0.01f)
            {
                label.fontSizeMax = snap.AutoMax;
                wrote = true;
            }

            return wrote;
        }

        /// <summary>把一条文字的字形相关属性全部恢复原版。</summary>
        internal static void RestoreAll(TMP_Text label)
        {
            if (label == null || IsExempt(label))
            {
                return;
            }

            RestoreFont(label);
            RestoreStyle(label);
            RestoreEdge(label);
            RestoreSpacing(label);
            ApplySize(label, 0f);
            RestoreAutoSize(label);
        }

        internal static void Reset()
        {
            _snap.Clear();
            _exempt.Clear();
        }

        private static bool HasCjk(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return false;
            }

            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] >= 0x4E00 && s[i] <= 0x9FFF)
                {
                    return true;
                }
            }

            return false;
        }

        private static string ColText(Color c)
        {
            return "(" + c.r.ToString("F2") + "," + c.g.ToString("F2") + "," + c.b.ToString("F2") + "," + c.a.ToString("F2") + ")";
        }

        /// <summary>
        /// 材质层只读对照。字形「发粗/发光」不只来自 outlineWidth，也可能来自材质上的描边宽度
        /// （_OutlineWidth）、面膨胀（_FaceDilate）或 underlay/glow。这里只读不写，用来确认是哪一层被改过。
        /// </summary>
        private static string MatText(TMP_Text t)
        {
            Material m;
            try
            {
                m = t.fontSharedMaterial;
            }
            catch (System.Exception)
            {
                return "<读取失败>";
            }

            if (m == null)
            {
                return "<null>";
            }

            var sb = new StringBuilder();
            sb.Append(m.name);
            if (m.HasProperty("_OutlineWidth"))
            {
                sb.Append(" outl=").Append(m.GetFloat("_OutlineWidth").ToString("F2"));
            }

            if (m.HasProperty("_FaceDilate"))
            {
                sb.Append(" dilate=").Append(m.GetFloat("_FaceDilate").ToString("F2"));
            }

            if (m.HasProperty("_UnderlayColor"))
            {
                sb.Append(" under=").Append(m.GetColor("_UnderlayColor").a.ToString("F2"));
            }

            if (m.HasProperty("_GlowColor"))
            {
                sb.Append(" glow=").Append(m.GetColor("_GlowColor").a.ToString("F2"));
            }

            return sb.ToString();
        }

        /// <summary>
        /// 诊断导出：把已接管的每条文字的原版值与当前值并排写出来，直接回答
        /// 「字体到底被改了什么」——字体资源、字号、字重、描边四项逐条对照。
        /// </summary>
        internal static string Dump(string dir)
        {
            var sb = new StringBuilder();
            sb.AppendLine("字体护栏诊断 快照 " + _snap.Count + " 个");
            sb.AppendLine("原版=首次接管时抓到的值；当前=此刻实际生效的值；改=两者不一致");
            int i = 0;
            foreach (var pair in _snap)
            {
                i++;
                var t = pair.Key;
                if (t == null)
                {
                    sb.AppendLine("#" + i + " 已销毁");
                    continue;
                }

                var snap = pair.Value;
                string text = (t.text ?? string.Empty).Replace('\n', ' ');
                if (text.Length > 40)
                {
                    text = text.Substring(0, 40) + "...";
                }

                bool fontChanged = snap.Font != null && t.font != snap.Font;
                // 字号不参与「改」的判定：LethalMenuUI 现在只在用户显式配置时写字号，其余情况一律不碰。
                // 游戏本体（按钮自身适配、本地化换文案后重排）本来就会在接管后改变字号，
                // 例如 Host 按钮英文 "Host" 阶段是 15.2，本地化成「建立主机」后游戏自己算成 19。
                // 这类变动如实标成「外部变动」，不能算成模组污染。
                bool sizeDrift = Mathf.Abs(t.fontSize - snap.Size) > 0.05f;
                bool styleChanged = t.fontStyle != snap.Style;
                bool edgeChanged = Mathf.Abs(t.outlineWidth - snap.OutlineWidth) > 0.005f || t.outlineColor != snap.OutlineColor;
                bool spacingChanged = Mathf.Abs(t.characterSpacing - snap.Spacing) > 0.01f;
                bool any = fontChanged || styleChanged || edgeChanged || spacingChanged;

                sb.AppendLine("#" + i + " '" + text + "' [" + t.name + "] cjk=" + (HasCjk(t.text) ? "Y" : "N") + " 改=" + (any ? "Y" : "N"));
                sb.AppendLine("   font  原版=" + (snap.Font != null ? snap.Font.name : "<null>")
                              + " 当前=" + (t.font != null ? t.font.name : "<null>") + (fontChanged ? "  <改>" : string.Empty));
                sb.AppendLine("   size  原版=" + snap.Size.ToString("F1") + " 当前=" + t.fontSize.ToString("F1")
                              + " auto原版=" + (snap.Auto ? "Y" : "N") + " 当前=" + (t.enableAutoSizing ? "Y" : "N")
                              + (sizeDrift ? "  <外部变动，非本模组写入>" : string.Empty));
                sb.AppendLine("   style 原版=" + snap.Style + " 当前=" + t.fontStyle + (styleChanged ? "  <改>" : string.Empty));
                sb.AppendLine("   edge  原版=" + snap.OutlineWidth.ToString("F2") + "/" + ColText(snap.OutlineColor)
                              + " 当前=" + t.outlineWidth.ToString("F2") + "/" + ColText(t.outlineColor)
                              + (edgeChanged ? "  <改>" : string.Empty));
                sb.AppendLine("   space 原版=" + snap.Spacing.ToString("F2") + " 当前=" + t.characterSpacing.ToString("F2")
                              + (spacingChanged ? "  <改>" : string.Empty));
                sb.AppendLine("   mat   " + MatText(t));
            }

            string file = System.IO.Path.Combine(dir, "fonts.txt");
            System.IO.File.WriteAllText(file, sb.ToString(), System.Text.Encoding.UTF8);
            return file;
        }
    }
}
