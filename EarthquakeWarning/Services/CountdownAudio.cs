using System.Diagnostics;

namespace EarthquakeWarning.Services;

/// <summary>
/// 播放内置的预渲染倒计时数字音频。
/// 预渲染后不再依赖 Windows SAPI，三个平台使用同一套声音，且不受 TTS 网络/队列延迟影响。
/// </summary>
internal static class CountdownAudio
{
    private const string ResourcePrefix = "EarthquakeWarning.Assets.countdown.";
    private const int MinNumber = 1;
    private const int MaxNumber = 10;

    private static readonly object SyncRoot = new();
    private static CancellationTokenSource? _playbackCts;

    /// <summary>
    /// 播放指定数字的倒计时音频。返回 false 表示没有可用的音频服务或资源，
    /// 调用方应降级到 ClassIsland 的语音服务。
    /// </summary>
    public static bool TryPlay(int number)
    {
        if (number is < MinNumber or > MaxNumber || !HostAudio.IsAvailable)
        {
            return false;
        }

        var resourceName = $"{ResourcePrefix}{number}.wav";
        var stream = typeof(CountdownAudio).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            Debug.WriteLine($"[地震预警] 缺少倒计时音频 {resourceName}");
            return false;
        }

        lock (SyncRoot)
        {
            var cts = new CancellationTokenSource();
            var previous = _playbackCts;
            _playbackCts = cts;

            if (previous is not null)
            {
                try
                {
                    previous.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // 已被释放，忽略
                }

                previous.Dispose();
            }

            _ = HostAudio.PlayAsync(stream, 1.0f, cts.Token);
            return true;
        }
    }

    /// <summary>
    /// 停止当前正在播放的数字。可重复调用。
    /// </summary>
    public static void Stop()
    {
        CancellationTokenSource? cts;
        lock (SyncRoot)
        {
            cts = _playbackCts;
            _playbackCts = null;
        }

        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 已被释放，忽略
        }
        finally
        {
            cts.Dispose();
        }
    }
}
