using System;
using HarmonyLib;
using UnityEngine;

namespace LethalMenuUI
{
    /// <summary>
    /// 设置页构建的触发点。
    ///
    /// 原来只有 SettingsOption.OnEnable 一条触发线，实机出现过「日志里连钩子痕迹都没有、
    /// 面板也没建」的情况，无法判断是钩子没命中还是构建早退。这里改成三条互补的触发线，
    /// 每条线命中都写显式日志，且都不做 UI 操作，只登记延迟构建请求（等原版面板行齐了再建）：
    ///   1) SettingsOption.OnEnable 后缀：原版每行启用时登记（保留原设计）；
    ///   2) MenuManager.EnableUIPanel 后缀：主菜单点「基础设置」真正 SetActive 设置面板的地方；
    ///   3) SettingsUi.Tick 的场景轮询兜底：前两条都失效时，靠扫描发现已激活的设置面板。
    /// 另外每 5 秒自检一次 OnEnable 上的补丁是否还在，被别的模组顶掉就重新挂载。
    /// </summary>
    internal static class SettingsPatches
    {
        internal static int OnEnableHits;
        internal static int EnablePanelHits;

        private static float _verifyTimer;
        private static int _reapplyWarnings;

        [HarmonyPatch(typeof(SettingsOption), "OnEnable")]
        internal static class SettingsOptionOnEnablePatch
        {
            [HarmonyPostfix]
            private static void Postfix(SettingsOption __instance)
            {
                if (__instance == null)
                {
                    return;
                }

                OnEnableHits++;
                if (OnEnableHits <= 3 || OnEnableHits % 200 == 0)
                {
                    LethalMenuUIPlugin.L.LogInfo(
                        "[LethalMenuUI] 钩子命中 SettingsOption.OnEnable，第 " + OnEnableHits + " 次，optionType="
                        + __instance.optionType + "，节点=" + SettingsUi.PathOf(__instance.transform));
                }

                try
                {
                    // 刻意不在 OnEnable 里构建：要等原版面板把行都启用完，构建时才搬得到完整的原生行。
                    SettingsUi.RequestBuild(__instance.transform);
                }
                catch (Exception e)
                {
                    LethalMenuUIPlugin.L.LogError("[LethalMenuUI] 设置页钩子异常: " + e);
                }
            }
        }

        [HarmonyPatch(typeof(MenuManager), "EnableUIPanel")]
        internal static class MenuManagerEnableUIPanelPatch
        {
            [HarmonyPostfix]
            private static void Postfix(GameObject enablePanel)
            {
                if (enablePanel == null)
                {
                    return;
                }

                EnablePanelHits++;
                bool isSettings = enablePanel.name == "SettingsPanel";
                if (EnablePanelHits <= 10 || isSettings)
                {
                    LethalMenuUIPlugin.L.LogInfo(
                        "[LethalMenuUI] 钩子命中 MenuManager.EnableUIPanel，面板=" + SettingsUi.PathOf(enablePanel.transform)
                        + "，是否设置面板=" + isSettings);
                }

                if (!isSettings)
                {
                    return;
                }

                try
                {
                    SettingsUi.RequestBuild(enablePanel.transform);
                }
                catch (Exception e)
                {
                    LethalMenuUIPlugin.L.LogError("[LethalMenuUI] 设置页钩子异常: " + e);
                }
            }
        }

        /// <summary>
        /// 补丁存活自检：本环境有几百个手工 IL 补丁的中文补丁模组，若某个模组在本插件之后
        /// 重写了 SettingsOption.OnEnable，早先挂上的 Harmony 后缀会被顶掉（表现为钩子一次都不命中）。
        /// 这里定期核对，丢了就重新挂。
        /// </summary>
        internal static void EnsurePatched()
        {
            _verifyTimer += Time.unscaledDeltaTime;
            if (_verifyTimer < 5f)
            {
                return;
            }

            _verifyTimer = 0f;

            try
            {
                if (HasOurPostfix(typeof(SettingsOption), "OnEnable"))
                {
                    return;
                }

                if (_reapplyWarnings < 3)
                {
                    _reapplyWarnings++;
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 自检：SettingsOption.OnEnable 上的 LethalMenuUI 后缀已丢失（疑似被其它模组重写），正在重新挂载");
                }

                if (LethalMenuUIPlugin.HarmonyInst != null)
                {
                    LethalMenuUIPlugin.HarmonyInst.PatchAll();
                }

                if (_reapplyWarnings <= 3)
                {
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 自检：重新挂载完成，OnEnable 后缀存在=" + HasOurPostfix(typeof(SettingsOption), "OnEnable"));
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 补丁自检异常: " + e.Message);
            }
        }

        private static bool HasOurPostfix(Type type, string methodName)
        {
            var method = AccessTools.Method(type, methodName);
            if (method == null)
            {
                return false;
            }

            HarmonyLib.Patches info = HarmonyLib.Harmony.GetPatchInfo(method);
            if (info == null)
            {
                return false;
            }

            foreach (var p in info.Postfixes)
            {
                if (p.owner == LethalMenuUIPlugin.Guid)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
