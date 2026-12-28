using System;
using BepInEx.Configuration;
using GameNetcodeStuff;
using UnityEngine;

namespace LethalMenuUI
{
    /// <summary>
    /// 两个实验性玩法（纯本地触发，结果走原版网络接口同步）：
    ///   1) killbind：每局（每次落地开新的一天）只掷一次骰，命中后就随机等一小会儿，然后把自己处决；
    ///   2) selfkick：在本局里玩满 N 天之后开始计算，每隔一个检查间隔掷一次骰，命中就把自己强制断开回主菜单。
    ///
    /// 为什么这样安排掷骰节奏：
    ///   · killbind 一次性掷骰，保证「一局最多死一次」，不会因为每帧判定一进图就没；
    ///   · selfkick 用固定间隔池化判定，间隔越小越容易撞上，改配置就能调手感，
    ///     概率分母保持「万分之一」这种直观写法。
    ///
    /// 结果落地方式都走原版接口，不自己造同步：
    ///   · 死亡：PlayerControllerB.KillPlayer(...)，内部会 KillPlayerServerRpc 把死亡同步给整个房间；
    ///   · 退出房间：GameNetworkManager.Disconnect()，内部会断网、存档、回主菜单（和菜单里点「离开」一致）。
    ///
    /// 全部参数在配置段 [Gamble]，默认总开关关闭。
    /// </summary>
    internal static class Gamble
    {
        internal static ConfigEntry<bool> CfgEnabled;
        internal static ConfigEntry<bool> CfgKillEnabled;
        internal static ConfigEntry<int> CfgKillOneInN;
        internal static ConfigEntry<float> CfgKillDelayMin;
        internal static ConfigEntry<float> CfgKillDelayMax;
        internal static ConfigEntry<bool> CfgKickEnabled;
        internal static ConfigEntry<int> CfgKickOneInN;
        internal static ConfigEntry<int> CfgKickAfterDays;
        internal static ConfigEntry<float> CfgKickCheckSec;

        private static GameObject _host;

        // —— 局 / 天数 追踪 ——
        private static StartOfRound _lastShip;
        private static bool _wasLanded;
        private static int _lands;
        private static int _daysCompleted;

        // —— killbind 状态 ——
        private static int _killRolledLand = -1;
        private static float _killDueAt = -1f;

        // —— selfkick 状态 ——
        private static float _kickAccum;
        private static bool _kickFiring;
        private static float _kickFireAt = -1f;
        private static bool _kickLoggedReady;

        internal static bool Enabled
        {
            get { return CfgEnabled != null && CfgEnabled.Value; }
        }

        internal static bool KillEnabled
        {
            get { return Enabled && CfgKillEnabled != null && CfgKillEnabled.Value; }
        }

        internal static bool KickEnabled
        {
            get { return Enabled && CfgKickEnabled != null && CfgKickEnabled.Value; }
        }

