using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Steamworks;
using UnityEngine;

namespace LethalMenuUI
{
    /// <summary>
    /// 船员卡片头像：从 Steam 取玩家头像，只在内存里缓存，不落盘、不写配置文件。
    ///
    /// 取数节奏按需求固定为「每人两次」：
    ///   1. 第一次看到这个玩家（进对局 / 有人中途加入）时取一次；
    ///   2. 从这台机器第一次取到他开始算满 3 分钟后再取一次（头像可能刚换过）；
    ///   3. 之后永不再取，直接吃内存缓存。
    ///
    /// 缓存随进程走：玩家退出游戏，进程一结束缓存与贴图一起消失；卸载时也会主动清掉贴图，
    /// 保证不占用显存、不留任何资源文件。
    /// </summary>
    internal static class SteamAvatar
    {
        /// <summary>第二次取头像的间隔（秒）。</summary>
        private const float SecondPassDelay = 180f;

        private sealed class Entry
        {
            public ulong SteamId;
            public Sprite Sprite;
            public bool FirstAsked;
            public bool SecondAsked;
            public bool InFlight;
            public float FirstAt = -1f;
        }

        private struct Loaded
        {
            public ulong SteamId;
            public byte[] Data;
            public int Width;
            public int Height;
            public bool Failed;
            public string Error;
        }

        private static readonly Dictionary<ulong, Entry> _map = new Dictionary<ulong, Entry>();
        private static readonly HashSet<string> _logged = new HashSet<string>();
        private static readonly Queue<Loaded> _done = new Queue<Loaded>();
        private static readonly object _lock = new object();

        private static MethodInfo _getAvatar;
        private static bool _apiProbed;
        private static bool _apiWarned;
        private static bool _destroyWarned;

        /// <summary>拿已经拿到的头像；没有就返回 null，调用方回退到原版头像。</summary>
        internal static Sprite Get(ulong steamId)
        {
            Entry e;
            return _map.TryGetValue(steamId, out e) && e != null ? e.Sprite : null;
        }

        /// <summary>登记一个玩家：第一次见到就发起第一轮请求，之后交给 Tick 判断第二轮。</summary>
        internal static void Want(ulong steamId)
        {
            if (steamId == 0UL)
            {
                return;
            }

            Entry e;
            if (!_map.TryGetValue(steamId, out e) || e == null)
            {
                e = new Entry();
                e.SteamId = steamId;
                _map[steamId] = e;
            }

            if (e.FirstAsked)
            {
                return;
            }

            e.FirstAsked = true;
            e.FirstAt = Time.unscaledTime;
            Log("want:" + steamId, "id=" + steamId + " 开始取头像");
            Ask(e);
        }

        /// <summary>由 PlayerCardUi 的节拍驱动（主线程）：收结果 + 到点补第二轮。</summary>
        internal static void Tick()
        {
            Drain();

            float now = Time.unscaledTime;
            foreach (var e in _map.Values)
            {
                if (e == null || e.SecondAsked || e.FirstAt < 0f)
                {
                    continue;
                }

                if (now - e.FirstAt < SecondPassDelay)
                {
                    continue;
                }

                e.SecondAsked = true;
                Ask(e);
            }
        }

        /// <summary>退出 / 卸载时清干净：贴图和 Sprite 都是运行时对象，这里主动销毁。</summary>
        internal static void Shutdown()
        {
            lock (_lock)
            {
                _done.Clear();
            }

            foreach (var e in _map.Values)
            {
                if (e != null && e.Sprite != null)
                {
                    DestroySprite(e.Sprite);
                }
            }

            _map.Clear();
        }

        private static void Ask(Entry e)
        {
            if (e == null || e.InFlight || e.SteamId == 0UL)
            {
                return;
            }

            var method = GetAvatarMethod();
            if (method == null)
            {
                Log("nomethod", "找不到 Facepunch 取头像方法，全部回退原版头像。");
                return;
            }

            e.InFlight = true;

            try
            {
                SteamId sid = e.SteamId;
                object raw = method.Invoke(null, new object[] { sid });
                var task = raw as Task;
                if (task == null)
                {
                    e.InFlight = false;
                    Log("notask:" + e.SteamId, "id=" + e.SteamId
                        + " GetMediumAvatarAsync 没返回 Task，实际 " + (raw == null ? "null" : raw.GetType().FullName));
                    return;
                }

                ulong id = e.SteamId;
                task.ContinueWith(delegate (Task t) { Finish(id, t); });
            }
            catch (Exception ex)
            {
                e.InFlight = false;
                Log("askex:" + e.SteamId, "id=" + e.SteamId + " 调用头像 API 异常: "
                    + ex.GetType().Name + " " + ex.Message);
            }
        }

