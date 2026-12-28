using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LethalMenuUI
{
    /// <summary>
    /// 独立于插件组件的运行时驱动：轮询当前活动场景，在关键界面出现后执行布局改造/探针抓取。
    /// 生命周期兜底：Instance 丢失时自动从场景中找回或新建隐藏常驻宿主，保证 Tick 与协程永不失去驱动。
    /// </summary>
    public class LethalMenuUIRunner : MonoBehaviour
    {
        private const string SceneLaunchOptions = "InitSceneLaunchOptions";
        private const string SceneInit = "InitScene";
        private const string SceneMainMenu = "MainMenu";
        private const string HostName = "LethalMenuUI_Runner";

        private string _lastScene;
        private int _lastSceneHandle = -1;
        private bool _menuScene;
        private bool _launchScene;
        private bool _menuFamilyScene;
        private long _frames;

        private static int _recreateLogs;
        private static int _destroyLogs;
        private static bool _sceneHooked;

        /// <summary>当前存活的 Runner 实例，供 SettingsUi 启动兜底协程时取用。</summary>
        internal static LethalMenuUIRunner Instance { get; private set; }

        /// <summary>
        /// 确保 Runner 实例就绪：引用存活直接返回；引用失效则先从场景中找回同名存活组件，
        /// 仍找不到则新建隐藏的常驻宿主 GameObject 并 DontDestroyOnLoad。
        /// </summary>
        internal static LethalMenuUIRunner EnsureInstance(string reason)
        {
            HookSceneEvents();

            if (Instance != null)
            {
                return Instance;
            }

            Instance = null;

            // 1) 引用丢了但场上组件仍在：直接接管，避免重复新建。
            LethalMenuUIRunner found = null;
            try
            {
                found = UnityEngine.Object.FindObjectOfType<LethalMenuUIRunner>();
            }
            catch (Exception e)
            {
                if (LethalMenuUIPlugin.L != null)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 查找 Runner 实例失败: " + e.Message);
                }
            }

            if (found != null)
            {
                Instance = found;
                // 正常运行里只留第一条（启动首场景清理旧宿主属预期），其余仅在开发者选项打开时输出，
                // 避免正式环境日志里出现一堆看着像故障的「重建」警告。
                if (LethalMenuUIPlugin.DiagLog || _recreateLogs == 0)
                {
                    _recreateLogs++;
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] Runner 已从场景找回存活实例，原因=" + reason
                        + "，场景=" + SafeSceneName() + "，帧=" + Time.frameCount);
                }

                return Instance;
            }

            // 2) 场上确实没有：新建隐藏常驻宿主。
            try
            {
                var go = new GameObject(HostName);
                go.hideFlags = HideFlags.HideInHierarchy;
                UnityEngine.Object.DontDestroyOnLoad(go);
                Instance = go.AddComponent<LethalMenuUIRunner>();

                if (LethalMenuUIPlugin.DiagLog || _recreateLogs == 0)
                {
                    _recreateLogs++;
                    LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] Runner 已就绪（新建隐藏常驻宿主），原因=" + reason
                        + "，场景=" + SafeSceneName() + "，帧=" + Time.frameCount);
                }
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogError("[LethalMenuUI] Runner 新建失败: " + e);
                Instance = null;
            }

            return Instance;
        }

        /// <summary>场景切换后立刻校验一次，防止场景销毁把驱动链带走。</summary>
        private static void HookSceneEvents()
        {
            if (_sceneHooked)
            {
                return;
            }

            try
            {
                SceneManager.sceneLoaded += OnSceneLoaded;
                _sceneHooked = true;
            }
            catch (Exception e)
            {
                if (LethalMenuUIPlugin.L != null)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 挂载 sceneLoaded 失败: " + e.Message);
                }
            }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureInstance("sceneLoaded:" + scene.name);
        }

        private static string SafeSceneName()
        {
            try
            {
                return SceneManager.GetActiveScene().name;
            }
            catch
            {
                return "?";
            }
        }

        private void Awake()
        {
            Instance = this;
            _frames = 0;
            LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] Runner 创建/就绪：" + name + "，场景=" + SafeSceneName()
                + "，帧=" + Time.frameCount);
            HookSceneEvents();
        }

        private void OnDestroy()
        {
            // 启动早期首次宿主会随首个场景被清理一次，这是预期流程；正常只在首条记 Info，
            // 反复销毁只在开发者选项打开时才当警告打出来。
            if (LethalMenuUIPlugin.DiagLog || _destroyLogs == 0)
            {
                _destroyLogs++;
                var msg = "[LethalMenuUI] Runner 宿主销毁：" + name + "，场景=" + SafeSceneName()
                    + "，帧=" + Time.frameCount + "，是否当前实例=" + ReferenceEquals(Instance, this);
                if (_destroyLogs == 1)
                {
                    LethalMenuUIPlugin.L.LogInfo(msg + "（启动首场景清理旧宿主，属预期，稍后自动重建）");
                }
                else
                {
                    LethalMenuUIPlugin.L.LogWarning(msg);
                }
            }

            if (ReferenceEquals(Instance, this))
            {
                Instance = null;
            }
        }

        private void Update()
        {
            PerfProbe.BeginFrame();

            // 动效补间统一在这里驱动：不受 timeScale 影响，暂停菜单与载入界面里也能走完。
            // 没有补间在跑时内部只做一次空表判断，等同白送。
            UiMotion.Tick();
            // 心跳：证明 Update 驱动真的在跑，与 SettingsUi 的 Tick 心跳对照可定位断链点。
            // 周期心跳只在开发者选项打开时输出，正常游玩不往日志里刷这条。
            _frames++;
            if (_frames == 1 || (_frames % 3600 == 0 && LethalMenuUIPlugin.DiagLog))
            {
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] Runner 心跳：第 " + _frames + " 帧");
            }

            // 自愈：万一静态引用被清空（例如外部脚本或场景卸载触发），本帧立刻接管回来。
            if (!ReferenceEquals(Instance, this))
            {
                Instance = this;
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] Runner 实例引用自愈：帧=" + Time.frameCount);
            }

            // ==== 场景上下文（性能）====
            // 用 Scene.handle（int）判断场景是否变化，不再每帧取 scene.name —— 后者每次都会分配一个新字符串。
            // 同时标出「主菜单家族场景 / 主菜单 / 启动页」，让只在特定场景有意义的模块直接跳过轮询：
            //   · 进图后 MenuManager 不存在，MenuUi 原逻辑每 1 秒 FindObjectsOfType 全场景空找一次；
            //   · 主菜单里没有 QuickMenuManager，EscUi 原逻辑每 0.05 秒 FindObjectOfType + 扫 Canvas 一次；
            //   · 启动页脚本只在 InitSceneLaunchOptions 存在，LaunchUi 原逻辑在主菜单/进图后每 0.25 秒全场景找一次。
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.handle != _lastSceneHandle)
            {
                _lastSceneHandle = activeScene.handle;
                string name = activeScene.name;
                _lastScene = name;
                _menuScene = name == SceneMainMenu;
                _launchScene = name == SceneLaunchOptions;
                _menuFamilyScene = _menuScene || _launchScene || name == SceneInit;
                if (_menuFamilyScene)
                {
                    LethalMenuUIPlugin.L.LogInfo($"[LethalMenuUI] 进入场景: {name}");
                    StartCoroutine(HandleScene(name));
                }
            }

            // 调试命令通道（默认关闭）：与场景无关，游戏内的 esc:open / notice:show 等指令也要能收到。
            if (LethalMenuUIPlugin.CfgCmdHook.Value)
            {
                try
                {
                    MenuUi.PollCmd();
                }
                catch (Exception e)
                {
                    if (LethalMenuUIPlugin.L != null)
                    {
                        LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 调试命令通道异常: " + e.Message);
                    }
                }
            }

            if (_menuFamilyScene)
            {
                try
                {
                    if (_menuScene)
                    {
                        PerfProbe.SecStart();
                        MenuUi.Tick();
                        PerfProbe.SecStop(PerfProbe.SecMenu);
                    }

                    if (_launchScene)
                    {
                        // 启动界面单独计时：它原本跟主菜单挤在一个段里，分不清到底哪边在烧帧时间。
                        PerfProbe.SecStart();
                        LaunchUi.Tick();
                        PerfProbe.SecStop(PerfProbe.SecLaunch);
                    }
                }
                catch (Exception e)
                {
                    LethalMenuUIPlugin.L.LogError("[LethalMenuUI] UI 改造异常: " + e);
                }
            }

            // 进游戏后的 ESC 暂停菜单：独立兜底，出问题不连累主菜单与公告面板。主菜单场景不参与。
            if (!_menuFamilyScene)
            {
                try
                {
                    PerfProbe.SecStart();
                    EscUi.Tick();
                }
                catch (Exception e)
                {
                    if (LethalMenuUIPlugin.L != null)
                    {
                        LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] ESC 菜单异常: " + e.Message);
                    }
                }
                finally
                {
                    PerfProbe.SecStop(PerfProbe.SecEsc);
                }
            }

            // 主菜单的错误/提示弹窗（MenuNotification）：同样独立兜底。
            try
            {
                PerfProbe.SecStart();
                NoticeUi.Tick();
            }
            catch (Exception e)
            {
                if (LethalMenuUIPlugin.L != null)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 提示弹窗异常: " + e.Message);
                }
            }
            finally
            {
                PerfProbe.SecStop(PerfProbe.SecNotice);
            }

            // 设置页重排单独兜底：设置页出问题不能连累主菜单与启动界面。
            try
            {
                PerfProbe.SecStart();
                SettingsUi.Tick();
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogError("[LethalMenuUI] 设置页异常: " + e);
            }
            finally
            {
                PerfProbe.SecStop(PerfProbe.SecSettings);
            }

            // 载入提示（进图前的「正在载入……」）：Minimal 下挪到菜单列下方并加半透黑底板。
            try
            {
                PerfProbe.SecStart();
                LoadingUi.Tick();
            }
            catch (Exception e)
            {
                if (LethalMenuUIPlugin.L != null)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 载入提示异常: " + e.Message);
                }
            }
            finally
            {
                PerfProbe.SecStop(PerfProbe.SecLoading);
            }

            // 右上角按键指引（行走 / 冲刺 / 扫描 / 动作菜单）：只在游戏内 HUD 存在，主菜单家族场景跳过。
            if (!_menuFamilyScene)
            {
                try
                {
                    PerfProbe.SecStart();
                    ControlTipsUi.Tick();
                }
                catch (Exception e)
                {
                    if (LethalMenuUIPlugin.L != null)
                    {
                        LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 按键指引异常: " + e.Message);
                    }
                }
                finally
                {
                    PerfProbe.SecStop(PerfProbe.SecTips);
                }
            }

            // 配置面板元数据本地化：只为 LethalConfig 面板里的分区名/项名/说明/下拉值取词，内部自带节流与缺依赖空转。
            try
            {
                ConfigLocale.Tick();
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogError("[LethalMenuUI] 配置面板本地化异常: " + e);
            }

            // [Debug] 显示公告的按钮型配置项：LethalConfig 就绪后注册按钮项，并随语言刷新名称/说明/按钮文字。
            try
            {
                NewsForce.Tick();
            }
            catch (Exception e)
            {
                if (LethalMenuUIPlugin.L != null) LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] NewsForce.Tick 异常: " + e.Message);
            }

            // 性能探针：只在 Debug.PerfLog 打开时累积统计，关闭时是两次 bool 判断。
            PerfProbe.EndFrame();
        }

        private IEnumerator HandleScene(string name)
        {
            yield return new WaitForSecondsRealtime(1.5f);

            if (LethalMenuUIPlugin.CfgDumpUi.Value)
            {
                try
                {
                    UiDump.DumpScene(name, LethalMenuUIPlugin.DumpDir);
                }
                catch (Exception e)
                {
                    LethalMenuUIPlugin.L.LogError("UI dump 失败: " + e);
                }

                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();

                string shot = Path.Combine(LethalMenuUIPlugin.DumpDir, name + "_shot.png");
                try
                {
                    ScreenCapture.CaptureScreenshot(shot);
                    LethalMenuUIPlugin.L.LogInfo($"[LethalMenuUI] 已请求截图: {shot}");
                }
                catch (Exception e)
                {
                    LethalMenuUIPlugin.L.LogWarning("截图失败: " + e.Message);
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (name == SceneLaunchOptions && LethalMenuUIPlugin.CfgProbeAdvance.Value)
            {
                yield return new WaitForSecondsRealtime(1.5f);
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 探针推进 -> InitScene");
                SceneManager.LoadScene(SceneInit);
            }
        }
    }
}
