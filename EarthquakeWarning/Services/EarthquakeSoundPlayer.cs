using System.Diagnostics;
using NAudio.Wave;

namespace EarthquakeWarning.Services;

/// <summary>
/// 预警提示音播放器：每个地震事件只播放一次插件内置的警报音。
/// 重复调用 <see cref="Start"/> 时如果上一次仍在播放则忽略。
/// </summary>
internal static class EarthquakeSoundPlayer
{
    private const string ResourceName = "EarthquakeWarning.Assets.ews.mp3";

    /// <summary>
    /// 瞬时失败后的冷却时间。音频设备被其它程序独占、默认输出设备切换等
    /// 属于可恢复故障，不应让提示音永久失效。
    /// </summary>
    private static readonly TimeSpan RetryCooldown = TimeSpan.FromSeconds(5);

    private static readonly object SyncRoot = new();
    private static WaveOutEvent? _output;
    private static WaveStream? _reader;
    private static bool _resourceMissing;
    private static DateTime _retryAfter = DateTime.MinValue;

    static EarthquakeSoundPlayer()
    {
        // 进程退出时如果仍在播放，尽量停止并释放音频设备。
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Stop();
    }

    /// <summary>
    /// 开始播放提示音。如果上一次还在播放则忽略；播放结束后可再次开始。
    /// </summary>
    /// <returns>返回 true 表示确实开始了播放；返回 false 表示本次未播放，
    /// 调用方不应把事件标记为「已播放」，否则该事件将永远失去播放机会。</returns>
    public static bool Start()
    {
        lock (SyncRoot)
        {
            // 资源确实不存在时永久禁用；瞬时故障只冷却一段时间后允许重试
            if (_resourceMissing)
            {
                return false;
            }

            if (DateTime.UtcNow < _retryAfter)
            {
                return false;
            }

            if (_output is not null)
            {
                if (_output.PlaybackState != PlaybackState.Stopped)
                {
                    // 正在播放，忽略重复请求
                    return false;
                }

                // 上一次已经播完，先释放旧设备再重新开始
                DisposeResources();
            }

            Stream? stream = null;
            StreamMediaFoundationReader? reader = null;
            WaveOutEvent? output = null;
            try
            {
                stream = typeof(EarthquakeSoundPlayer).Assembly
                    .GetManifestResourceStream(ResourceName);
                if (stream is null)
                {
                    // 资源不存在属于不可恢复错误，永久禁用
                    _resourceMissing = true;
                    Debug.WriteLine($"[地震预警] 缺少内置提示音资源 {ResourceName}，提示音已禁用");
                    return false;
                }

                // 嵌入资源是可寻址流，Media Foundation 可以直接解码其中的 MP3。
                reader = new StreamMediaFoundationReader(stream);
                output = new WaveOutEvent();
                output.PlaybackStopped += OnPlaybackStopped;
                output.Init(reader);
                output.Play();

                _reader = reader;
                _output = output;
                Debug.WriteLine("[地震预警] 提示音开始播放");
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[地震预警] 提示音播放失败: {ex}");

                // 局部变量尚未赋给静态字段，这里必须单独释放，否则音频设备句柄与内存流会泄漏
                output?.Dispose();
                reader?.Dispose();
                stream?.Dispose();

                DisposeResources();
                _retryAfter = DateTime.UtcNow + RetryCooldown;
                return false;
            }
        }
    }

    /// <summary>
    /// 停止播放并释放音频设备。可重复调用。
    /// </summary>
    public static void Stop()
    {
        lock (SyncRoot)
        {
            if (_output is null)
            {
                return;
            }

            try
            {
                _output.Stop();
                Debug.WriteLine("[地震预警] 提示音停止");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[地震预警] 停止提示音失败: {ex.Message}");
            }
            finally
            {
                DisposeResources();
            }
        }
    }

    private static void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (sender is not WaveOutEvent output)
        {
            return;
        }

        // 该回调运行在音频线程上，而 Stop() 可能正持有 SyncRoot 等待音频线程，
        // 因此不能在回调里直接加锁，改为在线程池里异步清理。
        ThreadPool.QueueUserWorkItem(_ => ReleaseIfCurrent(output));
    }

    private static void ReleaseIfCurrent(WaveOutEvent output)
    {
        lock (SyncRoot)
        {
            if (!ReferenceEquals(_output, output))
            {
                return;
            }

            DisposeResources();
            Debug.WriteLine("[地震预警] 提示音播放结束");
        }
    }

    private static void DisposeResources()
    {
        if (_output is not null)
        {
            _output.PlaybackStopped -= OnPlaybackStopped;
        }

        _output?.Dispose();
        _reader?.Dispose();
        _output = null;
        _reader = null;
    }
}