        /// <summary>后台线程回调：只处理数据，贴图留给主线程建。</summary>
        private static void Finish(ulong steamId, Task task)
        {
            var loaded = new Loaded();
            loaded.SteamId = steamId;
            loaded.Failed = true;

            try
            {
                if (task == null)
                {
                    loaded.Error = "task=null";
                    lock (_lock) { _done.Enqueue(loaded); }
                    return;
                }

                if (task.IsCanceled)
                {
                    loaded.Error = "canceled";
                    lock (_lock) { _done.Enqueue(loaded); }
                    return;
                }

                if (task.IsFaulted)
                {
                    Exception inner = task.Exception != null ? task.Exception.GetBaseException() : null;
                    loaded.Error = "faulted " + (inner != null ? inner.GetType().Name + " " + inner.Message : "?");
                    lock (_lock) { _done.Enqueue(loaded); }
                    return;
                }

                var resultProp = task.GetType().GetProperty("Result");
                if (resultProp == null)
                {
                    loaded.Error = "no Result property on " + task.GetType().Name;
                    lock (_lock) { _done.Enqueue(loaded); }
                    return;
                }

                object image = resultProp.GetValue(task, null);
                if (image == null)
                {
                    loaded.Error = "Result=null(Steam 没给头像)";
                    lock (_lock) { _done.Enqueue(loaded); }
                    return;
                }

                var type = image.GetType();
                var fw = type.GetField("Width");
                var fh = type.GetField("Height");
                var fd = type.GetField("Data");
                if (fw == null || fh == null || fd == null)
                {
                    loaded.Error = "字段不匹配 " + type.FullName
                        + " w=" + (fw != null) + " h=" + (fh != null) + " d=" + (fd != null);
                    lock (_lock) { _done.Enqueue(loaded); }
                    return;
                }

                object w = fw.GetValue(image);
                object h = fh.GetValue(image);
                var data = fd.GetValue(image) as byte[];

                int width = Convert.ToInt32(w);
                int height = Convert.ToInt32(h);
                if (data == null || width <= 0 || height <= 0 || data.Length < width * height * 4)
                {
                    loaded.Error = "像素无效 " + width + "x" + height
                        + " data=" + (data != null ? data.Length.ToString() : "null");
                    lock (_lock) { _done.Enqueue(loaded); }
                    return;
                }

                // Image.Data 就是 RGBA、行序自上而下；Unity 纹理行序自下而上。
                // 只翻行、不动通道；之前误当 BGRA 去换 R/B，结果红蓝颠倒，头像色系发蓝发紫。
                loaded.Data = ToUnityRGBA(data, width, height);
                loaded.Width = width;
                loaded.Height = height;
                loaded.Failed = false;
            }
            catch (Exception ex)
            {
                loaded.Failed = true;
                loaded.Error = "解析异常 " + ex.GetType().Name + " " + ex.Message;
            }

            lock (_lock)
            {
                _done.Enqueue(loaded);
            }
        }

