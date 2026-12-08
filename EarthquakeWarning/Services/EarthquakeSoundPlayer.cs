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

    private static readonly object SyncRoot = new();
    private static WaveOutEvent? _output;
    private static WaveStream? _reader;
    private static bool _unavailable;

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
            if (_unavailable)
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

            try
            {
                var stream = typeof(EarthquakeSoundPlayer).Assembly
                    .GetManifestResourceStream(ResourceName);
                if (stream is null)
                {
                    throw new InvalidOperationException($"找不到内置提示音资源 {ResourceName}。");
                }

                // 嵌入资源是可寻址流，Media Foundation 可以直接解码其中的 MP3。
                var reader = new StreamMediaFoundationReader(stream);
                var output = new WaveOutEvent();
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
                _unavailable = true;
                DisposeResources();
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
