using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LethalMenuUI
{
    /// <summary>
    /// 动效曲线族。与 miuix / Material 3 的 easing 语汇对齐：
    /// standard 用于常规状态切换，emphasized 用于需要被注意到的进场，decelerate 用于出现，accelerate 用于消失。
    /// </summary>
    internal enum MotionCurve
    {
        Linear = 0,
        Standard = 1,
        StandardDecelerate = 2,
        StandardAccelerate = 3,
        Emphasized = 4,
        EmphasizedDecelerate = 5,
        EmphasizedAccelerate = 6,
        Spring = 7
    }

    /// <summary>
    /// 时长分档（秒）。把随手写的零散数值收敛成固定档位，保证同类交互在全模组内节奏一致：
    /// Short 用于状态反馈，Medium 用于组件进出，Long 用于整屏或弹窗。
    /// </summary>
    internal enum MotionDuration
    {
        Short1 = 0,
        Short2 = 1,
        Short3 = 2,
        Short4 = 3,
        Medium1 = 4,
        Medium2 = 5,
        Medium3 = 6,
        Medium4 = 7,
        Long1 = 8,
        Long2 = 9,
        Long3 = 10,
        Long4 = 11
    }

    /// <summary>
    /// 轻量动效层：只做两件事，一是给一个时长加一个回调，逐帧把进度 0 到 1 推给调用方；
    /// 二是提供通用状态过渡器 StateTransition，把颜色、透明度、缩放、位置平滑推过去。
    /// 不依赖第三方补间库，也不往场景里塞组件，驱动源是 Tick，由 Runner 每帧调一次。
    /// 全部使用 unscaledDeltaTime，游戏暂停或慢动作时 UI 动效照常顺滑；
    /// 且所有动画只写外观不写交互，中途被打断也不会留下点不动的控件。
    /// </summary>
    internal static class UiMotion
    {
        // 历史常量，数值保持不变，多处界面直接引用，改值会整体改变观感节奏。
        internal const float HoverDuration = 0.16f;
        internal const float PressDuration = 0.10f;
        internal const float DialogEnterDuration = 0.30f;
        internal const float DialogExitDuration = 0.20f;
        internal const float DimInDuration = 0.30f;
        internal const float DimOutDuration = 0.35f;
        internal const float SlideDuration = 0.26f;

        internal const float DialogDamping = 0.82f;
        internal const float DialogResponse = 0.30f;
        internal const float DialogScaleFrom = 0.96f;

        // 时长分档，新增。
        internal const float DurationShort1 = 0.05f;
        internal const float DurationShort2 = 0.10f;
        internal const float DurationShort3 = 0.15f;
        internal const float DurationShort4 = 0.20f;
        internal const float DurationMedium1 = 0.25f;
        internal const float DurationMedium2 = 0.30f;
        internal const float DurationMedium3 = 0.35f;
        internal const float DurationMedium4 = 0.40f;
        internal const float DurationLong1 = 0.45f;
        internal const float DurationLong2 = 0.50f;
        internal const float DurationLong3 = 0.55f;
        internal const float DurationLong4 = 0.60f;

        /// <summary>时长档位换算为秒。</summary>
        internal static float DurationOf(MotionDuration bucket)
        {
            switch (bucket)
            {
                case MotionDuration.Short1: return DurationShort1;
                case MotionDuration.Short2: return DurationShort2;
                case MotionDuration.Short3: return DurationShort3;
                case MotionDuration.Short4: return DurationShort4;
                case MotionDuration.Medium1: return DurationMedium1;
                case MotionDuration.Medium2: return DurationMedium2;
                case MotionDuration.Medium3: return DurationMedium3;
                case MotionDuration.Medium4: return DurationMedium4;
                case MotionDuration.Long1: return DurationLong1;
                case MotionDuration.Long2: return DurationLong2;
                case MotionDuration.Long3: return DurationLong3;
                default: return DurationLong4;
            }
        }

        /// <summary>缓动函数，输入零到一的线性进度，输出缓动进度。</summary>
        internal delegate float EaseFunc(float t);

        // 历史曲线，保留原实现与数值。

        internal static float Decelerate(float t, float factor = 1.5f)
        {
            return 1f - Mathf.Pow(1f - Mathf.Clamp01(t), factor);
        }

        internal static float Accelerate(float t, float factor = 1.5f)
        {
            return Mathf.Pow(Mathf.Clamp01(t), factor);
        }

        internal static float SinOut(float t)
        {
            return Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI * 0.5f);
        }

        internal static float Decelerate15(float t)
        {
            return Decelerate(t, 1.5f);
        }

        /// <summary>弹簧值，seconds 为秒，返回收敛到一的数值，允许轻微过冲后回落。</summary>
        internal static float SpringValue(float seconds, float damping, float response)
        {
            if (seconds <= 0f) return 0f;
            float omega = 2f * Mathf.PI / Mathf.Max(0.05f, response);
            float zeta = Mathf.Clamp(damping, 0.2f, 1f);
            float decay = Mathf.Exp(-zeta * omega * seconds);
            float domega = omega * Mathf.Sqrt(Mathf.Max(0.0001f, 1f - zeta * zeta));
            float angle = domega * seconds;
            return 1f - decay * (Mathf.Cos(angle) + (zeta * omega / Mathf.Max(0.0001f, domega)) * Mathf.Sin(angle));
        }

        /// <summary>弹簧值，t 为归一化进度。</summary>
        internal static float SpringNormalized(float t, float damping, float response)
        {
            return SpringValue(Mathf.Clamp01(t) * response * 2.4f, damping, response);
        }

        /// <summary>弹窗进场用的弹簧曲线，归一化输出。</summary>
        internal static float DialogSpring(float t)
        {
            return SpringNormalized(Mathf.Clamp01(t), DialogDamping, DialogResponse);
        }

        internal static Color LerpColor(Color a, Color b, float t)
        {
            return Color.Lerp(a, b, Mathf.Clamp01(t));
        }

        // 曲线族，新增。standard 与 emphasized 家族都用三次贝塞尔定义，和设计稿一一对应。
        // 控制点的 x 都落在零到一之间，曲线在 x 轴单调，因此用二分反解 x 到 t 足够稳，
        // 不需要牛顿迭代，也不会在一头一尾抖动。

        /// <summary>以 cubic-bezier 采样进度 t，t 为 x 轴进度。</summary>
        internal static float CubicBezier(float t, float x1, float y1, float x2, float y2)
        {
            float x = Mathf.Clamp01(t);
            if (x <= 0f) return 0f;
            if (x >= 1f) return 1f;

            float lo = 0f;
            float hi = 1f;
            float guess = x;
            for (int i = 0; i < 16; i++)
            {
                float cx = BezierAxis(guess, x1, x2);
                if (Mathf.Abs(cx - x) < 0.0004f) break;
                if (cx < x) lo = guess;
                else hi = guess;
                guess = (lo + hi) * 0.5f;
            }

            return BezierAxis(guess, y1, y2);
        }

        private static float BezierAxis(float u, float p1, float p2)
        {
            float v = 1f - u;
            return 3f * v * v * u * p1 + 3f * v * u * u * p2 + u * u * u;
        }

        internal static float StandardEasing(float t)
        {
            return CubicBezier(t, 0.2f, 0f, 0f, 1f);
        }

        internal static float EmphasizedEasing(float t)
        {
            return CubicBezier(t, 0.05f, 0.7f, 0.1f, 1f);
        }

        internal static float CurveValue(MotionCurve curve, float t)
        {
            switch (curve)
            {
                case MotionCurve.Standard: return StandardEasing(t);
                case MotionCurve.StandardDecelerate: return StandardDecelerateEase(t);
                case MotionCurve.StandardAccelerate: return StandardAccelerateEase(t);
                case MotionCurve.Emphasized: return EmphasizedEasing(t);
                case MotionCurve.EmphasizedDecelerate: return EmphasizedDecelerateEase(t);
                case MotionCurve.EmphasizedAccelerate: return EmphasizedAccelerateEase(t);
                case MotionCurve.Spring: return DialogSpring(t);
                default: return Mathf.Clamp01(t);
            }
        }

        /// <summary>曲线族换算为可复用的缓动委托，避免每次调用都新建闭包。</summary>
        internal static EaseFunc CurveOf(MotionCurve curve)
        {
            switch (curve)
            {
                case MotionCurve.Standard: return StandardEasing;
                case MotionCurve.StandardDecelerate: return StandardDecelerateEase;
                case MotionCurve.StandardAccelerate: return StandardAccelerateEase;
                case MotionCurve.Emphasized: return EmphasizedEasing;
                case MotionCurve.EmphasizedDecelerate: return EmphasizedDecelerateEase;
                case MotionCurve.EmphasizedAccelerate: return EmphasizedAccelerateEase;
                case MotionCurve.Spring: return DialogSpring;
                default: return LinearEase;
            }
        }

        private static float LinearEase(float t) { return Mathf.Clamp01(t); }

        private static float StandardDecelerateEase(float t) { return CubicBezier(t, 0f, 0f, 0f, 1f); }

        private static float StandardAccelerateEase(float t) { return CubicBezier(t, 0.3f, 0f, 1f, 1f); }

        private static float EmphasizedDecelerateEase(float t) { return CubicBezier(t, 0.05f, 0.7f, 0.1f, 1f); }

        private static float EmphasizedAccelerateEase(float t) { return CubicBezier(t, 0.3f, 0f, 0.8f, 0.15f); }

        // 补间，时长加进度回调。

        private sealed class Tween
        {
            internal float Duration;
            internal float Delay;
            internal float Elapsed;
            internal EaseFunc Ease;
            internal Action<float> Step;
            internal Action Done;
            internal bool Started;

            internal void Reset()
            {
                Duration = 0f;
                Delay = 0f;
                Elapsed = 0f;
                Ease = null;
                Step = null;
                Done = null;
                Started = false;
            }
        }

        private static readonly List<Tween> _active = new List<Tween>(16);
        private static readonly Stack<Tween> _pool = new Stack<Tween>(16);

        // 通用状态过渡器登记表，只登记真正在动的实例，静止时零遍历开销。
        private static readonly List<StateTransition> _states = new List<StateTransition>(32);

        /// <summary>启动一个补间，duration 秒内逐帧回调 step，done 在收尾帧调用一次。</summary>
        internal static void Run(float duration, Action<float> step, Action done = null, EaseFunc ease = null, float delay = 0f)
        {
            if (step == null) return;
            if (duration <= 0f && delay <= 0f)
            {
                step(1f);
                if (done != null) done();
                return;
            }

            Tween t = _pool.Count > 0 ? _pool.Pop() : new Tween();
            t.Duration = Mathf.Max(0f, duration);
            t.Delay = Mathf.Max(0f, delay);
            t.Elapsed = 0f;
            t.Ease = ease != null ? ease : (EaseFunc)StandardEasing;
            t.Step = step;
            t.Done = done;
            t.Started = false;
            _active.Add(t);
        }

        /// <summary>按同一个 step 回调取消补间，避免同一属性上多条动画叠加。</summary>
        internal static void Cancel(Action<float> step)
        {
            if (step == null) return;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(_active[i].Step, step)) continue;
                RecycleAt(i);
            }
        }

        internal static bool AnyRunning { get { return _active.Count > 0 || _states.Count > 0; } }

        /// <summary>清空全部补间与状态过渡，只丢动画不回滚已写入的外观值。</summary>
        internal static void Clear()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                RecycleAt(i);
            }

            _active.Clear();
            _states.Clear();
        }

        private static void RecycleAt(int index)
        {
            if (index < 0 || index >= _active.Count) return;
            Tween t = _active[index];
            _active.RemoveAt(index);
            if (t == null) return;
            t.Reset();
            if (_pool.Count < 64) _pool.Push(t);
        }

        // 通用状态过渡器注册。

        internal static void RegisterState(StateTransition state)
        {
            if (state == null) return;
            if (!_states.Contains(state)) _states.Add(state);
        }

        internal static void UnregisterState(StateTransition state)
        {
            if (state == null) return;
            _states.Remove(state);
        }

        /// <summary>为 Graphic 建一个状态过渡器，含颜色、透明度、缩放、位置四个通道。</summary>
        internal static StateTransition Attach(Graphic graphic)
        {
            if (graphic == null) return null;
            return new StateTransition(graphic, graphic.rectTransform, null);
        }

        /// <summary>为 RectTransform 建一个状态过渡器，含缩放与位置通道。</summary>
        internal static StateTransition Attach(RectTransform rect)
        {
            if (rect == null) return null;
            return new StateTransition(null, rect, null);
        }

        /// <summary>为 CanvasGroup 建一个状态过渡器，透明度作用于整组。</summary>
        internal static StateTransition Attach(CanvasGroup group)
        {
            if (group == null) return null;
            return new StateTransition(null, group.transform as RectTransform, group);
        }

        /// <summary>同时绑定 Graphic 与 CanvasGroup 的状态过渡器。</summary>
        internal static StateTransition Attach(Graphic graphic, CanvasGroup group)
        {
            if (graphic == null && group == null) return null;
            RectTransform rect = graphic != null ? graphic.rectTransform : (group != null ? group.transform as RectTransform : null);
            return new StateTransition(graphic, rect, group);
        }

        /// <summary>每帧推进所有补间与状态过渡，由 Runner 每帧调用一次。</summary>
        internal static void Tick()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            TickStates(dt);

            if (_active.Count == 0) return;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                if (i >= _active.Count) continue;
                Tween t = _active[i];
                if (t == null)
                {
                    _active.RemoveAt(i);
                    continue;
                }

                if (t.Delay > 0f)
                {
                    t.Delay -= dt;
                    if (t.Delay > 0f) continue;
                }

                if (!t.Started)
                {
                    t.Started = true;
                    t.Elapsed = 0f;
                }

                t.Elapsed += dt;
                float p = t.Duration > 0f ? Mathf.Clamp01(t.Elapsed / t.Duration) : 1f;
                float eased = t.Ease != null ? t.Ease(p) : p;

                try
                {
                    t.Step(eased);
                }
                catch (Exception e)
                {
                    // UI 被销毁或重建时回调可能打到失效对象，丢掉这条补间，不影响其它动画。
                    if (LethalMenuUIPlugin.L != null)
                    {
                        LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 动效回调异常，已丢弃该补间: " + e.Message);
                    }

                    RecycleAt(i);
                    continue;
                }

                if (p < 1f) continue;

                Action done = t.Done;
                int index = _active.IndexOf(t);
                if (index >= 0) RecycleAt(index);
                if (done == null) continue;
                try
                {
                    done();
                }
                catch (Exception e)
                {
                    if (LethalMenuUIPlugin.L != null)
                    {
                        LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 动效收尾回调异常: " + e.Message);
                    }
                }
            }
        }

        private static void TickStates(float dt)
        {
            if (_states.Count == 0) return;
            for (int i = _states.Count - 1; i >= 0; i--)
            {
                if (i >= _states.Count) continue;
                StateTransition s = _states[i];
                bool busy = false;
                if (s != null)
                {
                    busy = s.Step(dt);
                }

                if (!busy && i < _states.Count && ReferenceEquals(_states[i], s))
                {
                    _states.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>
    /// 通用状态过渡器，把一个控件的颜色、透明度、缩放、位置平滑推到目标值。
    /// 三条硬要求，一是可中断，任意通道在跑动中再次设目标，直接把当前值当成新起点重新计时，
    /// 不会先跳回起点再走，也不会把目标值堆成队列；二是从当前值续接，起点永远取此刻屏幕上
    /// 真实的值，所以 hover 到 press 再到 hover 连点时视觉连续不闪；三是零常驻成本，
    /// 只有通道在动时才登记到 UiMotion 的驱动列表，静止后自动摘除。
    /// </summary>
    internal sealed class StateTransition
    {
        private sealed class Channel<T>
        {
            internal T From;
            internal T To;
            internal T Value;
            internal float Elapsed;
            internal float Duration;
            internal UiMotion.EaseFunc Ease;
            internal bool Active;
            internal Func<T, T, float, T> Mix;
        }

        private static readonly Func<Color, Color, float, Color> ColorMix = MixColor;
        private static readonly Func<float, float, float, float> FloatMix = MixFloat;
        private static readonly Func<Vector2, Vector2, float, Vector2> Vec2Mix = MixVector2;
        private static readonly Func<Vector3, Vector3, float, Vector3> Vec3Mix = MixVector3;
        private static readonly Func<Color, Color, bool> ColorSame = SameColor;
        private static readonly Func<Vector2, Vector2, bool> Vec2Same = SameVector2;
        private static readonly Func<Vector3, Vector3, bool> Vec3Same = SameVector3;

        private static Color MixColor(Color a, Color b, float t) { return Color.Lerp(a, b, t); }

        private static float MixFloat(float a, float b, float t) { return a + (b - a) * t; }

        private static Vector2 MixVector2(Vector2 a, Vector2 b, float t) { return Vector2.LerpUnclamped(a, b, t); }

        private static Vector3 MixVector3(Vector3 a, Vector3 b, float t) { return Vector3.LerpUnclamped(a, b, t); }

        private static bool SameColor(Color a, Color b) { return a == b; }

        private static bool SameVector2(Vector2 a, Vector2 b) { return a == b; }

        private static bool SameVector3(Vector3 a, Vector3 b) { return a == b; }

        private readonly Graphic _graphic;
        private readonly RectTransform _rect;
        private readonly CanvasGroup _group;

        private readonly Channel<Color> _color;
        private readonly Channel<float> _alpha;
        private readonly Channel<Vector2> _scale;
        private readonly Channel<Vector3> _move;

        internal StateTransition(Graphic graphic, RectTransform rect, CanvasGroup group)
        {
            _graphic = graphic;
            _rect = rect != null ? rect : (graphic != null ? graphic.rectTransform : null);
            _group = group;

            _color = NewChannel(ColorMix);
            _alpha = NewChannel(FloatMix);
            _scale = NewChannel(Vec2Mix);
            _move = NewChannel(Vec3Mix);
        }

        private static Channel<T> NewChannel<T>(Func<T, T, float, T> mix)
        {
            return new Channel<T>
            {
                Mix = mix,
                Duration = UiMotion.HoverDuration,
                Ease = UiMotion.CurveOf(MotionCurve.Standard)
            };
        }

        /// <summary>是否仍有通道在跑。</summary>
        internal bool Busy
        {
            get { return _color.Active || _alpha.Active || _scale.Active || _move.Active; }
        }

        private static void Start<T>(Channel<T> ch, T from, T to, float duration, MotionCurve curve, Func<T, T, bool> same)
        {
            if (!ch.Active && same != null && same(from, to))
            {
                ch.From = to;
                ch.To = to;
                ch.Value = to;
                return;
            }

            ch.From = from;
            ch.To = to;
            ch.Value = from;
            ch.Elapsed = 0f;
            ch.Duration = Mathf.Max(0f, duration);
            ch.Ease = UiMotion.CurveOf(curve);
            ch.Active = true;
        }

        // 颜色通道。

        internal StateTransition SetColor(Color target)
        {
            return SetColor(target, UiMotion.HoverDuration, MotionCurve.Standard);
        }

        internal StateTransition SetColor(Color target, float duration, MotionCurve curve)
        {
            if (_graphic == null) return this;
            Color from = _color.Active ? _color.Value : _graphic.color;
            Start(_color, from, target, duration, curve, ColorSame);
            Touch();
            return this;
        }

        // 透明度通道，CanvasGroup 优先，其次走 Graphic 的 alpha。

        internal float CurrentAlpha
        {
            get
            {
                if (_alpha.Active) return _alpha.Value;
                if (_group != null) return _group.alpha;
                if (_graphic != null) return _graphic.color.a;
                return 1f;
            }
        }

        internal StateTransition SetAlpha(float target)
        {
            return SetAlpha(target, UiMotion.HoverDuration, MotionCurve.Standard);
        }

        internal StateTransition SetAlpha(float target, float duration, MotionCurve curve)
        {
            float from = CurrentAlpha;
            Start(_alpha, from, Mathf.Clamp01(target), duration, curve, SameFloat);
            Touch();
            return this;
        }

        private static bool SameFloat(float a, float b) { return Mathf.Abs(a - b) < 0.0005f; }

        // 缩放通道。

        internal StateTransition SetScale(float target)
        {
            return SetScale(target, UiMotion.PressDuration, MotionCurve.Standard);
        }

        internal StateTransition SetScale(float target, float duration, MotionCurve curve)
        {
            return SetScale(new Vector2(target, target), duration, curve);
        }

        internal StateTransition SetScale(Vector2 target)
        {
            return SetScale(target, UiMotion.PressDuration, MotionCurve.Standard);
        }

        internal StateTransition SetScale(Vector2 target, float duration, MotionCurve curve)
        {
            if (_rect == null) return this;
            Vector2 from = _scale.Active ? _scale.Value : new Vector2(_rect.localScale.x, _rect.localScale.y);
            Start(_scale, from, target, duration, curve, Vec2Same);
            Touch();
            return this;
        }

        // 位置通道，走 anchoredPosition3D。

        internal StateTransition SetPosition(Vector3 target)
        {
            return SetPosition(target, UiMotion.SlideDuration, MotionCurve.EmphasizedDecelerate);
        }

        internal StateTransition SetPosition(Vector3 target, float duration, MotionCurve curve)
        {
            if (_rect == null) return this;
            Vector3 from = _move.Active ? _move.Value : _rect.anchoredPosition3D;
            Start(_move, from, target, duration, curve, Vec3Same);
            Touch();
            return this;
        }

        internal StateTransition SetPosition(Vector2 target, float duration, MotionCurve curve)
        {
            return SetPosition(new Vector3(target.x, target.y, 0f), duration, curve);
        }

        /// <summary>把所有通道立刻推到目标值并停表，用于关闭动效或切换主题时的收口。</summary>
        internal void Finish()
        {
            if (_color.Active)
            {
                ApplyColor(_color.To);
                _color.Active = false;
            }

            if (_alpha.Active)
            {
                ApplyAlpha(_alpha.To);
                _alpha.Active = false;
            }

            if (_scale.Active)
            {
                ApplyScale(_scale.To);
                _scale.Active = false;
            }

            if (_move.Active)
            {
                ApplyMove(_move.To);
                _move.Active = false;
            }

            UiMotion.UnregisterState(this);
        }

        private void Touch()
        {
            if (Busy) UiMotion.RegisterState(this);
        }

        /// <summary>推进一帧，返回是否还有通道在跑。</summary>
        internal bool Step(float dt)
        {
            if (!Busy) return false;

            if (_graphic == null && _group == null && _rect == null)
            {
                _color.Active = false;
                _alpha.Active = false;
                _scale.Active = false;
                _move.Active = false;
                return false;
            }

            try
            {
                if (_color.Active && Advance(_color, dt))
                {
                    ApplyColor(_color.Value);
                }

                if (_alpha.Active && Advance(_alpha, dt))
                {
                    ApplyAlpha(_alpha.Value);
                }

                if (_scale.Active && Advance(_scale, dt))
                {
                    ApplyScale(_scale.Value);
                }

                if (_move.Active && Advance(_move, dt))
                {
                    ApplyMove(_move.Value);
                }
            }
            catch (Exception e)
            {
                _color.Active = false;
                _alpha.Active = false;
                _scale.Active = false;
                _move.Active = false;
                if (LethalMenuUIPlugin.L != null)
                {
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 状态过渡异常，已收口: " + e.Message);
                }

                return false;
            }

            return Busy;
        }

        private static bool Advance<T>(Channel<T> ch, float dt)
        {
            if (!ch.Active) return false;
            ch.Elapsed += dt;
            float p = ch.Duration > 0f ? Mathf.Clamp01(ch.Elapsed / ch.Duration) : 1f;
            float eased = ch.Ease != null ? ch.Ease(p) : p;
            ch.Value = ch.Mix(ch.From, ch.To, eased);
            if (p >= 1f)
            {
                ch.Value = ch.To;
                ch.Active = false;
            }

            return true;
        }

        private void ApplyColor(Color c)
        {
            if (_graphic == null) return;
            _graphic.color = c;
        }

        private void ApplyAlpha(float a)
        {
            if (_group != null)
            {
                _group.alpha = a;
                return;
            }

            if (_graphic == null) return;
            Color c = _graphic.color;
            c.a = a;
            _graphic.color = c;
        }

        private void ApplyScale(Vector2 s)
        {
            if (_rect == null) return;
            _rect.localScale = new Vector3(s.x, s.y, 1f);
        }

        private void ApplyMove(Vector3 p)
        {
            if (_rect == null) return;
            _rect.anchoredPosition3D = p;
        }
    }
}
