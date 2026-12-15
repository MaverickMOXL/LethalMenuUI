using System;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LethalMenuUI
{
    /// <summary>
    /// 失眠 · 交互失效（短按型）：在 PlayerControllerB.Interact_performed 前面掷骰。
    /// 中了就把这一次按键整体吞掉 —— 原版后续的抓取/开门/按按钮一步都不会执行；
    /// 没中就放行，行为与原版完全一致。每次按键独立判定，没有「下一次必成」的补偿。
    /// </summary>
    [HarmonyPatch(typeof(PlayerControllerB), "Interact_performed")]
    internal static class InsomniaInteractFailPatch
    {
        private static bool Prefix(PlayerControllerB __instance, InputAction.CallbackContext context)
        {
            try
            {
                if (!context.performed)
                {
                    return true;
                }
                if (!Insomnia.InteractFailActive)
                {
                    return true;
                }
                if (__instance == null || !__instance.IsOwner || !__instance.isPlayerControlled)
                {
                    return true;
                }
                if (__instance.isPlayerDead || __instance.inSpecialMenu || __instance.isTypingChat || __instance.inTerminalMenu)
                {
                    return true;
                }
                if (__instance.quickMenuManager != null && __instance.quickMenuManager.isMenuOpen)
                {
                    return true;
                }
                // 面前没有真东西可交互时不该判失败，避免对着空气按 E 也「手滑」。
                if (!Insomnia.HasInteractTarget(__instance))
                {
                    return true;
                }

                int chance = Insomnia.CfgInteractFailChance != null ? Insomnia.CfgInteractFailChance.Value : 0;
                if (!Insomnia.RollFail(chance))
                {
                    return true;
                }

                Insomnia.PlayInteractFail();
                LethalMenuUIPlugin.L.LogInfo($"[LethalMenuUI] 失眠：本次交互失效（概率 {chance}%）");
                return false;
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 交互失效补丁异常（已放行本次交互）: " + e.Message);
                return true;
            }
        }
    }

    /// <summary>
    /// 失眠 · 交互失效（按住型）：充能快满的那一刻掷骰，中了就把这次按住进度清空。
    /// 同一个触发器在 1 秒内不会重复吃判定，避免松手再按时被连续吞掉。
    /// </summary>
    [HarmonyPatch(typeof(PlayerControllerB), "ClickHoldInteraction")]
    internal static class InsomniaHoldFailPatch
    {
        private static InteractTrigger _failedTrigger;
        private static float _failedUntil;

        private static bool Prefix(PlayerControllerB __instance)
        {
            try
            {
                if (!Insomnia.InteractFailActive || __instance == null)
                {
                    return true;
                }

                InteractTrigger trigger = __instance.hoveringOverTrigger;
                if (trigger == null || !trigger.holdInteraction)
                {
                    return true;
                }

                HUDManager hud = HUDManager.Instance;
                if (hud == null)
                {
                    return true;
                }

                // 本次按住已经判定失败：持续清空进度，直到松手换目标或超时。
                if (_failedTrigger != null && _failedTrigger == trigger && Time.time <= _failedUntil)
                {
                    ClearFill(hud);
                    return false;
                }

                if (hud.holdFillAmount < trigger.timeToHold - Time.deltaTime)
                {
                    return true;
                }

                int chance = Insomnia.CfgInteractFailChance != null ? Insomnia.CfgInteractFailChance.Value : 0;
                if (!Insomnia.RollFail(chance))
                {
                    return true;
                }

                _failedTrigger = trigger;
                _failedUntil = Time.time + 1f;
                ClearFill(hud);
                Insomnia.PlayInteractFail();
                LethalMenuUIPlugin.L.LogInfo($"[LethalMenuUI] 失眠：本次按住交互失效（概率 {chance}%）");
                return false;
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 按住交互失效补丁异常（已放行）: " + e.Message);
                return true;
            }
        }

        private static void ClearFill(HUDManager hud)
        {
            hud.holdFillAmount = 0f;
            if (hud.holdInteractionFillAmount != null)
            {
                hud.holdInteractionFillAmount.fillAmount = 0f;
            }
        }
    }

    /// <summary>
    /// 失眠 · 蜘蛛恐惧症：蜘蛛每帧 Update 结束后强制把安全模式网格打开。
    /// 原版只在「设置发生变化」时才刷新这个网格，所以这里每帧兜一次底最稳。
    /// </summary>
    [HarmonyPatch(typeof(SandSpiderAI), "Update")]
    internal static class InsomniaSpiderSafePatch
    {
        private static void Postfix(SandSpiderAI __instance)
        {
            try
            {
                if (!Insomnia.ForceSpiderSafe)
                {
                    return;
                }
                if (__instance == null || __instance.spiderSafeModeMesh == null)
                {
                    return;
                }
                if (!__instance.spiderSafeModeMesh.enabled)
                {
                    __instance.spiderSafeModeMesh.enabled = true;
                }
            }
            catch
            {
                // 蜘蛛身上出任何岔子都不该影响游戏，静默放过。
            }
        }
    }
}
