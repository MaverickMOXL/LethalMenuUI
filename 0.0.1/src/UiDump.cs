using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LethalMenuUI
{
    internal static class UiDump
    {
        public static void DumpScene(string sceneName, string dir)
        {
            var sb = new StringBuilder();
            var scene = SceneManager.GetSceneByName(sceneName);
            sb.AppendLine($"### SCENE {sceneName}  时间={DateTime.Now:HH:mm:ss}  屏幕={Screen.width}x{Screen.height}  loaded={scene.isLoaded}");

            if (scene.isLoaded)
            {
                foreach (var root in scene.GetRootGameObjects())
                    Walk(root.transform, 0, sb);
            }

            var pre = UnityEngine.Object.FindObjectOfType<PreInitSceneScript>();
            if (pre != null)
            {
                sb.AppendLine();
                sb.AppendLine("### PreInitSceneScript 字段引用");
                DumpFields(pre, sb);
            }

            var mm = UnityEngine.Object.FindObjectOfType<MenuManager>();
            if (mm != null)
            {
                sb.AppendLine();
                sb.AppendLine("### MenuManager 字段引用");
                DumpFields(mm, sb);
            }

            string path = Path.Combine(dir, sceneName + ".txt");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            LethalMenuUIPlugin.L.LogInfo($"[LethalMenuUI] UI dump 已写入: {path} ({sb.Length} 字符)");
        }

        /// <summary>
        /// 以任意 Transform 为根导出层级。设置面板是常驻 Canvas 下的子对象，不在场景根层级上，
        /// DumpScene 扫不到，所以单独开一个入口。
        /// </summary>
        public static void DumpTransform(Transform root, string dir, string fileName)
        {
            if (root == null)
            {
                return;
            }

            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"### ROOT {root.name}  时间={DateTime.Now:HH:mm:ss}  屏幕={Screen.width}x{Screen.height}");
                Walk(root, 0, sb);

                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string path = Path.Combine(dir ?? ".", fileName + ".txt");
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
                LethalMenuUIPlugin.L.LogInfo($"[LethalMenuUI] UI dump 已写入: {path} ({sb.Length} 字符)");
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] UI dump 失败: " + e.Message);
            }
        }

        private static void Walk(Transform t, int depth, StringBuilder sb)
        {
            var rt = t as RectTransform;
            string indent = new string(' ', depth * 2);
            string extra = "";

            if (rt != null)
            {
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                Vector2 bl = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
                Vector2 tr = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
                extra = $" screen=({bl.x:F0},{bl.y:F0})-({tr.x:F0},{tr.y:F0}) size=({rt.rect.width:F0}x{rt.rect.height:F0}) " +
                        $"anchPos=({rt.anchoredPosition.x:F0},{rt.anchoredPosition.y:F0}) anchor=({rt.anchorMin.x:F2},{rt.anchorMin.y:F2})-({rt.anchorMax.x:F2},{rt.anchorMax.y:F2}) pivot=({rt.pivot.x:F2},{rt.pivot.y:F2})";
            }

            string text = "";
            var tmp = t.GetComponent<TextMeshProUGUI>();
            if (tmp != null && !string.IsNullOrEmpty(tmp.text))
            {
                string raw = tmp.text.Replace("\n", " ").Replace("\r", " ");
                text = " |TMP: " + (raw.Length > 60 ? raw.Substring(0, 60) : raw);
            }
            var legacy = t.GetComponent<Text>();
            if (legacy != null && !string.IsNullOrEmpty(legacy.text))
            {
                string raw2 = legacy.text.Replace("\n", " ").Replace("\r", " ");
                text += " |TXT: " + (raw2.Length > 60 ? raw2.Substring(0, 60) : raw2);
            }

            string comps = "";
            var btn = t.GetComponent<Button>();
            if (btn != null) comps += "[Button]";
            var lg = t.GetComponent<LayoutGroup>();
            if (lg != null) comps += "[Layout:" + lg.GetType().Name + "]";
            var cv = t.GetComponent<Canvas>();
            if (cv != null) comps += $"[Canvas order={cv.sortingOrder}]";

            sb.AppendLine($"{indent}- {t.name} active={t.gameObject.activeSelf}{comps}{extra}{text}");

            for (int i = 0; i < t.childCount; i++)
                Walk(t.GetChild(i), depth + 1, sb);
        }

        private static void DumpFields(object obj, StringBuilder sb)
        {
            var type = obj.GetType();
            var fields = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (var f in fields)
            {
                if (f.FieldType != typeof(GameObject) && f.FieldType != typeof(RectTransform) &&
                    f.FieldType != typeof(Transform) && f.FieldType != typeof(Button) &&
                    f.FieldType != typeof(TextMeshProUGUI) && !f.FieldType.IsArray)
                    continue;

                object v;
                try { v = f.GetValue(obj); }
                catch { continue; }

                if (v == null)
                {
                    sb.AppendLine($"  {f.Name} = <null>");
                    continue;
                }

                if (v is Array arr)
                {
                    sb.AppendLine($"  {f.Name} [数组 长度={arr.Length}]");
                    for (int i = 0; i < arr.Length; i++)
                    {
                        var el = arr.GetValue(i);
                        sb.AppendLine($"    [{i}] {Describe(el)}");
                    }
                    continue;
                }

                sb.AppendLine($"  {f.Name} = {Describe(v)}");
            }
        }

        private static string Describe(object v)
        {
            if (v == null) return "<null>";

            Transform t = null;
            if (v is GameObject go) t = go.transform;
            else if (v is Component c) t = c.transform;

            if (t == null) return v.ToString();

            var rt = t as RectTransform;
            string extra = "";
            if (rt != null)
            {
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                Vector2 bl = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
                Vector2 tr = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
                extra = $" screen=({bl.x:F0},{bl.y:F0})-({tr.x:F0},{tr.y:F0})";
            }

            string compName = v is Component comp ? comp.GetType().Name : "GameObject";
            return $"{compName} '{PathOf(t)}' active={t.gameObject.activeSelf}{extra}";
        }

        private static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            var p = t.parent;
            while (p != null)
            {
                sb.Insert(0, p.name + "/");
                p = p.parent;
            }
            return sb.ToString();
        }
    }
}