        internal static void Install(BepInEx.BaseUnityPlugin plugin)
        {
            if (plugin == null)
            {
                return;
            }

            var cfg = plugin.Config;
            CfgEnabled = cfg.Bind("Gamble", "Enabled", false,
                "实验性玩法总开关：killbind 与 selfkick 共用这一个开关。\n" +
                "Master switch for the two experimental gamble features.");
            CfgKillEnabled = cfg.Bind("Gamble", "KillBindEnabled", true,
                "killbind：每局（每次落地）掷一次骰，命中就在随机延迟后把自己处决。\n" +
                "Killbind: roll once per landing; on hit, execute yourself after a random delay.");
            CfgKillOneInN = cfg.Bind("Gamble", "KillBindOneInN", 1000,
                new ConfigDescription(
                    "killbind 概率分母：1000 表示每局 1/1000，调成 1 就是必死（自己测流程时用）。\n" +
                    "Killbind denominator: 1000 means 1/1000 per round; set 1 to always die (handy for testing).",
                    new AcceptableValueRange<int>(1, 1000000)));
            CfgKillDelayMin = cfg.Bind("Gamble", "KillBindDelayMinSec", 10f,
                new ConfigDescription(
                    "killbind 命中后最短等待时间（秒）。\n" +
                    "Minimum delay (seconds) after a killbind hit.",
                    new AcceptableValueRange<float>(0f, 900f)));
            CfgKillDelayMax = cfg.Bind("Gamble", "KillBindDelayMaxSec", 120f,
                new ConfigDescription(
                    "killbind 命中后最长等待时间（秒），必须不小于最小值。\n" +
                    "Maximum delay (seconds) after a killbind hit; clamped to at least the minimum.",
                    new AcceptableValueRange<float>(0f, 900f)));
            CfgKickEnabled = cfg.Bind("Gamble", "SelfKickEnabled", true,
                "selfkick：玩满指定天数后持续掷骰，命中就强制断开连接退出房间。\n" +
                "Selfkick: after N days played, keep rolling; on hit, force-disconnect yourself.");
            CfgKickOneInN = cfg.Bind("Gamble", "SelfKickOneInN", 10000,
                new ConfigDescription(
                    "selfkick 概率分母：10000 表示每次检查 1/10000，调成 1 就是下一次检查必踢（自己测流程时用）。\n" +
                    "Selfkick denominator: 10000 means 1/10000 per check; set 1 to get kicked on the next check.",
                    new AcceptableValueRange<int>(1, 1000000)));
            CfgKickAfterDays = cfg.Bind("Gamble", "SelfKickAfterDays", 1,
                new ConfigDescription(
                    "在房间里玩满多少天后才开始计算概率：1 = 玩完一整天后开始，0 = 落地就开始。\n" +
                    "How many completed days are required before selfkick starts rolling (0 = right after landing).",
                    new AcceptableValueRange<int>(0, 100)));
            CfgKickCheckSec = cfg.Bind("Gamble", "SelfKickCheckIntervalSec", 1f,
                new ConfigDescription(
                    "selfkick 检查间隔（秒）：每隔这么久掷一次骰。间隔越大概率越难撞上。\n" +
                    "Selfkick check interval (seconds). Larger interval = rarer hit.",
                    new AcceptableValueRange<float>(0.2f, 60f)));

            if (_host == null)
            {
                _host = new GameObject("LethalMenuUI_Gamble");
                UnityEngine.Object.DontDestroyOnLoad(_host);
                _host.AddComponent<GambleDriver>();
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 实验玩法模块已装载（默认关闭，配置段 [Gamble]）");
            }

            LethalMenuUIPlugin.L.LogInfo($"[LethalMenuUI] 实验玩法配置：killbind=1/{CfgKillOneInN.Value}（延迟 {CfgKillDelayMin.Value}~{CfgKillDelayMax.Value} 秒），" +
                                   $"selfkick=1/{CfgKickOneInN.Value}（满 {CfgKickAfterDays.Value} 天后，每 {CfgKickCheckSec.Value} 秒检查一次）");
        }

        /// <summary>每帧由 GambleDriver 调用：先维护「局/天数」状态，再跑两个玩法的判定。</summary>
        internal static void Tick()
        {
            try
            {
                StartOfRound sor = StartOfRound.Instance;

                // 换了一份存档 / 回到主菜单重新开局，所有本地状态清零，避免跨局串味。
                if (sor != _lastShip)
                {
                    _lastShip = sor;
                    _wasLanded = false;
                    _lands = 0;
                    _daysCompleted = 0;
                    _killRolledLand = -1;
                    _killDueAt = -1f;
                    _kickAccum = 0f;
                    _kickFiring = false;
                    _kickFireAt = -1f;
                    _kickLoggedReady = false;
                }

                TrackLanding(sor);

                if (Enabled && (KillEnabled || KickEnabled))
                {
                    TickKillBind();
                    TickSelfKick(Time.deltaTime);
                }
            }
            catch (Exception e)
            {
                if (Time.frameCount % 300 == 0)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 实验玩法 Tick 异常: " + e.Message);
                }
            }
        }

        /// <summary>用 shipHasLanded 的边沿判「落地 = 新一局开始」「离地 = 这一天结束了」。</summary>
        private static void TrackLanding(StartOfRound sor)
        {
            bool landed = sor != null && sor.shipHasLanded && !sor.inShipPhase;

            if (landed == _wasLanded)
            {
                return;
            }

            if (landed)
            {
                _lands++;
                _kickAccum = 0f;
                ArmKillBind();
            }
            else
            {
                _daysCompleted++;
                _killDueAt = -1f;
            }

            _wasLanded = landed;
        }

        // —————————————————————————— killbind ——————————————————————————

        /// <summary>落地开局那一刻掷一次骰。命中就排一个随机延迟，到点执行处决。</summary>
        private static void ArmKillBind()
        {
            if (!KillEnabled || _killRolledLand == _lands)
            {
                return;
            }

            _killRolledLand = _lands;
            int n = Mathf.Max(1, CfgKillOneInN != null ? CfgKillOneInN.Value : 1000);
            bool hit = UnityEngine.Random.Range(0, n) < 1;
            LethalMenuUIPlugin.L.LogInfo($"[LethalMenuUI] killbind 掷骰（第 {_lands} 局）：1/{n} → {(hit ? "命中" : "未命中")}");

            if (!hit)
            {
                return;
            }

            float min = Mathf.Max(0f, CfgKillDelayMin != null ? CfgKillDelayMin.Value : 10f);
            float max = Mathf.Max(min, CfgKillDelayMax != null ? CfgKillDelayMax.Value : 120f);
            float delay = UnityEngine.Random.Range(min, max);
            _killDueAt = Time.time + delay;

            int secs = Mathf.RoundToInt(delay);
            Tip("killbind",
                $"本轮你被抽中了，约 {secs} 秒后自动处决。",
                $"You were rolled this round. Execution in about {secs}s.",
                true);
        }

