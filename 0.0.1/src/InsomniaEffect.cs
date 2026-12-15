using System;
using BepInEx.Configuration;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LethalMenuUI
{
    /// <summary>
    /// 失眠效果（纯本地玩法）。配置段 [Insomnia]，全部参数可改：
    ///   1) 随游戏内时间阶段逐级增强「运动模糊」强度；
    ///   2) 随游戏内时间阶段逐级增强「镜头晃动」（只抖相机，不改玩家真实朝向、不同步给服务器）；
    ///   3) 强制开启蜘蛛恐惧症模式（蜘蛛换成无脸网格）；
    ///   4) 按 E 交互时按概率「手滑」，本次交互直接作废。
    ///
    /// 时间阶段用 TimeOfDay.normalizedTimeOfDay 判段，和原版 GetDayPhase 的分界一致：
    ///   &lt;0.33 黎明 / 0.33~0.63 正午 / 0.63~0.9 日落 / &gt;=0.9 午夜。
    /// </summary>
    internal static class Insomnia
    {
        /// <summary>总开关。关闭时立刻把动态模糊还原成玩家自己的设置。</summary>
        internal static ConfigEntry<bool> CfgEnabled;

        /// <summary>从哪个时间阶段开始生效：0 黎明 / 1 正午 / 2 日落 / 3 午夜。</summary>
        internal static ConfigEntry<int> CfgStartStage;

        /// <summary>午夜满级时的动态模糊强度。</summary>
        internal static ConfigEntry<float> CfgBlurMax;

        /// <summary>午夜满级时的镜头晃动角度（度）。</summary>
        internal static ConfigEntry<float> CfgShakeDeg;

        /// <summary>晃动频率（每秒周期数）。越大越急。</summary>
        internal static ConfigEntry<float> CfgShakeHz;

        /// <summary>是否强制开启蜘蛛恐惧症模式。</summary>
        internal static ConfigEntry<bool> CfgForceSpiderSafe;

        /// <summary>按 E 交互失败的概率（0~100）。0 = 不失效。</summary>
        internal static ConfigEntry<int> CfgInteractFailChance;

        private static GameObject _host;
        private static InsomniaShake _shake;

        /// <summary>当前阶段强度：0 = 完全正常，1 = 午夜最深。</summary>
        internal static float Factor { get; private set; }

        private static bool _blurOwned;
        private static float _lastBlur = -1f;

        internal static bool Enabled
        {
            get { return CfgEnabled != null && CfgEnabled.Value; }
        }

        /// <summary>交互失效是否生效：总开关 + 已经进入生效阶段。</summary>
        internal static bool InteractFailActive
        {
            get { return Enabled && Factor > 0.0001f; }
        }

        /// <summary>当前是否应该把蜘蛛强制按「恐惧症安全模式」显示。</summary>
        internal static bool ForceSpiderSafe
        {
            get { return InteractFailActive && CfgForceSpiderSafe != null && CfgForceSpiderSafe.Value; }
        }

        /// <summary>午夜满级的晃动角度。</summary>
        internal static float ShakeDeg
        {
            get { return CfgShakeDeg != null ? Mathf.Max(0f, CfgShakeDeg.Value) : 0f; }
        }

        internal static void Install(BepInEx.BaseUnityPlugin plugin)
        {
            if (plugin == null)
            {
                return;
            }

            var cfg = plugin.Config;
            CfgEnabled = cfg.Bind("Insomnia", "Enabled", false,
                "失眠效果总开关：开启后游戏内时间越晚，画面越糊、镜头越晃，并强制开启蜘蛛恐惧症。\n" +
                "Master switch for the insomnia effect.");
            CfgStartStage = cfg.Bind("Insomnia", "StartStage", 1,
                new ConfigDescription(
                    "从哪个时间阶段开始生效：0=黎明 1=正午 2=日落 3=午夜\n" +
                    "Which time phase the effect starts at: 0=Dawn 1=Noon 2=Sundown 3=Midnight",
                    new AcceptableValueRange<int>(0, 3)));
            CfgBlurMax = cfg.Bind("Insomnia", "BlurMax", 2f,
                new ConfigDescription(
                    "午夜满级时的动态模糊强度（原版玩家设置最大为 1.5）\n" +
                    "Motion blur intensity at Midnight (vanilla max is 1.5).",
                    new AcceptableValueRange<float>(0f, 10f)));
            CfgShakeDeg = cfg.Bind("Insomnia", "ShakeDegrees", 0.9f,
                new ConfigDescription(
                    "午夜满级时的镜头晃动角度（度），0 = 不晃\n" +
                    "Camera shake angle in degrees at Midnight, 0 = off.",
                    new AcceptableValueRange<float>(0f, 5f)));
            CfgShakeHz = cfg.Bind("Insomnia", "ShakeHz", 1.2f,
                new ConfigDescription(
                    "晃动频率（每秒来回次数），越大越急躁\n" +
                    "Camera shake frequency (cycles per second).",
                    new AcceptableValueRange<float>(0.05f, 8f)));
            CfgForceSpiderSafe = cfg.Bind("Insomnia", "ForceSpiderSafeMode", true,
                "是否在生效阶段强制开启蜘蛛恐惧症模式（蜘蛛显示为无脸网格）。\n" +
                "Force spider phobia safe-mode while the effect is active.");
            CfgInteractFailChance = cfg.Bind("Insomnia", "InteractFailChance", 25,
                new ConfigDescription(
                    "按 E 交互失败概率（0~100，单位 %）。每次按 E 独立判定，失败这一次不生效，再按一次仍按本概率判定。\n" +
                    "Chance (%) for an E-interaction to fail. Rolled independently on every press.",
                    new AcceptableValueRange<int>(0, 100)));

            if (_host == null)
            {
                _host = new GameObject("LethalMenuUI_Insomnia");
                UnityEngine.Object.DontDestroyOnLoad(_host);
                _host.AddComponent<InsomniaDriver>();
                _shake = _host.AddComponent<InsomniaShake>();
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 失眠效果模块已装载（默认关闭，配置段 [Insomnia]）");
            }

            LethalMenuUIPlugin.L.LogInfo($"[LethalMenuUI] 失眠配置：起效阶段={CfgStartStage.Value}，模糊上限={CfgBlurMax.Value}，" +
                                   $"晃动上限={CfgShakeDeg.Value}°，交互失败概率={CfgInteractFailChance.Value}%");
        }

        /// <summary>每帧由 InsomniaDriver 调用：算阶段强度、套动态模糊、喂晃动参数。</summary>
        internal static void Tick()
        {
            try
            {
                if (!Enabled)
                {
                    Factor = 0f;
                    RestoreBlur();
                    if (_shake != null)
                    {
                        _shake.Set(0f, 1f);
                    }
                    return;
                }

                TimeOfDay tod = TimeOfDay.Instance;
                float factor = (tod == null || !tod.timeHasStarted) ? 0f : ComputeFactor(tod);
                Factor = factor;

                if (factor <= 0.0001f)
                {
                    RestoreBlur();
                    if (_shake != null)
                    {
                        _shake.Set(0f, 1f);
                    }
                    return;
                }

                ApplyBlur(factor * (CfgBlurMax != null ? Mathf.Max(0f, CfgBlurMax.Value) : 0f));
                if (_shake != null)
                {
                    _shake.Set(factor * ShakeDeg, Mathf.Max(0.05f, CfgShakeHz != null ? CfgShakeHz.Value : 1.2f));
                }
            }
            catch (Exception e)
            {
                if (Time.frameCount % 300 == 0)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 失眠效果 Tick 异常: " + e.Message);
                }
            }
        }

        /// <summary>把当前时间点映射成 0~1 的强度，并按起始阶段做门槛。</summary>
        private static float ComputeFactor(TimeOfDay tod)
        {
            float t = Mathf.Clamp01(tod.normalizedTimeOfDay);

            int stage;
            float factor;
            if (t >= 0.9f)
            {
                stage = 3;
                factor = Mathf.Lerp(0.72f, 1f, (t - 0.9f) / 0.1f);
            }
            else if (t >= 0.63f)
            {
                stage = 2;
                factor = Mathf.Lerp(0.4f, 0.72f, (t - 0.63f) / 0.27f);
            }
            else if (t >= 0.33f)
            {
                stage = 1;
                factor = Mathf.Lerp(0.12f, 0.4f, (t - 0.33f) / 0.3f);
            }
            else
            {
                stage = 0;
                factor = Mathf.Lerp(0f, 0.12f, t / 0.33f);
            }

            int start = CfgStartStage != null ? Mathf.Clamp(CfgStartStage.Value, 0, 3) : 0;
            if (stage < start)
            {
                return 0f;
            }
            if (stage == start)
            {
                factor = Mathf.Max(factor, 0.12f);
            }
            return Mathf.Clamp01(factor);
        }

        /// <summary>把动态模糊调到 max(玩家自己设置的值, 失眠强度)。</summary>
        private static void ApplyBlur(float strength)
        {
            IngamePlayerSettings ips = IngamePlayerSettings.Instance;
            if (ips == null || ips.universalVolume == null || ips.universalVolume.sharedProfile == null)
            {
                return;
            }

            MotionBlur mb;
            if (!ips.universalVolume.sharedProfile.TryGet<MotionBlur>(out mb) || mb == null)
            {
                return;
            }

            float target = Mathf.Max(PlayerBlurBaseline(ips), strength);
            if (target < 0.01f)
            {
                target = 0f;
            }
            if (_blurOwned && Mathf.Abs(target - _lastBlur) < 0.01f)
            {
                return;
            }

            mb.active = target > 0.01f;
            mb.intensity.overrideState = true;
            mb.intensity.value = target;
            _lastBlur = target;
            _blurOwned = true;
        }

        /// <summary>玩家设置里的动态模糊换算成强度：2 关 / 1 弱(0.5) / 0 强(1.5)，与原版 SetMotionBlur 一致。</summary>
        private static float PlayerBlurBaseline(IngamePlayerSettings ips)
        {
            try
            {
                int v = ips.settings.motionBlur;
                if (v == 2)
                {
                    return 0f;
                }
                if (v == 1)
                {
                    return 0.5f;
                }
                return 1.5f;
            }
            catch
            {
                return 0f;
            }
        }

        /// <summary>退出失眠状态后，按玩家当前的动态模糊设置还原。</summary>
        private static void RestoreBlur()
        {
            if (!_blurOwned)
            {
                return;
            }
            _blurOwned = false;
            _lastBlur = -1f;

            try
            {
                IngamePlayerSettings ips = IngamePlayerSettings.Instance;
                if (ips == null || ips.universalVolume == null || ips.universalVolume.sharedProfile == null)
                {
                    return;
                }

                MotionBlur mb;
                if (!ips.universalVolume.sharedProfile.TryGet<MotionBlur>(out mb) || mb == null)
                {
                    return;
                }

                int v = ips.settings.motionBlur;
                if (v == 2)
                {
                    mb.active = false;
                }
                else
                {
                    mb.active = true;
                    mb.intensity.overrideState = true;
                    mb.intensity.value = (v == 1) ? 0.5f : 1.5f;
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 还原动态模糊失败: " + e.Message);
            }
        }

        /// <summary>
        /// 这次按 E 面前是不是真有东西可交互。没东西时不该判失败，否则对着空气按 E 也会「手滑」。
        /// 触发器看 hoveringOverTrigger；可拾取物用一条射线按抓取距离探测。
        /// </summary>
        internal static bool HasInteractTarget(PlayerControllerB player)
        {
            if (player == null)
            {
                return false;
            }

            InteractTrigger trigger = player.hoveringOverTrigger;
            if (trigger != null && trigger.interactable && trigger.enabled
                && trigger.gameObject != null && trigger.gameObject.activeInHierarchy)
            {
                return true;
            }

            Camera cam = player.gameplayCamera;
            if (cam == null)
            {
                return false;
            }

            float distance = Mathf.Max(1f, player.grabDistance);
            RaycastHit hit;
            if (Physics.Raycast(cam.transform.position, cam.transform.forward, out hit, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.collider != null && hit.collider.GetComponentInParent<GrabbableObject>() != null;
            }
            return false;
        }

        /// <summary>按百分比掷骰，true = 本次交互作废。</summary>
        internal static bool RollFail(int percent)
        {
            if (percent <= 0)
            {
                return false;
            }
            if (percent >= 100)
            {
                return true;
            }
            return UnityEngine.Random.Range(0, 100) < percent;
        }

        /// <summary>交互失败时的反馈：手上抖一下 + 一条警告提示。</summary>
        internal static void PlayInteractFail()
        {
            try
            {
                if (_shake != null)
                {
                    _shake.Pulse(0.45f, 1.2f);
                }

                HUDManager hud = HUDManager.Instance;
                if (hud != null)
                {
                    hud.DisplayTip(Tr("失眠", "Insomnia"),
                                   Tr("手滑了，这一下没抓住，再按一次 E。", "Your hands slipped. Press E again."),
                                   isWarning: true);
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 交互失效反馈异常: " + e.Message);
            }
        }

        /// <summary>本模组自带的中英双语选择，跟随 LethalMenuUI 的语言配置。</summary>
        internal static string Tr(string chinese, string english)
        {
            return ConfigLocale.IsChinese ? chinese : (string.IsNullOrEmpty(english) ? chinese : english);
        }
    }

    /// <summary>每帧驱动一次 Insomnia.Tick()。挂在常驻隐藏物体上，跨场景不销毁。</summary>
    internal sealed class InsomniaDriver : MonoBehaviour
    {
        private void Update()
        {
            Insomnia.Tick();
        }
    }

    /// <summary>
    /// 镜头晃动。只在「目标相机即将渲染」这一刻给相机叠加一个旋转偏移，渲染完立刻还原。
    /// 这样游戏逻辑（射线、抓取、寻路）永远看到的是没抖的相机，既不影响命中判定，
    /// 也不会让抖动通过旋转同步跑到别的客户端上。
    /// </summary>
    internal sealed class InsomniaShake : MonoBehaviour
    {
        private float _deg;
        private float _hz = 1.2f;
        private float _pulseUntil;
        private float _pulseDeg;

        private Transform _target;
        private Quaternion _baseRotation;
        private bool _applied;

        internal void Set(float deg, float hz)
        {
            _deg = Mathf.Max(0f, deg);
            _hz = Mathf.Max(0.05f, hz);
        }

        /// <summary>短促额外抖动，用于交互失败这种一次性反馈。</summary>
        internal void Pulse(float seconds, float deg)
        {
            _pulseUntil = Time.time + Mathf.Max(0.01f, seconds);
            _pulseDeg = Mathf.Max(0f, deg);
        }

        private void OnEnable()
        {
            Camera.onPreCull += HandlePreCull;
            Camera.onPostRender += HandlePostRender;
        }

        private void OnDisable()
        {
            Camera.onPreCull -= HandlePreCull;
            Camera.onPostRender -= HandlePostRender;
            Restore();
        }

        private static Camera LocalCamera()
        {
            try
            {
                StartOfRound round = StartOfRound.Instance;
                if (round == null || round.localPlayerController == null)
                {
                    return null;
                }
                return round.localPlayerController.gameplayCamera;
            }
            catch
            {
                return null;
            }
        }

        private void HandlePreCull(Camera cam)
        {
            _applied = false;
            if (cam == null)
            {
                return;
            }

            Camera local = LocalCamera();
            if (local == null || cam != local)
            {
                return;
            }

            float amp = _deg;
            if (Time.time < _pulseUntil)
            {
                amp += _pulseDeg;
            }
            if (amp <= 0.0001f)
            {
                return;
            }

            _target = cam.transform;
            _baseRotation = _target.localRotation;

            float t = Time.time * _hz;
            float pitch = (Mathf.PerlinNoise(t, 0.37f) - 0.5f) * 2f * amp;
            float yaw = (Mathf.PerlinNoise(0.71f, t * 0.83f) - 0.5f) * 2f * amp;
            float roll = (Mathf.PerlinNoise(t * 0.61f, 5.13f) - 0.5f) * 2f * amp * 1.6f;

            _target.localRotation = _baseRotation * Quaternion.Euler(pitch, yaw, roll);
            _applied = true;
        }

        private void HandlePostRender(Camera cam)
        {
            Restore();
        }

        private void Restore()
        {
            if (!_applied)
            {
                return;
            }
            _applied = false;
            if (_target != null)
            {
                _target.localRotation = _baseRotation;
            }
            _target = null;
        }
    }
}
