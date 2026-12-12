using System.Diagnostics;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared;

namespace EarthquakeWarning.Services;

/// <summary>
/// 通过 ClassIsland 的音频服务播放音频。宿主使用 SoundFlow + MiniAudio，
/// 在 Windows、macOS 和 Linux 上都可用，插件不再自带 Windows 专有的音频库。
/// </summary>
internal static class HostAudio
{
    public static bool IsAvailable => IAppHost.TryGetService<IAudioService>() is not null;

    /// <summary>
    /// 播放一段音频并等待播放结束。流会在播放结束后释放。
    /// 宿主没有音频服务或播放失败时静默降级。
    /// </summary>
    public static Task PlayAsync(Stream stream, float volume, CancellationToken cancellationToken)
    {
        var service = IAppHost.TryGetService<IAudioService>();
        if (service is null)
        {
            stream.Dispose();
            return Task.CompletedTask;
        }

        return PlayCoreAsync(service, stream, volume, cancellationToken);
    }

    private static async Task PlayCoreAsync(
        IAudioService service,
        Stream stream,
        float volume,
        CancellationToken cancellationToken)
    {
        try
        {
            await service.PlayAudioAsync(stream, volume, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // 被下一次播放或插件停用取消，属于正常流程。
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[地震预警] 音频播放失败: {ex.Message}");
        }
        finally
        {
            stream.Dispose();
        }
    }
}
