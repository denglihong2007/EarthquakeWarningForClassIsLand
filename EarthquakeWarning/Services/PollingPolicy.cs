namespace EarthquakeWarning.Services;

/// <summary>
/// 后台数据获取的轮询间隔策略。
/// <para>
/// 抽成纯函数是为了把"什么时候快、什么时候慢"的判定与宿主、UI、线程都解耦，
/// 便于单独验证时序行为，避免把策略散落在监测循环里。
/// </para>
/// </summary>
public static class PollingPolicy
{
    /// <summary>
    /// 地震进行中时的轮询间隔（毫秒）。此时数据源还在持续更新震级和烈度，必须尽快跟上。
    /// </summary>
    public const int ActiveIntervalMs = 1000;

    /// <summary>
    /// 空闲时轮询间隔的默认值（秒）。
    /// </summary>
    public const double DefaultIdleIntervalSeconds = 5;

    /// <summary>
    /// 空闲时轮询间隔允许的最小值（秒）。
    /// </summary>
    public const double MinIdleIntervalSeconds = 1;

    /// <summary>
    /// 空闲时轮询间隔允许的最大值（秒）。
    /// </summary>
    public const double MaxIdleIntervalSeconds = 300;

    /// <summary>
    /// 计算下一次轮询的间隔（毫秒）。
    /// </summary>
    /// <param name="isEventActive">当前是否有地震进行中。</param>
    /// <param name="idleIntervalSeconds">用户设置的空闲间隔（秒），非法值回落到默认值。</param>
    public static int GetPollDelayMs(bool isEventActive, double idleIntervalSeconds)
    {
        if (isEventActive)
        {
            return ActiveIntervalMs;
        }

        if (double.IsNaN(idleIntervalSeconds) || double.IsInfinity(idleIntervalSeconds))
        {
            idleIntervalSeconds = DefaultIdleIntervalSeconds;
        }

        var seconds = Math.Clamp(idleIntervalSeconds, MinIdleIntervalSeconds, MaxIdleIntervalSeconds);
        return (int)Math.Round(seconds * 1000);
    }

    /// <summary>
    /// 判断地震是否仍在进行中：近期发生过地震，或地震波尚未到达。
    /// </summary>
    /// <param name="lastRecordStartAt">最近一次收到的地震记录的发震时间，没有则为 null。</param>
    /// <param name="now">当前时间。</param>
    /// <param name="activeWindow">判定"近期"的窗口长度。</param>
    /// <param name="waveArriveTime">预计地震波到达时间，无法计算时为 null。</param>
    public static bool IsEventActive(
        DateTime? lastRecordStartAt,
        DateTime now,
        TimeSpan activeWindow,
        DateTime? waveArriveTime)
    {
        // 近期发生过地震：数据源还在推送震级、烈度等字段的更新。
        if (lastRecordStartAt is not null && now - lastRecordStartAt.Value <= activeWindow)
        {
            return true;
        }

        // 地震波还没到达：即使发震已有一段时间，也要继续快速跟踪。
        return waveArriveTime is not null && waveArriveTime.Value > now;
    }
}
