using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalMenuUI
{
    /// <summary>
    /// 接管原版 ESC 玩家列表的音量写回，让底部滑条和 MUTE 真的起作用。
    ///
    /// 原版链路（反编译 QuickMenuManager.Update / SoundManager.SetPlayerVoiceFilters）：
    ///       playerVoiceVolumes[i] = volumeSlider.value / volumeSlider.maxValue;   // 0..1
    ///       num == -1f 时写 -70f（游戏自己的静音哨兵值）
    ///       diageticMixer.SetFloat("PlayerVolume{i}", 16f * playerVoiceVolumes[i]);
    /// 所以 playerVoiceVolumes 里只允许出现 0..1 的比例，或者 -70 这个静音值。
    ///
    /// 上一版在这里踩过的坑（务必别再踩）：
    ///   上一版把滑条比例换算成 dB 再除以 16 写回去，写进去的是【负数】。
    ///   负数一旦被按音量比解释就会被 clamp 成 0 —— 表现为"点一个人的 MUTE，全部人都没声"。
    ///   现在统一由 PlayerCardUi.VoiceGain 换算：静音 = -70，其余 = 原始 0..1 比例（放大 16 倍那步是游戏自己做的）。
    ///
    /// 用 Postfix 而不是跳过原方法：原版逻辑照常跑完（isConnected、越界判断之类的保护都还在），
    /// 我们紧接着把它写的 0..1 覆盖成真正生效的值。Vanilla 主题直接不干预。
    ///
    /// 注意 VoiceGain 现在写的不是"滑条此刻的值"，而是"玩家最后一次设定的音量等级"。
    /// 原因：原版 Update 和 MoreCompany 都会往 volumeSlider.value 里回写，滑条被写成 0 时
    /// 按滑条现值输出就会一路 -70，表现成"刚调完音量又自己静音"。
    /// </summary>
    [HarmonyPatch(typeof(QuickMenuManager), "Update")]
    internal static class VoiceVolumeUpdatePatch
    {
        private static void Postfix(QuickMenuManager __instance)
        {
            if (ThemeUi.Vanilla)
            {
                return;
            }
            if ((Object)__instance == (Object)null)
            {
                return;
            }

            PlayerListSlot[] slots = __instance.playerListSlots;
            if (slots == null || slots.Length == 0)
            {
                return;
            }

            SoundManager sm = SoundManager.Instance;
            if ((Object)sm == (Object)null || sm.playerVoiceVolumes == null)
            {
                return;
            }

            int local = PlayerCardUi.LocalClientId();
            for (int i = 0; i < slots.Length; i++)
            {
                if (i >= sm.playerVoiceVolumes.Length)
                {
                    break;
                }
                // 自己的那条听不到自己，原版也不发；写了反而会污染音频链路。
                if (i == local)
                {
                    continue;
                }
                PlayerListSlot slot = slots[i];
                if (slot == null || !slot.isConnected)
                {
                    // 断线 / 换人：清掉这个槽位的静音与音量等级，
                    // 否则下一位坐进来的玩家会直接继承上一位的静音状态。
                    PlayerCardUi.ResetVoiceAt(i);
                    continue;
                }
                // 原版这一帧刚写完 0..1，多数帧我们要写的就是同一个值。
                // 比较一下再写，省掉无意义的数组写与随之而来的 SetPlayerVoiceFilters 抖动。
                float gain = PlayerCardUi.VoiceGain(i, slot.volumeSlider);
                if (!Mathf.Approximately(sm.playerVoiceVolumes[i], gain))
                {
                    sm.playerVoiceVolumes[i] = gain;
                }
                // 原版这一帧刚把 volumeSlider.value 当成音源读过一遍，它自己也可能顺手回写。
                // 非拖动状态下把滑块位置对齐回玩家设定的等级，滑条就不会在松手后自己弹回旧位置。
                PlayerCardUi.AlignSliderToLevel(i, slot.volumeSlider);
            }
        }
    }
}
