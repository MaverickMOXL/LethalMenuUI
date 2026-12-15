using System;
using System.Diagnostics;
using UnityEngine;
using BepInEx.Configuration;

namespace LethalMenuUI
{
    /// <summary>
    /// 轻量性能探针：仅在 Debug.PerfLog 打开时累积统计，关闭时每帧只多两次 bool 判断。
    /// 每个采样窗口输出一行摘要（帧耗时、本插件自身耗时、托管分配、GC 次数、热路径重刷次数），
    /// 用于优化前后在同环境、同场景下做对比。
    /// 说明：Mono 运行时不支持 GC.GetTotalAllocatedBytes，本构建的 Unity 也未导出 ProfilerRecorder，
    /// 因此托管分配采用「帧内托管堆净增采样」：BeginFrame/EndFrame 各取一次 GC.GetTotalMemory(false)，
    /// 只统计 LethalMenuUI 自身 Update 执行期间的净增字节，且该帧没有发生 GC0 时才计入。
    /// </summary>
    internal static class PerfProbe
    {
        internal static ConfigEntry<bool> CfgPerfLog;
        internal static ConfigEntry<float> CfgPerfInterval;

        private static bool _on;
        private static float _interval = 10f;
        private static float _nextReport;
        private static bool _probed;

        // 帧统计
        private static long _frames;
        private static double _frameSum;
        private static double _frameMax;
        private static double _selfSum;
        private static double _selfMax;
        private static long _tickStart;
        private static long _allocSum;
        private static long _frameAllocStart;
        private static int _frameGc0Start;

        // 窗口间差值
        private static int _gc0Prev = -1;
        private static int _gc1Prev = -1;
        private static int _gc2Prev = -1;
        private static long _menuHeavyPrev;
        private static long _settingsHeavyPrev;
        private static long _menuDressPrev;
        private static long _settingsTabPrev;
        private static long _launchPrev;
        private static long _launchTickPrev;
        private static long _launchNoScriptPrev;
        private static long _launchThrottlePrev;

        // 复用的输出缓冲，避免探针自己产生分配

        // ==== 分项计时 ====
        // 只回答一个问题：LethalMenuUI 自身那零点几毫秒，究竟花在哪个模块上。
        // 各项一个 Stopwatch 时间戳，开销纳秒级；PerfLog 关闭时 SecStart/SecStop 第一行就返回。
        internal const int SecMenu = 0;
        internal const int SecEsc = 1;
        internal const int SecNotice = 2;
        internal const int SecSettings = 3;
        internal const int SecLoading = 4;
        internal const int SecTips = 5;
        internal const int SecCount = 11;

        // 主菜单每帧内部再拆三段：公告置顶、子页判断、淡入与诊断。主菜单占了 LethalMenuUI 自身九成开销，
        // 光知道"主菜单贵"不够，得知道是哪一段在烧。
        // 启动界面（LANOrOnline 那套）跟主菜单挤在同一个计时段里，单独拎出来才能知道到底是哪边在烧。
        internal const int SecLaunch = 9;
        // 启动页每秒一次的 FindObjectOfType 全场景扫描，单独计一笔，别跟排版混在一起。
        internal const int SecLaunchScan = 10;

        private static readonly double[] _secSum = new double[SecCount];
        private static readonly double[] _secMax = new double[SecCount];
        private static readonly string[] _secName = { "主菜单", "ESC", "提示弹窗", "设置页", "载入", "按键指引", "·公告", "·子页判", "·淡入诊断", "启动页", "·扫描" };
        private static long _secT0;

        internal static void SecStart()
        {
            if (!_on) return;
            _secT0 = Stopwatch.GetTimestamp();
        }

        internal static void SecStop(int i)
        {
            if (!_on || i < 0 || i >= SecCount) return;
            double ms = (Stopwatch.GetTimestamp() - _secT0) * 1000.0 / Stopwatch.Frequency;
            _secSum[i] += ms;
            if (ms > _secMax[i]) _secMax[i] = ms;
        }

        // 嵌套子段专用：外层 SecStart/SecStop 占着 _secT0，子段不能再动它，否则外层时长会被截断。
        private static long _secT1;

        internal static void SubStart()
        {
            if (!_on) return;
            _secT1 = Stopwatch.GetTimestamp();
        }

        internal static void SubStop(int i)
        {
            if (!_on || i < 0 || i >= SecCount) return;
            double ms = (Stopwatch.GetTimestamp() - _secT1) * 1000.0 / Stopwatch.Frequency;
            _secSum[i] += ms;
            if (ms > _secMax[i]) _secMax[i] = ms;
        }

        internal static bool Enabled { get { return _on; } }

        /// <summary>读取配置并重置统计窗口；配置变更时也会被调用。</summary>
        internal static void Apply()
        {
            try
            {
                _on = CfgPerfLog != null && CfgPerfLog.Value;
                if (CfgPerfInterval != null) _interval = Mathf.Max(1f, CfgPerfInterval.Value);
            }
            catch (Exception e)
            {
                LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 性能探针配置读取失败：" + e.Message);
                _on = false;
            }

            if (_on && !_probed)
            {
                _probed = true;
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI][Perf] 性能探针开启，采样窗口="
                    + _interval.ToString("0.0") + "s，托管分配=帧内托管堆净增采样");
            }