        /// <summary>主线程：把拿到的原始像素做成 Sprite。</summary>
        private static void Drain()
        {
            for (;;)
            {
                Loaded item;
                lock (_lock)
                {
                    if (_done.Count == 0)
                    {
                        return;
                    }

                    item = _done.Dequeue();
                }

                Entry e;
                if (!_map.TryGetValue(item.SteamId, out e) || e == null)
                {
                    continue;
                }

                e.InFlight = false;

                if (item.Failed)
                {
                    Log("fail:" + item.SteamId, "id=" + item.SteamId + " 取头像失败: " + item.Error);
                    continue;
                }

                try
                {
                    var tex = new Texture2D(item.Width, item.Height, TextureFormat.RGBA32, false);
                    tex.name = "LethalMenuUISteamAvatar";
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Bilinear;
                    tex.LoadRawTextureData(item.Data);
                    tex.Apply();

                    var sprite = Sprite.Create(
                        tex,
                        new Rect(0f, 0f, item.Width, item.Height),
                        new Vector2(0.5f, 0.5f),
                        100f,
                        0,
                        SpriteMeshType.FullRect);
                    sprite.name = "LethalMenuUISteamAvatar";

                    if (e.Sprite != null)
                    {
                        DestroySprite(e.Sprite);
                    }

                    e.Sprite = sprite;
                    Log("ok:" + item.SteamId, "id=" + item.SteamId + " 已就绪 "
                        + item.Width + "x" + item.Height);
                }
                catch (Exception ex)
                {
                    Log("tex:" + item.SteamId, "id=" + item.SteamId + " 贴图创建失败: "
                        + ex.GetType().Name + " " + ex.Message);
                }
            }
        }

        /// <summary>
        /// Steamworks.Data.Image.Data 本身就是 RGBA 顺序（GetPixel 里 r=Data[i], g=i+1,
        /// b=i+2, a=i+3），所以通道一个都不能换，换了就是红蓝颠倒、色系跑偏；
        /// 唯一要处理的是行序：Data 第一行是图像顶部，Unity Texture2D 从下往上存，
        /// 因此只做上下翻行。图像左右不变，不会镜像。
        /// </summary>
        private static byte[] ToUnityRGBA(byte[] src, int width, int height)
        {
            if (src == null)
            {
                return null;
            }

            int stride = width * 4;
            if (stride <= 0 || src.Length < stride * height)
            {
                return src;
            }

            var dst = new byte[stride * height];
            for (int y = 0; y < height; y++)
            {
                Buffer.BlockCopy(src, y * stride, dst, (height - 1 - y) * stride, stride);
            }

            return dst;
        }

        private static void DestroySprite(Sprite sprite)
        {
            if (sprite == null)
            {
                return;
            }

            try
            {
                var tex = sprite.texture;
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(sprite);
                    if (tex != null)
                    {
                        UnityEngine.Object.Destroy(tex);
                    }
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(sprite);
                    if (tex != null)
                    {
                        UnityEngine.Object.DestroyImmediate(tex);
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_destroyWarned)
                {
                    _destroyWarned = true;
                    LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] 销毁头像资源失败: " + ex.GetType().Name);
                }
            }
        }

        /// <summary>缓存 Facepunch 的取头像方法；版本差异（返回 Task&lt;Image&gt; 或 Task&lt;Image?&gt;）都能吃。</summary>
        private static MethodInfo GetAvatarMethod()
        {
            if (_apiProbed)
            {
                return _getAvatar;
            }

            _apiProbed = true;

            try
            {
                var friends = typeof(SteamFriends);

                // 与游戏内死亡观战一致：观战 UI 用的是 GetLargeAvatarAsync（184x184），
                // 这里优先取大图，取不到再退回中图，避免小图上采样发糊。
                string[] names = { "GetLargeAvatarAsync", "GetMediumAvatarAsync" };
                for (int i = 0; i < names.Length && _getAvatar == null; i++)
                {
                    _getAvatar = friends.GetMethod(
                        names[i],
                        BindingFlags.Public | BindingFlags.Static,
                        null,
                        new[] { typeof(SteamId) },
                        null);
                }

                if (_getAvatar == null)
                {
                    Warn("Facepunch.Steamworks 里没找到 GetLargeAvatarAsync(SteamId)。");
                }
            }
            catch (Exception ex)
            {
                Warn("Steam 头像 API 探测失败: " + ex.GetType().Name + " " + ex.Message);
            }

            return _getAvatar;
        }

        private static void Log(string key, string message)
        {
            if (key != null && !_logged.Add(key))
            {
                return;
            }

            try
            {
                LethalMenuUIPlugin.L.LogInfo("[LethalMenuUI] 头像: " + message);
            }
            catch
            {
            }
        }

        private static void Warn(string message)
        {
            if (_apiWarned)
            {
                return;
            }

            _apiWarned = true;
            LethalMenuUIPlugin.L.LogWarning("[LethalMenuUI] Steam 头像不可用: " + message);
        }
    }
}
