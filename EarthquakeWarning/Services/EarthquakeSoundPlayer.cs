using System.Diagnostics;
using NAudio.Wave;

namespace EarthquakeWarning.Services;

/// <summary>
/// 预警提示音播放器：循环播放插件内置的警报音。
/// 重复调用 <see cref="Start"/> 不会叠加播放，停止后可在下一次预警重新开始。
/// </summary>
internal static class EarthquakeSoundPlayer
{
    private const string ResourceName = "EarthquakeWarning.Assets.ews.mp3";

    private static readonly object SyncRoot = new();
    private static WaveOutEvent? _output;
    private static LoopStream? _loopStream;
    private static bool _unavailable;

    static EarthquakeSoundPlayer()
    {
        // 进程退出时如果仍在播放，尽量停止并释放音频设备。
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Stop();
    }

    /// <summary>
    /// 开始循环播放提示音。已经在播放时直接返回。
    /// </summary>
    public static void Start()
    {
        lock (SyncRoot)
        {
            if (_unavailable || _output is not null)
            {
                return;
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
                var loop = new LoopStream(reader);
                var output = new WaveOutEvent();
                output.Init(loop);
                output.Play();

                _loopStream = loop;
                _output = output;
                Debug.WriteLine("[地震预警] 提示音开始播放");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[地震预警] 提示音播放失败: {ex}");
                _unavailable = true;
                DisposeResources();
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

    private static void DisposeResources()
    {
        _output?.Dispose();
        _loopStream?.Dispose();
        _output = null;
        _loopStream = null;
    }

    /// <summary>
    /// 循环包装流：播放到末尾时回到开头，供预警期间持续播放。
    /// </summary>
    private sealed class LoopStream : WaveStream
    {
        private readonly WaveStream _source;

        public LoopStream(WaveStream source)
        {
            _source = source;
        }

        public override WaveFormat WaveFormat => _source.WaveFormat;

        public override long Length => _source.Length;

        public override long Position
        {
            get => _source.Position;
            set => _source.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = _source.Read(buffer, offset, count);
            if (read == 0)
            {
                // 到达音频末尾，回到开头继续循环。
                _source.Position = 0;
                read = _source.Read(buffer, offset, count);
            }

            return read;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _source.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