            Reset();
            _gc0Prev = -1;
            _gc1Prev = -1;
            _gc2Prev = -1;
            _nextReport = Time.unscaledTime + _interval;
        }

        private static void Reset()
        {
            _frames = 0;
            _frameSum = 0.0;
            _frameMax = 0.0;
            _selfSum = 0.0;
            _selfMax = 0.0;
            _allocSum = 0;
        }

        /// <summary>帧开始：由 LethalMenuUIRunner.Update 调用。</summary>
        internal static void BeginFrame()
        {
            if (!_on) return;
            _tickStart = Stopwatch.GetTimestamp();
            _frameAllocStart = GC.GetTotalMemory(false);
            _frameGc0Start = GC.CollectionCount(0);
        }

        /// <summary>帧结束：累积本帧数据，到窗口边界输出摘要。</summary>
        internal static void EndFrame()
        {
            if (!_on) return;

            long end = Stopwatch.GetTimestamp();
            double selfMs = (end - _tickStart) * 1000.0 / Stopwatch.Frequency;
            double frameMs = Time.unscaledDeltaTime * 1000.0;

            _frames++;
            _frameSum += frameMs;
            if (frameMs > _frameMax) _frameMax = frameMs;
            _selfSum += selfMs;
            if (selfMs > _selfMax) _selfMax = selfMs;

            if (GC.CollectionCount(0) == _frameGc0Start)
            {
                long nowMem = GC.GetTotalMemory(false);
                if (nowMem > _frameAllocStart) _allocSum += nowMem - _frameAllocStart;
            }

            if (Time.unscaledTime >= _nextReport) Report();
        }

        private static void Report()
        {
            _nextReport = Time.unscaledTime + _interval;

            long frames = _frames;
            double avgFrame = frames > 0 ? _frameSum / frames : 0.0;
            double avgSelf = frames > 0 ? _selfSum / frames : 0.0;

            long heap = -1;
            try { heap = GC.GetTotalMemory(false); }
            catch (Exception) { }

            int g0 = GC.CollectionCount(0);
            int g1 = GC.CollectionCount(1);
            int g2 = GC.CollectionCount(2);
            int d0 = _gc0Prev >= 0 ? g0 - _gc0Prev : 0;
            int d1 = _gc1Prev >= 0 ? g1 - _gc1Prev : 0;
            int d2 = _gc2Prev >= 0 ? g2 - _gc2Prev : 0;
            _gc0Prev = g0;
            _gc1Prev = g1;
            _gc2Prev = g2;

            long mh = MenuUi.HeavyRuns;
            long sh = SettingsUi.HeavyRuns;
            long mhD = mh - _menuHeavyPrev;
            long shD = sh - _settingsHeavyPrev;
            _menuHeavyPrev = mh;
            _settingsHeavyPrev = sh;

            long md = MenuUi.DressRuns;
            long st = SettingsUi.TabRefreshRuns;
            long mdD = md - _menuDressPrev;
            long stD = st - _settingsTabPrev;
            _menuDressPrev = md;
            _settingsTabPrev = st;

            double allocPerFrameKb = frames > 0 ? _allocSum / 1024.0 / frames : 0.0;

            // 启动页真正执行排版的次数：跟帧数一比就知道巡检节流到底有没有生效。
            long ap = LaunchUi.LaunchRuns;
            long apD = ap - _launchPrev;
            _launchPrev = ap;
            long tc = LaunchUi.TickCalls;
            long tcD = tc - _launchTickPrev;
            _launchTickPrev = tc;
            long ns = LaunchUi.StatNoScript;
            long nsD = ns - _launchNoScriptPrev;
            _launchNoScriptPrev = ns;
            long th = LaunchUi.StatThrottle;
            long thD = th - _launchThrottlePrev;
            _launchThrottlePrev = th;

            string line = "[LethalMenuUI][Perf] 窗口=" + _interval.ToString("0.0") + "s 帧数=" + frames
                + " 平均帧耗时=" + avgFrame.ToString("0.00") + "ms 最大帧耗时=" + _frameMax.ToString("0.00") + "ms"
                + " | LethalMenuUI自身 平均=" + avgSelf.ToString("0.000") + "ms 最大=" + _selfMax.ToString("0.000") + "ms"
                + " | 托管分配=" + allocPerFrameKb.ToString("0.0") + "KB/帧 总" + (_allocSum / 1048576.0).ToString("0.00") + "MB"
                + " | 堆=" + (heap >= 0 ? (heap / 1048576.0).ToString("0.0") : "-1") + "MB"
                + " GC0=" + d0 + " GC1=" + d1 + " GC2=" + d2
                + " | 主菜单重活=" + mhD + " 主菜单上色=" + mdD
                + " 设置页重活=" + shD + " 设置页标签刷新=" + stD
                + " 启动页重排=" + apD + " 启动页调用=" + tcD + " 节流=" + thD + " 无脚本=" + nsD;

            try { LethalMenuUIPlugin.L.LogInfo(line); }
            catch (Exception) { }

            // 分项：每帧平均耗时，谁最贵一眼能看出来。
            try
            {
                string detail = "[LethalMenuUI][Perf] 分项(ms/帧):";
                for (int i = 0; i < SecCount; i++)
                {
                    double avg = frames > 0 ? _secSum[i] / frames : 0.0;
                    if (avg < 0.0005 && _secMax[i] < 0.001)
                    {
                        continue;
                    }

                    detail += " " + _secName[i] + "=" + avg.ToString("0.000") + "(max " + _secMax[i].ToString("0.000") + ")";
                }

                LethalMenuUIPlugin.L.LogInfo(detail);
            }
            catch (Exception) { }

            for (int i = 0; i < SecCount; i++)
            {
                _secSum[i] = 0.0;
                _secMax[i] = 0.0;
            }

            Reset();
        }
    }
}


