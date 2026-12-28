using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalMenuUI
{
    /// <summary>
    /// 全屏 UI 重叠扫描：把当前画面上所有可见的 TMP 文本与 Image 的世界矩形取出来，找两类毛病——
    /// 文本互相压字（T-T），文本被后绘制的实心图片盖住（COVER）。
    /// 截图只能看出「好像糊了」，这里直接给出节点路径、矩形与覆盖率，改代码前先看这份清单。
    /// </summary>
    internal static class UiOverlap
    {
        /// <summary>交叠面积小于这个值（世界像素²）视为无意义，忽略。</summary>
        private const float MinOverlapArea = 600f;

        /// <summary>文本对文本：交叠面积占两者中较小者的比例阈值。</summary>
        private const float MinTextRatio = 0.12f;

        /// <summary>图盖文本：覆盖面积占文本面积的比例阈值。</summary>
        private const float MinCoverRatio = 0.45f;

        /// <summary>图盖文本：图自身 alpha 低于此值不算「盖住」。</summary>
        private const float MinCoverAlpha = 0.5f;

        private sealed class Item
        {
            internal string Path;
            internal Rect R;
            internal Transform T;
            internal Canvas Root;
            internal float Alpha;
            internal int Order;
            internal string Body;
        }

        /// <summary>
        /// 找 rootKey 指定的界面根节点（路径包含即可，取最浅的那个）。
        /// 全场景扫会被游戏内 HUD 的全屏提示刷屏，限定某个界面根再扫，结果才是该界面自己的问题。
        /// </summary>
        private static Transform FindRoot(string rootKey)
        {
            if (string.IsNullOrEmpty(rootKey))
            {
                return null;
            }

            Transform best = null;
            int bestDepth = int.MaxValue;
            var all = UnityEngine.Object.FindObjectsOfType<Transform>();
            for (int i = 0; i < all.Length; i++)
            {
                var tr = all[i];
                if (tr == null || tr.gameObject == null || !tr.gameObject.activeInHierarchy)
                {
                    continue;
                }

                string p = EscUi.PathOf(tr);
                if (p == null || p.IndexOf(rootKey, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                int depth = 0;
                for (var cur = tr; cur != null; cur = cur.parent)
                {
                    depth++;
                }

                if (depth < bestDepth)
                {
                    bestDepth = depth;
                    best = tr;
                }
            }

            return best;
        }

        internal static string Scan(string dir, string tag)
        {
            return Scan(dir, tag, null);
        }

        internal static string Scan(string dir, string tag, string rootKey)
        {
            if (string.IsNullOrEmpty(tag))
            {
                tag = "scan";
            }

            var texts = new List<Item>();
            var images = new List<Item>();
            Transform scope = FindRoot(rootKey);

            // 一次遍历所有 Graphic：原版 Lethal Company 的界面文本用的是 UnityEngine.UI.Text，
            // LethalMenuUI 自建控件用 TMP，两边都得算进文本集合，只认 TMP 会漏掉整屏原版文字。
            var graphics = UnityEngine.Object.FindObjectsOfType<Graphic>();
            for (int i = 0; i < graphics.Length; i++)
            {
                var g = graphics[i];
                if (g == null || g.gameObject == null || !g.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (scope != null && !g.transform.IsChildOf(scope))
                {
                    continue;
                }

                var asTmp = g as TextMeshProUGUI;
                var asText = g as Text;
                if (asTmp != null || asText != null)
                {
                    string body = asTmp != null ? asTmp.text : asText.text;
                    if (string.IsNullOrEmpty(body) || body.Trim().Length == 0)
                    {
                        continue;
                    }

                    var it = Make(g.transform, body);
                    if (it != null)
                    {
                        texts.Add(it);
                    }

                    continue;
                }

                if (!(g is Image) && !(g is RawImage))
                {
                    continue;
                }

                var img = Make(g.transform, null);
                if (img != null)
                {
                    images.Add(img);
                }
            }

            var sb = new StringBuilder();
            sb.Append("### UI OVERLAP SCAN ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))
              .Append(" tag=").Append(tag)
              .Append(" screen=").Append(Screen.width).Append("x").Append(Screen.height)
              .Append(" texts=").Append(texts.Count)
              .Append(" images=").Append(images.Count)
              .AppendLine();

            int coverHits = 0;
            int ttHits = 0;

            for (int i = 0; i < texts.Count; i++)
            {
                var t = texts[i];
                float area = t.R.width * t.R.height;
                if (area <= 1f)
                {
                    continue;
                }

                for (int j = 0; j < images.Count; j++)
                {
                    var im = images[j];
                    if (im.Alpha < MinCoverAlpha)
                    {
                        continue;
                    }

                    if (!DrawnAfter(im, t))
                    {
                        continue;
                    }

                    float overlap = OverlapArea(t.R, im.R);
                    if (overlap < MinOverlapArea)
                    {
                        continue;
                    }

                    float cover = overlap / area;
                    if (cover < MinCoverRatio)
                    {
                        continue;
                    }

                    coverHits++;
                    sb.Append("[COVER] cover=").Append(F(cover))
                      .Append(" text='").Append(Brief(t.Path)).Append('\'')
                      .Append(" body='").Append(BodyBrief(t.Body)).Append('\'')
                      .Append(" rect=").Append(Rect(t.R))
                      .Append(" by='").Append(Brief(im.Path)).Append('\'')
                      .Append(" rect=").Append(Rect(im.R))
                      .Append(" alpha=").Append(F(im.Alpha))
                      .AppendLine();
                }

                for (int j = i + 1; j < texts.Count; j++)
                {
                    var o = texts[j];
                    float ov = OverlapArea(t.R, o.R);
                    if (ov < MinOverlapArea)
                    {
                        continue;
                    }

                    float small = Mathf.Min(area, o.R.width * o.R.height);
                    if (small <= 1f)
                    {
                        continue;
                    }

                    float ratio = ov / small;
                    if (ratio < MinTextRatio)
                    {
                        continue;
                    }

                    ttHits++;
                    sb.Append("[T-T] ratio=").Append(F(ratio))
                      .Append(" a_body='").Append(BodyBrief(t.Body)).Append('\'')
                      .Append(" a='").Append(Brief(t.Path)).Append('\'')
                      .Append(" a_rect=").Append(Rect(t.R))
                      .Append(" b_body='").Append(BodyBrief(o.Body)).Append('\'')
                      .Append(" b='").Append(Brief(o.Path)).Append('\'')
                      .Append(" b_rect=").Append(Rect(o.R))
                      .AppendLine();
                }
            }

            // 诊断段：类型分布 + 前 40 个 Graphic 的明细，扫不到文字时靠这段看出是什么组件画的。
            sb.Append("### GRAPHIC TYPES").AppendLine();
            var stat = new Dictionary<string, int>();
            for (int i = 0; i < graphics.Length; i++)
            {
                var g = graphics[i];
                if (g == null)
                {
                    continue;
                }

                string key = g.GetType().Name + (g.gameObject != null && g.gameObject.activeInHierarchy ? "" : "(inactive)");
                int n;
                stat.TryGetValue(key, out n);
                stat[key] = n + 1;
            }

            foreach (var kv in stat)
            {
                sb.Append("TYPE ").Append(kv.Key).Append(" x").Append(kv.Value).AppendLine();
            }

            int listed = 0;
            for (int i = 0; i < graphics.Length && listed < 40; i++)
            {
                var g = graphics[i];
                if (g == null)
                {
                    continue;
                }

                var rt = g.transform as RectTransform;
                if (rt == null)
                {
                    continue;
                }

                listed++;
                var tmpG = g as TextMeshProUGUI;
                var txtG = g as Text;
                string shown = tmpG != null ? tmpG.text : (txtG != null ? txtG.text : "");
                var cv = g.GetComponentInParent<Canvas>();
                Camera ccam = cv != null && cv.renderMode != RenderMode.ScreenSpaceOverlay ? cv.worldCamera : null;
                sb.Append("G ").Append(g.GetType().Name)
                  .Append(" active=").Append(g.gameObject.activeSelf)
                  .Append(" enabled=").Append(g.enabled)
                  .Append(" a=").Append(F(ChainAlpha(g.transform) * (g != null ? g.color.a : 1f)))
                  .Append(" rect=").Append(Rect(ScreenRect(rt, ccam)))
                  .Append(" text='").Append(BodyBrief(shown)).Append('\'')
                  .Append(" path='").Append(Brief(EscUi.PathOf(g.transform))).Append('\'')
                  .AppendLine();
            }

            sb.Append("COUNT cover=").Append(coverHits).Append(" tt=").Append(ttHits).AppendLine();
            if (coverHits == 0 && ttHits == 0)
            {
                sb.Append("OK 未发现重叠").AppendLine();
            }

            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "uioverlap_" + Safe(tag) + ".txt");
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
            return file;
        }

        /// <summary>
        /// 取 RectTransform 的屏幕像素矩形。
        /// 直接拿世界坐标会踩坑：QuickmenuOverride 这类挂在相机上的 Canvas 世界单位只有 0.3 左右，
        /// 用世界坐标判断「太小」会把整屏文字全过滤掉，统一换成屏幕像素才可比。
        /// </summary>
        private static Rect ScreenRect(RectTransform rt, Camera cam)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            var s0 = RectTransformUtility.WorldToScreenPoint(cam, c[0]);
            var s1 = RectTransformUtility.WorldToScreenPoint(cam, c[1]);
            var s2 = RectTransformUtility.WorldToScreenPoint(cam, c[2]);
            var s3 = RectTransformUtility.WorldToScreenPoint(cam, c[3]);
            float x0 = Mathf.Min(Mathf.Min(s0.x, s1.x), Mathf.Min(s2.x, s3.x));
            float x1 = Mathf.Max(Mathf.Max(s0.x, s1.x), Mathf.Max(s2.x, s3.x));
            float y0 = Mathf.Min(Mathf.Min(s0.y, s1.y), Mathf.Min(s2.y, s3.y));
            float y1 = Mathf.Max(Mathf.Max(s0.y, s1.y), Mathf.Max(s2.y, s3.y));
            return new Rect(x0, y0, x1 - x0, y1 - y0);
        }

        /// <summary>
        /// 取元素在屏幕上真正占的矩形。
        /// TMP 的 RectTransform 常被拉伸成整行宽（居中提示条尤其明显），直接拿 rect 会把大片空白也当成文字区域，
        /// 所以文本优先用 textBounds 的真实字形范围，拿不到再退回 RectTransform。
        /// </summary>
        private static Rect TextRect(Transform t, Camera cam)
        {
            var rt = t as RectTransform;
            if (rt == null)
            {
                return new Rect(0f, 0f, 0f, 0f);
            }

            var tmp = t.GetComponent<TextMeshProUGUI>();
            if (tmp != null && !string.IsNullOrEmpty(tmp.text))
            {
                Bounds b = tmp.textBounds;
                if (b.size.x > 0.01f && b.size.y > 0.01f)
                {
                    Vector3 p0 = t.TransformPoint(new Vector3(b.min.x, b.min.y, 0f));
                    Vector3 p1 = t.TransformPoint(new Vector3(b.max.x, b.max.y, 0f));
                    Vector2 s0 = RectTransformUtility.WorldToScreenPoint(cam, p0);
                    Vector2 s1 = RectTransformUtility.WorldToScreenPoint(cam, p1);
                    float bx0 = Mathf.Min(s0.x, s1.x);
                    float bx1 = Mathf.Max(s0.x, s1.x);
                    float by0 = Mathf.Min(s0.y, s1.y);
                    float by1 = Mathf.Max(s0.y, s1.y);
                    if (bx1 - bx0 >= 2f && by1 - by0 >= 2f)
                    {
                        return new Rect(bx0, by0, bx1 - bx0, by1 - by0);
                    }
                }
            }

            return ScreenRect(rt, cam);
        }

        private static Item Make(Transform t, string body)
        {
            if (t == null)
            {
                return null;
            }

            var rt = t as RectTransform;
            if (rt == null)
            {
                return null;
            }

            float alpha = ChainAlpha(t);
            var own = t.GetComponent<Graphic>();
            if (own != null)
            {
                // 父链 CanvasGroup 之外，控件自己的 color.a 才是最终透明度。
                // 原版有一堆「全屏透明占位 Image」，不看 color.a 会把它们当成实心遮罩，满屏误报。
                alpha *= own.color.a;
            }

            if (alpha < 0.01f)
            {
                return null;
            }

            var canvas = t.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;
            Rect r = TextRect(t, cam);
            if (r.width < 2f || r.height < 2f)
            {
                return null;
            }

            var root = canvas != null ? canvas.rootCanvas : null;
            return new Item
            {
                Path = EscUi.PathOf(t),
                R = r,
                T = t,
                Root = root,
                Alpha = alpha,
                Order = canvas != null ? canvas.sortingOrder : 0,
                Body = body
            };
        }

        /// <summary>沿父链累乘 CanvasGroup.alpha，得到真实可见透明度。</summary>
        private static float ChainAlpha(Transform t)
        {
            float a = 1f;
            var cur = t;
            while (cur != null)
            {
                var cg = cur.GetComponent<CanvasGroup>();
                if (cg != null)
                {
                    a *= cg.alpha;
                }

                cur = cur.parent;
            }

            return a;
        }

        /// <summary>a 是否比 b 后绘制：先比 Canvas sortingOrder，同 Canvas 时按同级 index 逐层比较。</summary>
        private static bool DrawnAfter(Item a, Item b)
        {
            if (a.Root != b.Root && a.Order != b.Order)
            {
                return a.Order > b.Order;
            }

            var pa = IndexPath(a.T);
            var pb = IndexPath(b.T);
            int n = Mathf.Min(pa.Count, pb.Count);
            for (int i = 0; i < n; i++)
            {
                if (pa[i] != pb[i])
                {
                    return pa[i] > pb[i];
                }
            }

            // 前缀相同：更深（子级）的通常后绘制。
            return pa.Count > pb.Count;
        }

        private static List<int> IndexPath(Transform t)
        {
            var list = new List<int>();
            var cur = t;
            while (cur != null)
            {
                list.Add(cur.GetSiblingIndex());
                cur = cur.parent;
            }

            list.Reverse();
            return list;
        }

        private static float OverlapArea(Rect a, Rect b)
        {
            float x0 = Mathf.Max(a.xMin, b.xMin);
            float x1 = Mathf.Min(a.xMax, b.xMax);
            float y0 = Mathf.Max(a.yMin, b.yMin);
            float y1 = Mathf.Min(a.yMax, b.yMax);
            if (x1 <= x0 || y1 <= y0)
            {
                return 0f;
            }

            return (x1 - x0) * (y1 - y0);
        }

        private static string Rect(Rect r)
        {
            return "(" + F(r.xMin) + "," + F(r.yMin) + ")-(" + F(r.xMax) + "," + F(r.yMax) + ")";
        }

        private static string F(float v)
        {
            return v.ToString("0.#", CultureInfo.InvariantCulture);
        }

        private static string Brief(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return "";
            }

            // 只留最后 4 段，路径太长会把一行撑爆。
            var parts = path.Split('/');
            if (parts.Length <= 4)
            {
                return path;
            }

            var sb = new StringBuilder("...");
            for (int i = parts.Length - 4; i < parts.Length; i++)
            {
                sb.Append('/').Append(parts[i]);
            }

            return sb.ToString();
        }

        private static string BodyBrief(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return "";
            }

            var sb = new StringBuilder();
            for (int i = 0; i < s.Length && sb.Length < 24; i++)
            {
                char c = s[i];
                sb.Append(c == '\n' || c == '\r' || c == '\t' ? ' ' : c);
            }

            return sb.ToString();
        }

        private static string Safe(string tag)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < tag.Length; i++)
            {
                char c = tag[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }

            return sb.ToString();
        }
    }
}