        private static void TickKillBind()
        {
            if (!KillEnabled)
            {
                _killDueAt = -1f;
                return;
            }

            if (_killDueAt <= 0f || Time.time < _killDueAt)
            {
                return;
            }

            _killDueAt = -1f;
            PlayerControllerB player = LocalPlayer();
            if (player == null || player.isPlayerDead)
            {
                return;
            }

            try
            {
                // 走原版死亡流程：掉装备、出尸体、镜头切到观战，并同步给房间里其他客户端。
                player.KillPlayer(Vector3.zero, true, CauseOfDeath.Unknown, 0);
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] killbind 命中：已处决本地玩家");
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] killbind 执行失败: " + e.Message);
            }
        }

        // —————————————————————————— selfkick ——————————————————————————

        private static void TickSelfKick(float dt)
        {
            if (!KickEnabled)
            {
                _kickAccum = 0f;
                _kickFiring = false;
                return;
            }

            if (_kickFiring)
            {
                if (!_wasLanded)
                {
                    _kickFiring = false;
                    return;
                }
                if (Time.time >= _kickFireAt)
                {
                    DoDisconnect();
                }
                return;
            }

            // 只在星球上「在房间里玩」的时候算，飞船里、过场里都不算。
            if (!_wasLanded)
            {
                _kickAccum = 0f;
                _kickLoggedReady = false;
                return;
            }

            int afterDays = Mathf.Max(0, CfgKickAfterDays != null ? CfgKickAfterDays.Value : 1);
            if (_daysCompleted < afterDays)
            {
                return;
            }

            PlayerControllerB player = LocalPlayer();
            if (player == null || player.isPlayerDead)
            {
                return;
            }

            if (!_kickLoggedReady)
            {
                _kickLoggedReady = true;
                LethalMenuUIPlugin.L.LogInfo($"[LethalMenuUI] selfkick 已进入判定阶段（已完成 {_daysCompleted} 天，门槛 {afterDays} 天）");
            }

            float interval = Mathf.Clamp(CfgKickCheckSec != null ? CfgKickCheckSec.Value : 1f, 0.2f, 60f);
            int n = Mathf.Max(1, CfgKickOneInN != null ? CfgKickOneInN.Value : 10000);

            _kickAccum += dt;

            // 一帧里最多补几次检查，防止卡顿后一口气补上百次把概率算歪。
            int guard = 0;
            while (_kickAccum >= interval && guard++ < 8)
            {
                _kickAccum -= interval;
                if (UnityEngine.Random.Range(0, n) < 1)
                {
                    ArmSelfKick();
                    return;
                }
            }
        }

        /// <summary>命中后先给玩家一条提示，1.5 秒再断，避免看起来像客户端崩溃。</summary>
        private static void ArmSelfKick()
        {
            _kickFiring = true;
            _kickFireAt = Time.time + 1.5f;
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] selfkick 命中：1.5 秒后强制断开连接退出房间");
            Tip("selfkick",
                "连接突然中断了，你正在退出房间…",
                "Your connection dropped. Leaving the room...",
                true);
        }

        private static void DoDisconnect()
        {
            try
            {
                GameNetworkManager gnm = GameNetworkManager.Instance;
                if (gnm != null && !gnm.isDisconnecting)
                {
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] selfkick 执行：调用 GameNetworkManager.Disconnect()");
                    gnm.Disconnect();
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] selfkick 执行失败: " + e.Message);
            }
        }

        // —————————————————————————— 工具 ——————————————————————————

        private static PlayerControllerB LocalPlayer()
        {
            GameNetworkManager gnm = GameNetworkManager.Instance;
            return gnm != null ? gnm.localPlayerController : null;
        }

        private static void Tip(string header, string chineseBody, string englishBody, bool warning)
        {
            try
            {
                HUDManager hud = HUDManager.Instance;
                if (hud == null)
                {
                    return;
                }
                hud.DisplayTip(header, Tr(chineseBody, englishBody), isWarning: warning);
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 玩法提示显示失败: " + e.Message);
            }
        }

        /// <summary>本模组自带的中英双语选择，跟随 LethalMenuUI 的语言配置。</summary>
        internal static string Tr(string chinese, string english)
        {
            return ConfigLocale.IsChinese ? chinese : (string.IsNullOrEmpty(english) ? chinese : english);
        }
    }

    /// <summary>每帧驱动一次 Gamble.Tick()。挂在常驻隐藏物体上，跨场景不销毁。</summary>
    internal sealed class GambleDriver : MonoBehaviour
    {
        private void Update()
        {
            Gamble.Tick();
        }
    }
}
