using System.Diagnostics;
using System.Text;

namespace EarthquakeWarning.Services;

/// <summary>
/// 播放内置的连续倒计时音频（10 到 1，每秒一个数字）。
/// 预渲染后不再依赖 Windows SAPI，三个平台使用同一套声音，节奏也不受 TTS 队列影响。
/// </summary>
internal static class CountdownAudio
{
    private const string ResourceName = "EarthquakeWarning.Assets.countdown.countdown.wav";

    private static readonly object SyncRoot = new();
    private static readonly Lazy<ClipData?> Clip = new(LoadClip);
    private static CancellationTokenSource? _playbackCts;

    /// <summary>
    /// 从倒计时开始后 <paramref name="elapsedSeconds"/> 秒处播放。
    /// 首次预警可能已经不足 10 秒，此时从当前数字开始，保持与到达时间对齐。
    /// </summary>
    public static async Task PlayAsync(double elapsedSeconds, CancellationToken cancellationToken)
    {
        var clip = Clip.Value;
        if (clip is null || !HostAudio.IsAvailable)
        {
            return;
        }

        var stream = OpenAt(clip, elapsedSeconds);
        if (stream is null)
        {
            return;
        }

        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationTokenSource? previous;
        lock (SyncRoot)
        {
            previous = _playbackCts;
            _playbackCts = linked;
        }

        try
        {
            previous?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 上一次播放已结束，忽略。
        }

        try
        {
            await HostAudio.PlayAsync(stream, 1.0f, linked.Token);
        }
        finally
        {
            lock (SyncRoot)
            {
                if (ReferenceEquals(_playbackCts, linked))
                {
                    _playbackCts = null;
                }
            }

            linked.Dispose();
        }
    }

    /// <summary>
    /// 停止当前倒计时音频。可重复调用。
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
            // 已被释放，忽略。
        }
    }

    /// <summary>
    /// 截掉开头若干秒，返回从指定位置开始的 WAV 流。
    /// </summary>
    private static Stream? OpenAt(ClipData clip, double elapsedSeconds)
    {
        var skip = (int)Math.Clamp(elapsedSeconds * clip.BytesPerSecond, 0, clip.DataLength);
        skip -= skip % clip.BlockAlign;
        var dataLength = clip.DataLength - skip;
        if (dataLength <= 0)
        {
            return null;
        }

        var buffer = new byte[clip.DataOffset + dataLength];
        Buffer.BlockCopy(clip.Bytes, 0, buffer, 0, clip.DataOffset);
        Buffer.BlockCopy(clip.Bytes, clip.DataOffset + skip, buffer, clip.DataOffset, dataLength);

        // 修正 RIFF 与 data 块长度，使截取后的流仍是合法 WAV。
        BitConverter.TryWriteBytes(buffer.AsSpan(4), clip.DataOffset + dataLength - 8);
        BitConverter.TryWriteBytes(buffer.AsSpan(clip.DataOffset - 4), dataLength);
        return new MemoryStream(buffer, writable: false);
    }

    private static ClipData? LoadClip()
    {
        using var resource = typeof(CountdownAudio).Assembly.GetManifestResourceStream(ResourceName);
        if (resource is null)
        {
            Debug.WriteLine($"[地震预警] 缺少倒计时音频 {ResourceName}");
            return null;
        }

        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        var bytes = buffer.ToArray();

        if (bytes.Length < 44
            || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF"
            || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
        {
            Debug.WriteLine("[地震预警] 倒计时音频格式无效");
            return null;
        }

        var position = 12;
        int? dataOffset = null;
        int? dataLength = null;
        int? bytesPerSecond = null;
        var blockAlign = 0;
        while (position + 8 <= bytes.Length)
        {
            var id = Encoding.ASCII.GetString(bytes, position, 4);
            var size = BitConverter.ToInt32(bytes, position + 4);
            if (size < 0 || position + 8 + size > bytes.Length)
            {
                break;
            }

            if (id == "fmt " && size >= 16)
            {
                blockAlign = BitConverter.ToInt16(bytes, position + 20);
                bytesPerSecond = BitConverter.ToInt32(bytes, position + 16);
            }
            else if (id == "data")
            {
                dataOffset = position + 8;
                dataLength = size;
            }

            position += 8 + size + (size & 1);
        }

        if (dataOffset is null || dataLength is null || bytesPerSecond is null or <= 0 || blockAlign <= 0)
        {
            Debug.WriteLine("[地震预警] 倒计时音频缺少 fmt/data 块");
            return null;
        }

        return new ClipData(bytes, dataOffset.Value, dataLength.Value, bytesPerSecond.Value, blockAlign);
    }

    private sealed record ClipData(byte[] Bytes, int DataOffset, int DataLength, int BytesPerSecond, int BlockAlign);
}
