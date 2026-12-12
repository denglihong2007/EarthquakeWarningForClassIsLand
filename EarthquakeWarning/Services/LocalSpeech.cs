using System.Diagnostics;
using System.Speech.Synthesis;

namespace EarthquakeWarning.Services;

/// <summary>
/// 使用 Windows 本地语音合成（SAPI）播报数字。
/// 不依赖 ClassIsland 中可能配置的在线语音服务，避免网络延迟导致倒计时不同步。
/// </summary>
internal static class LocalSpeech
{
    /// <summary>
    /// 瞬时失败后的冷却时间。语音引擎未就绪等属于可恢复故障，
    /// 不应让本地语音永久失效（否则倒计时会一直无声）。
    /// </summary>
    private static readonly TimeSpan RetryCooldown = TimeSpan.FromSeconds(5);

    private static readonly object SyncRoot = new();
    private static SpeechSynthesizer? _synthesizer;
    private static DateTime _retryAfter = DateTime.MinValue;

    /// <summary>
    /// 立即播报一段文本。返回 false 表示本地语音不可用，调用方应自行降级。
    /// </summary>
    public static bool TrySpeak(string text)
    {
        lock (SyncRoot)
        {
            if (DateTime.UtcNow < _retryAfter)
            {
                return false;
            }

            try
            {
                if (_synthesizer is null)
                {
                    var synthesizer = new SpeechSynthesizer();
                    // 先挂到字段：后续配置失败时 catch 才能释放这个实例。
                    _synthesizer = synthesizer;

                    var chineseVoice = synthesizer.GetInstalledVoices()
                        .FirstOrDefault(v => v.Enabled
                            && v.VoiceInfo.Culture.TwoLetterISOLanguageName == "zh");
                    if (chineseVoice is not null)
                    {
                        synthesizer.SelectVoice(chineseVoice.VoiceInfo.Name);
                    }

                    // 稍微加快语速，保证一个数字能在一秒内念完。
                    synthesizer.Rate = 1;

                    // 只在创建时订阅一次；每次播报都 += 会让委托无限累积。
                    synthesizer.SpeakCompleted += OnSpeakCompleted;
                }

                // 丢弃尚未播完的上一个数字，避免语音排队导致越播越晚。
                _synthesizer.SpeakAsyncCancelAll();

                _synthesizer.SpeakAsync(text);
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"本地语音播报失败: {ex}");
                if (_synthesizer is not null)
                {
                    _synthesizer.SpeakCompleted -= OnSpeakCompleted;
                    _synthesizer.Dispose();
                    _synthesizer = null;
                }

                _retryAfter = DateTime.UtcNow + RetryCooldown;
                return false;
            }
        }
    }

    /// <summary>
    /// 观察语音播报的异步失败。未观察的话异常会被静默吞掉，
    /// 调用方已经收到 true，不会再降级到 ClassIsland 语音服务。
    /// </summary>
    private static void OnSpeakCompleted(object? sender, SpeakCompletedEventArgs e)
    {
        // 被下一次播报打断导致的取消不算错误
        if (e.Cancelled || e.Error is null)
        {
            return;
        }

        Debug.WriteLine($"[地震预警] 本地语音播报失败: {e.Error.GetBaseException().Message}");
    }
}
