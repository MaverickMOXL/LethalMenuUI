using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalMenuUI
{
    /// <summary>
    /// 右上角按键指引（行走 / 冲刺 / 扫描 / 动作菜单 / 随机动作）的双主题适配。
    ///
    /// 这些提示挂在 HUD Canvas 的 TopRightCorner、ThirdPersonEmotesControlTips 下，
    /// 原版是半透白字直接压在游戏画面上：遇到亮天花板、白墙、爆闪灯就整行糊掉，
    /// 而它们又是玩家随时要看的操作信息，属于"提示"层级里最需要可读性的一类。
    ///
    /// 但可读性只能靠颜色解决，不能碰字形：
    /// Minimal 只把字色提到接近纯白，位置、字号、字距、字重、字体资源、描边（材质层）一律不动；
    /// 中文字体是 SDF 图集，描边加宽会把笔画之间的空隙填平，观感立刻变成"变粗、发虚、像发光"，
    /// 这属于改变字形，不在允许范围内，所以这里连描边都不写，还要把历史版本写进去的描边恢复原版。
    /// Classic：把缓存的原字色写回，并同样把字体与描边恢复原版。
    ///
    /// 配色与动效：提亮目标色统一取 ThemeUi.Tokens.ControlTipText，alpha 仍沿用原版；
    /// 从原色到令牌色的这一次变化走 UiMotion 状态过渡器（EmphasizedDecelerate），
    /// 提示出现时是淡上来的而不是硬跳一下。切回 Vanilla 时先停表摘下过渡器，
    /// 再把首次见到的原字色直接写回，保证不残留任何主题色通道。
    /// </summary>
    internal static class ControlTipsUi
    {
        private const string TipsRootName = "TopRightCorner";
        private const string EmotesRootName = "ThirdPersonEmotesControlTips";

        private sealed class Snap
        {
            internal TMP_Text Text;
            internal Color Color;
            internal bool Applied;

            // 每条指引自己的颜色过渡器：只在「原色 → 令牌色」这一步用，
            // 惰性创建，切回 Vanilla 时停表并置空，避免通道继续往原版文字写主题色。
            internal StateTransition State;
        }

        private static readonly Dictionary<TMP_Text, Snap> _tips = new Dictionary<TMP_Text, Snap>();
        private static float _nextScan;
        private static float _nextFullScan;
        private static readonly List<Transform> _roots = new List<Transform>(4);
        private static string _lastLogged = string.Empty;

        /// <summary>
        /// 诊断用：导出每个指引文字的当前颜色 / 描边与父链上的 CanvasGroup 透明度，
        /// 用来区分"偏淡"是文字色被游戏刷回，还是被上层 CanvasGroup 整体压暗。
        /// </summary>
        internal static string Dump(string dir)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("按键指引诊断 缓存 " + _tips.Count + " 个");
            int i = 0;
            foreach (var pair in _tips)
            {
                i++;
                var t = pair.Key;
                if (t == null)
                {
                    sb.AppendLine("#" + i + " 已销毁");
                    continue;
                }

                sb.AppendLine("#" + i + " '" + (t.text ?? string.Empty).Replace("\n", " ") + "' color=("
                    + t.color.r.ToString("F2") + "," + t.color.g.ToString("F2") + "," + t.color.b.ToString("F2") + ","
                    + t.color.a.ToString("F2") + ") outline=" + t.outlineWidth.ToString("F2") + " active=" + t.gameObject.activeInHierarchy);
                sb.AppendLine("   font=" + (t.font != null ? t.font.name : "null")
                    + " size=" + t.fontSize.ToString("F1")
                    + " auto=" + (t.enableAutoSizing ? "Y" : "N")
                    + " style=" + t.fontStyle + " spacing=" + t.characterSpacing.ToString("F2"));
                var corners = new Vector3[4];
                t.rectTransform.GetWorldCorners(corners);
                Vector3 bl = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
                Vector3 tr = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
                sb.AppendLine("   screen=(" + Mathf.RoundToInt(bl.x) + "," + Mathf.RoundToInt(bl.y) + ")-("
                    + Mathf.RoundToInt(tr.x) + "," + Mathf.RoundToInt(tr.y) + ")");
                var node = t.transform;
                while (node != null)
                {
                    var cg = node.GetComponent<CanvasGroup>();
                    if (cg != null)
                    {
                        sb.AppendLine("   CG " + node.name + " alpha=" + cg.alpha.ToString("F2"));
                    }

                    var cv = node.GetComponent<Canvas>();
                    if (cv != null)
                    {
                        sb.AppendLine("   Canvas " + node.name + " sortingOrder=" + cv.sortingOrder);
                    }

                    node = node.parent;
                }
            }

            string file = System.IO.Path.Combine(dir, "tips.txt");
            System.IO.File.WriteAllText(file, sb.ToString(), System.Text.Encoding.UTF8);
            return file;
        }

        internal static void Reset()
        {
            DetachStates();
            _tips.Clear();
            _nextScan = 0f;
            _lastLogged = string.Empty;
        }

        /// <summary>把所有指引的过渡器停表摘下：重新收集或场景重载时收口，避免通道写向已销毁的节点。</summary>
        private static void DetachStates()
        {
            foreach (var pair in _tips)
            {
                var snap = pair.Value;
                if (snap == null || snap.State == null)
                {
                    continue;
                }

                snap.State.Finish();
                snap.State = null;
            }
        }

        internal static void Tick()
        {
            float now = Time.unscaledTime;
            if (now < _nextScan)
            {
                return;
            }

            _nextScan = now + 1f;
            try
            {
                // 性能：缓存里的指引文字都还活着时不再全场景扫描（原先每 1 秒扫所有 Canvas 下的全部 Transform），
                // 只在缓存为空、有节点被场景销毁、或 10 秒兜底复查时重新收集。
                if (NeedsScan(now))
                {
                    Scan(now);
                }

                // 每次都走 Dress：Styled 时统一提亮到暖白，切回 Vanilla 时把原字色写回（以前只在 Styled 时调用，
                // Minimal → Vanilla 会留下被改过的字色）。
                Dress();
            }
            catch (Exception ex)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 按键指引样式异常: " + ex.GetType().Name + " " + ex.Message);
            }
        }

        private static bool NeedsScan(float now)
        {
            if (_tips.Count == 0 || now >= _nextFullScan)
            {
                return true;
            }

            foreach (var pair in _tips)
            {
                if (pair.Key == null)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 找齐指引文字。这些节点随机场景重载会重建，所以按父节点名重新收集，
        /// 已缓存的对象若被销毁则自动从字典里剔除。
        /// 性能：只遍历「当前激活的 Canvas」，每个 Canvas 只取一次 Transform 数组，
        /// 单趟匹配两个根名（原先对每个 Canvas 调两次 GetComponentsInChildren，还会扫到未激活 Canvas）。
        /// </summary>
        private static void Scan(float now)
        {
            if (_tips.Count > 0)
            {
                foreach (var pair in _tips)
                {
                    if (pair.Key == null)
                    {
                        DetachStates();
                        _tips.Clear();
                        _roots.Clear();
                        break;
                    }
                }
            }

            _nextFullScan = now + 10f;

            var canvases = UnityEngine.Object.FindObjectsOfType<Canvas>();
            int found = 0;
            for (int i = 0; i < canvases.Length; i++)
            {
                var canvas = canvases[i];
                if (canvas == null || !canvas.isActiveAndEnabled)
                {
                    continue;
                }

                var children = canvas.GetComponentsInChildren<Transform>(true);
                for (int j = 0; j < children.Length; j++)
                {
                    var node = children[j];
                    if (node == null)
                    {
                        continue;
                    }

                    string nodeName = node.name;
                    if (nodeName != TipsRootName && nodeName != EmotesRootName)
                    {
                        continue;
                    }

                    if (_roots.Count < 16 && !_roots.Contains(node))
                    {
                        _roots.Add(node);
                    }

                    var labels = node.GetComponentsInChildren<TMP_Text>(true);
                    for (int k = 0; k < labels.Length; k++)
                    {
                        var label = labels[k];
                        if (label == null)
                        {
                            continue;
                        }

                        found++;
                        if (!_tips.ContainsKey(label))
                        {
                            _tips[label] = new Snap
                            {
                                Text = label,
                                Color = label.color,
                                Applied = false
                            };
                        }
                    }
                }
            }

            string signature = "指引文字 " + found + " 个";
            if (signature != _lastLogged)
            {
                _lastLogged = signature;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 按键" + signature + (found == 0 ? "（当前场景无）" : "，已统一提亮为暖白"));
                if (found > 0)
                {
                    LogDetail();
                }
            }
        }

        /// <summary>
        /// 实机验证用：把每条按键指引的字体资源 / 字号 / 字重 / 描边 / 材质层参数打进日志，
        /// 用来证明「行动菜单：[M]」这类中文提示和其它提示走的是同一套原版字形，
        /// 也用来直接回答"字体到底被改了什么"。
        /// </summary>
        private static void LogDetail()
        {
            int n = 0;
            foreach (var pair in _tips)
            {
                var t = pair.Key;
                if (t == null)
                {
                    continue;
                }

                n++;
                var sb = new System.Text.StringBuilder();
                sb.Append("[LethalMenuUI] 指引#" + n + " '").Append((t.text ?? string.Empty).Replace("\n", " ")).Append("'")
                    .Append(" [").Append(t.name).Append("]")
                    .Append(" 字体=").Append(t.font != null ? t.font.name : "null")
                    .Append(" 字号=").Append(t.fontSize.ToString("F1"))
                    .Append(" 字重=").Append(t.fontStyle)
                    .Append(" 字距=").Append(t.characterSpacing.ToString("F2"))
                    .Append(" 描边=").Append(t.outlineWidth.ToString("F2"))
                    .Append(" 描边色=(").Append(t.outlineColor.r.ToString("F2")).Append(',').Append(t.outlineColor.g.ToString("F2"))
                    .Append(',').Append(t.outlineColor.b.ToString("F2")).Append(',').Append(t.outlineColor.a.ToString("F2")).Append(')')
                    .Append(" 字色=(").Append(t.color.r.ToString("F2")).Append(',').Append(t.color.g.ToString("F2"))
                    .Append(',').Append(t.color.b.ToString("F2")).Append(',').Append(t.color.a.ToString("F2")).Append(')');

                Snap snapOf;
                if (_tips.TryGetValue(t, out snapOf) && snapOf != null)
                {
                    sb.Append(" 原色=(").Append(snapOf.Color.r.ToString("F2")).Append(',').Append(snapOf.Color.g.ToString("F2"))
                        .Append(',').Append(snapOf.Color.b.ToString("F2")).Append(',').Append(snapOf.Color.a.ToString("F2")).Append(')');
                }

                sb.Append(" 显示=").Append(t.gameObject.activeInHierarchy ? "Y" : "N")
                    .Append(" 可见=").Append(t.enabled ? "Y" : "N");
                var corners = new Vector3[4];
                t.rectTransform.GetWorldCorners(corners);
                Vector3 bl = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
                Vector3 tr = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
                sb.Append(" 屏幕=(").Append(Mathf.RoundToInt(bl.x)).Append(',').Append(Mathf.RoundToInt(bl.y))
                    .Append(")-(").Append(Mathf.RoundToInt(tr.x)).Append(',').Append(Mathf.RoundToInt(tr.y)).Append(')');
                var node = t.transform;
                while (node != null)
                {
                    var cg = node.GetComponent<CanvasGroup>();
                    if (cg != null) sb.Append(" CG:").Append(node.name).Append('=').Append(cg.alpha.ToString("F2"));
                    node = node.parent;
                }

                var mat = t.fontMaterial;
                if (mat != null)
                {
                    if (mat.HasProperty("_OutlineWidth")) sb.Append(" matOutl=").Append(mat.GetFloat("_OutlineWidth").ToString("F2"));
                    if (mat.HasProperty("_FaceDilate")) sb.Append(" matDilate=").Append(mat.GetFloat("_FaceDilate").ToString("F2"));
                    if (mat.HasProperty("_GlowColor")) sb.Append(" matGlowA=").Append(mat.GetColor("_GlowColor").a.ToString("F2"));
                }

                LethalMenuUIPlugin.L.LogInfo(sb.ToString());
            }
        }

        private static void Collect(Transform parent, string rootName, ref int found)
        {
            var children = parent.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                var node = children[i];
                if (node == null || node.name != rootName)
                {
                    continue;
                }

                // 本地化之后「行动菜单：[M]」「随机动作：[M]」这类中文提示可能单独成节点，
                // 节点名也不一定还叫 ControlTipN；只按名字白名单挑，就会漏掉其中几条，
                // 结果同一块提示里一半被上色、一半没管，风格反而更不统一。
                // 这里改成把这个根节点下所有 TMP 文字一并纳入。
                var labels = node.GetComponentsInChildren<TMP_Text>(true);
                for (int j = 0; j < labels.Length; j++)
                {
                    var label = labels[j];
                    if (label == null)
                    {
                        continue;
                    }

                    found++;
                    if (!_tips.ContainsKey(label))
                    {
                        _tips[label] = new Snap
                        {
                            Text = label,
                            Color = label.color,
                            Applied = false
                        };
                    }
                }
            }
        }

        private static void Dress()
        {
            // 两套接管主题统一把按键指引提亮到暖白（只换色相，alpha 沿用原版，避免「突然变实/发光」）；
            // Vanilla 把首次见到的原字色写回。描边/字体资源一律恢复原版：动字形会让中文笔画粘连发虚。
            bool styled = ThemeUi.Styled;
            Color want = ThemeUi.Tokens.ControlTipText;
            foreach (var pair in _tips)
            {
                var snap = pair.Value;
                var label = snap.Text;
                if (label == null)
                {
                    continue;
                }

                if (styled)
                {
                    if (snap.Color.a > 0.05f)
                    {
                        want.a = snap.Color.a;
                    }

                    // 提亮这一步交给过渡器：起点就是这条文字当前的颜色，
                    // 所以解析到提示的第一帧表现为「淡到令牌色」，后续复算时目标已到位，通道自然停表。
                    if (label.color != want)
                    {
                        if (snap.State == null)
                        {
                            snap.State = UiMotion.Attach(label);
                        }

                        if (snap.State != null)
                        {
                            snap.State.SetColor(want, UiMotion.SlideDuration, MotionCurve.EmphasizedDecelerate);
                        }
                        else
                        {
                            label.color = want;
                        }
                    }

                    FontGuard.RestoreEdge(label);
                    FontGuard.RestoreFont(label);

                    snap.Applied = true;
                }
                else if (snap.Applied)
                {
                    // 切回 Vanilla：先停表摘下过渡器，再把首次见到的原字色原样写回，
                    // 不给任何主题色通道留下去；描边与字体资源同样还原。
                    if (snap.State != null)
                    {
                        snap.State.Finish();
                        snap.State = null;
                    }

                    if (label.color != snap.Color)
                    {
                        label.color = snap.Color;
                    }

                    FontGuard.RestoreEdge(label);
                    FontGuard.RestoreFont(label);
                    snap.Applied = false;
                }
            }
        }
    }
}
