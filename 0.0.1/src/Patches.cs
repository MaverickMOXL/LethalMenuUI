using System;
using System.Collections;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace LethalMenuUI
{
    /// <summary>启动界面（InitSceneLaunchOptions）构建完成后抓取 UI 布局，并可按探针设置推进到主菜单。</summary>
    [HarmonyPatch(typeof(PreInitSceneScript), "Start")]
    internal static class PreInitSceneStartPatch
    {
        private static void Postfix(PreInitSceneScript __instance)
        {
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] PreInitSceneScript.Start 完成");
            try { __instance.StartCoroutine(LaunchUi.Loop()); } catch (Exception e) { LethalMenuUIPlugin.L.LogWarning("启动界面协程失败: " + e.Message); }
            if (!LethalMenuUIPlugin.CfgDumpUi.Value) return;

            try
            {
                Canvas.ForceUpdateCanvases();
                UiDump.DumpScene(SceneManager.GetActiveScene().name, LethalMenuUIPlugin.DumpDir);

                __instance.SkipToFinalSetting();
                Canvas.ForceUpdateCanvases();
                UiDump.DumpScene(SceneManager.GetActiveScene().name + "_LaunchMode", LethalMenuUIPlugin.DumpDir);

                if (LethalMenuUIPlugin.CfgProbeAutoMenu.Value)
                {
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 探针推进 -> ChooseLaunchOption(true)");
                    __instance.ChooseLaunchOption(true);
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogError("PreInit dump 失败: " + e);
            }
        }
    }

    /// <summary>
    /// ESC 打开瞬间即时排版：原版 OpenQuickMenu 里 SetActive 并摆好初始位置之后，
    /// 我们在同一帧追一次 Dress，避免"先看到一帧原版布局、下一帧才跳成新样式"。
    /// 目标方法按名字动态解析：不同游戏版本少了这个方法，只会少一层保险，不影响其它功能。
    /// </summary>
    internal static class QuickMenuOpenPatchHook
    {
        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (harmony == null) return;

            try
            {
                var type = AccessTools.TypeByName("QuickMenuManager");
                if (type == null)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 未找到 QuickMenuManager，ESC 即时排版只走轮询");
                    return;
                }

                string[] candidates = { "OpenQuickMenu", "OpenQuickMenuDesk", "OpenQuickMenuVR" };
                foreach (var name in candidates)
                {
                    System.Reflection.MethodInfo method = null;
                    try { method = AccessTools.Method(type, name); } catch (Exception) { method = null; }
                    if (method == null) continue;

                    harmony.Patch(method, postfix: new HarmonyMethod(typeof(QuickMenuOpenPatchHook), nameof(Postfix)));
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] ESC 即时排版补丁已挂: QuickMenuManager." + name);
                    return;
                }

                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] QuickMenuManager 上没有找到打开方法，ESC 即时排版只走轮询");
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] ESC 即时排版补丁挂载失败: " + e.Message);
            }
        }

        private static void Postfix()
        {
            EscUi.ApplyOnOpen();
        }
    }

    /// <summary>主菜单（InitScene）构建完成后抓取 UI 布局。</summary>
    [HarmonyPatch(typeof(MenuManager), "Start")]
    internal static class MenuManagerStartPatch
    {
        private static void Postfix(MenuManager __instance)
        {
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] MenuManager.Start 完成");
            try { __instance.StartCoroutine(MenuUi.Loop()); } catch (Exception e) { LethalMenuUIPlugin.L.LogWarning("主菜单协程失败: " + e.Message); }
            if (!LethalMenuUIPlugin.CfgDumpUi.Value) return;
            try
            {
                Canvas.ForceUpdateCanvases();
                UiDump.DumpScene(SceneManager.GetActiveScene().name, LethalMenuUIPlugin.DumpDir);
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogError("MenuManager dump 失败: " + e);
            }
        }
    }
}
