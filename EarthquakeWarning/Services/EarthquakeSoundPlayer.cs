using System.Diagnostics;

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
    private static CancellationTokenSource? _playbackCts;
    private static Task? _playbackTask;
    private static bool _resourceMissing;
    private static DateTime _retryAfter = DateTime.MinValue;

    static EarthquakeSoundPlayer()
    {
        // 进程退出时如果仍在播放，尽量停止播放。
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

            if (_playbackTask is { IsCompleted: false })
            {
                // 正在播放，忽略重复请求
                return false;
            }

            if (!HostAudio.IsAvailable)
            {
                // 宿主没有音频服务时不要每 500ms 重试一次
                _retryAfter = DateTime.UtcNow + RetryCooldown;
                return false;
            }

            var stream = typeof(EarthquakeSoundPlayer).Assembly
                .GetManifestResourceStream(ResourceName);
            if (stream is null)
            {
                // 资源不存在属于不可恢复错误，永久禁用
                _resourceMissing = true;
                Debug.WriteLine($"[地震预警] 缺少内置提示音资源 {ResourceName}，提示音已禁用");
                return false;
            }

            var cts = new CancellationTokenSource();
            var previous = _playbackCts;
            _playbackCts = cts;
            previous?.Dispose();

            _playbackTask = PlayWithBoostAsync(stream, cts.Token);
            Debug.WriteLine("[地震预警] 提示音开始播放");
            return true;
        }
    }

    private static async Task PlayWithBoostAsync(Stream stream, CancellationToken cancellationToken)
    {
        // 提示音同样需要让用户听清：Windows 下临时把系统音量拉到最大，播放结束或停止后恢复。
        using var boost = SystemVolumeBoost.Acquire();
        await HostAudio.PlayAsync(stream, 1.0f, cancellationToken);
    }

    /// <summary>
    /// 停止播放提示音。可重复调用。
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
            Debug.WriteLine("[地震预警] 提示音停止");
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
