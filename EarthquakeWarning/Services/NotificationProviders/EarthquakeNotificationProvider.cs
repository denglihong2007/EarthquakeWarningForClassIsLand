using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Abstractions.Services.SpeechService;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Models.Notification;
using ClassIsland.Shared;
using EarthquakeWarning.Calculators;
using EarthquakeWarning.Controls.NotificationProviders;
using EarthquakeWarning.Converters;
using EarthquakeWarning.Models;
using EarthquakeWarning.Services;
using Microsoft.Extensions.Hosting;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Net.Http;

namespace EarthquakeWarning.Services.NotificationProviders;

[NotificationProviderInfo("B27C0AF3-C917-44DE-A61D-8010C3F3FB92", "地震预警", "\uEF5C", "在地震发生时，根据用户设置发出地震预警")]
public class EarthquakeNotificationProvider : NotificationProviderBase<EarthquakeNotificationSettings>, IHostedService
{
    private const int PollIntervalMs = 1000;
    private const int ReconnectDelayMs = 5000;
    private const int SpeechCountdownStartSeconds = 10;
    /// <summary>
    /// 通知弹窗失败后的最大重试次数。超过后不再重试，避免宿主持续拒绝提醒时无限重试。
    /// </summary>
    private const int MaxShowRetries = 3;
    private static readonly TimeSpan SpeechPollInterval = TimeSpan.FromMilliseconds(100);
    private static readonly Uri MiuiUri = new("https://srv.sec.miui.com/earthquake/warning/records");
    private static readonly HttpClient HttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(10),
    };

    private CancellationTokenSource? _monitorCts;
    private Task? _dataMonitorTask;
    private Task? _eewMonitorTask;

    private volatile bool _showing = false;
    private string? _lastMiuiKey;
    private string? _lastActionEventId;
    private string? _lastSpeechEventId;
    private string? _lastShownEventId;
    private string? _lastSoundEventId;
    private CancellationTokenSource? _countdownSpeechCts;
    private int _showFailures;
    private bool _locationWarningShown;

    /// <summary>
    /// 监测循环由宿主服务管理，插件停用或重载时会真正停止，
    /// 避免构造函数里 Task.Run 留下的后台任务继续运行。
    /// <para>
    /// 基类的 StartAsync/StopAsync 不是虚方法，这里用显式接口实现接管
    /// <see cref="IHostedService"/> 的接口槽位（实测宿主确实会调用到本实现），
    /// 而不是用 <c>new</c> 隐藏基类成员——后者依赖隐式规则，不够明确。
    /// </para>
    /// </summary>
    Task IHostedService.StartAsync(CancellationToken cancellationToken) => StartMonitoringAsync(cancellationToken);

    Task IHostedService.StopAsync(CancellationToken cancellationToken) => StopMonitoringAsync(cancellationToken);

    private async Task StartMonitoringAsync(CancellationToken cancellationToken)
    {
        await base.StartAsync(cancellationToken);

        // 用局部变量持有令牌：Task.Run 的委托可能晚于 StopAsync 才被调度，
        // 那时 _monitorCts 已被置空，读字段会抛 NullReferenceException 导致监测静默死亡。
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _monitorCts = cts;
        _dataMonitorTask = Task.Run(() => DataMonitor(cts.Token), cts.Token);
        _eewMonitorTask = Task.Run(() => EewMonitor(cts.Token), cts.Token);
    }

    private async Task StopMonitoringAsync(CancellationToken cancellationToken)
    {
        // 停止监测循环
        var cts = Interlocked.Exchange(ref _monitorCts, null);
        if (cts is not null)
        {
            try
            {
                await cts.CancelAsync();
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

        // 等待两个监测任务退出，最多等待 3 秒
        await WaitForTaskAsync(_dataMonitorTask);
        await WaitForTaskAsync(_eewMonitorTask);
        _dataMonitorTask = null;
        _eewMonitorTask = null;

        // 停止提示音与倒计时语音
        EarthquakeSoundPlayer.Stop();
        CountdownAudio.Stop();
        CancelCountdownSpeech(ref _countdownSpeechCts);

        await base.StopAsync(cancellationToken);
    }

    /// <summary>
    /// 取消并释放当前的倒计时语音。返回后 <see cref="_countdownSpeechCts"/> 已被替换，
    /// 不会误取消之后新启动的倒计时。
    /// </summary>
    private static void CancelCountdownSpeech(ref CancellationTokenSource? slot)
    {
        var cts = Interlocked.Exchange(ref slot, null);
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

    private static async Task WaitForTaskAsync(Task? task)
    {
        if (task is null)
        {
            return;
        }

        try
        {
            await task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch (Exception)
        {
            // 超时或已取消，忽略
        }
    }

    private async Task DataMonitor(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(500, cancellationToken);
                // 演练期间读取独立的演练数据对象，真实数据仍由数据源正常写入，
                // 两者互不覆盖（演练不再能吞掉真实地震）。
                var sharedInfo = Settings.IsDrillMode && Settings.DrillInfo is not null
                    ? Settings.DrillInfo
                    : Settings.EarthquakeInfo;
                if (sharedInfo is null)
                {
                    EarthquakeSoundPlayer.Stop();
                    continue;
                }

                // 未设置位置时烈度恒为 0，预警永远不会触发，必须明确告知用户而不是静默不工作。
                if (!Settings.HasValidLocation)
                {
                    if (!_locationWarningShown)
                    {
                        _locationWarningShown = true;
                        SetActionStatus("尚未设置所在位置，无法计算本地烈度，请在设置中填写经纬度");
                    }
                    EarthquakeSoundPlayer.Stop();
                    continue;
                }

                _locationWarningShown = false;

                // 后台线程读取共享数据时必须用快照，避免读到更新到一半的字段。
                var obj = sharedInfo.Snapshot();
                if (string.IsNullOrWhiteSpace(obj.Id))
                {
                    _lastSoundEventId = null;
                    EarthquakeSoundPlayer.Stop();
                    continue;
                }

                // 时间无效时跳过本次循环，同时停止可能仍在播放的提示音。
                if (!EarthquakeTime.TryParse(obj.ShockTime, out var shockTime))
                {
                    EarthquakeSoundPlayer.Stop();
                    continue;
                }

                double distance = HuaniaEarthQuakeCalculator.GetDistance(Settings.Latitude, Settings.Longitude, obj.Latitude, obj.Longitude);
                double localIntensity = HuaniaEarthQuakeCalculator.GetIntensity(obj.Magnitude, distance, obj.Depth, obj.Longitude);
                // 深度缺失或为 0 时按 10 km 处理，与烈度估算保持一致。
                double depthKm = obj.Depth is > 0 ? obj.Depth.Value : 10.0;
                var depthText = obj.Depth is > 0 ? $"{depthKm:F0}km" : "未知";
                var info = $"在{obj.ShockTime}时，{obj.PlaceName}({obj.Latitude} {obj.Longitude})发生{obj.Magnitude}级地震，震源深度{depthText}。震中距{distance:F0}km，本地烈度{localIntensity:F1}。";
                // 设置项绑定在 UI 线程，避免后台线程直接触发属性变更。
                Dispatcher.UIThread.Post(() => Settings.Info = info);

                double expectTime = HuaniaEarthQuakeCalculator.GetCountDownSeconds(depthKm, distance);
                DateTime pWaveArriveTime = shockTime.AddSeconds(expectTime);
                var remainingSeconds = (pWaveArriveTime - DateTime.Now).TotalSeconds;

                if (remainingSeconds <= 0)
                {
                    // 地震波已经到达，停止提示音。
                    EarthquakeSoundPlayer.Stop();
                    continue;
                }

                var speechShouldTrigger = Settings.IsSpeechEnabled && localIntensity > Settings.SpeechThreshold;
                var notificationShouldTrigger = localIntensity > Settings.Threshold;

                // 提示音跟随通知阈值，同一地震事件只响一次。
                var soundKey = string.IsNullOrWhiteSpace(obj.EventId) ? obj.Id : obj.EventId;
                if (!Settings.IsSoundEnabled)
                {
                    // 关闭提示音时清空去重标记，用户重新打开后当前事件还能再响一次。
                    _lastSoundEventId = null;
                    EarthquakeSoundPlayer.Stop();
                }
                else if (notificationShouldTrigger && soundKey != _lastSoundEventId)
                {
                    // 只有确实开始播放才记录去重状态，否则本次播放失败会让该事件永远响不了。
                    if (EarthquakeSoundPlayer.Start())
                    {
                        _lastSoundEventId = soundKey;
                    }
                }

                // 只有确实要播报语音时才需要为语音让路；否则提示音一直响到地震波到达。
                var soundStopSeconds = speechShouldTrigger ? SpeechCountdownStartSeconds : 0.0;
                if (remainingSeconds <= soundStopSeconds)
                {
                    EarthquakeSoundPlayer.Stop();
                }

                if (!speechShouldTrigger && !notificationShouldTrigger)
                {
                    continue;
                }

                // 语音播报使用独立的开关和阈值，与通知阈值互不影响。
                if (speechShouldTrigger
                    && !string.IsNullOrWhiteSpace(obj.EventId) && obj.EventId != _lastSpeechEventId)
                {
                    _lastSpeechEventId = obj.EventId;
                    StartCountdownSpeech(pWaveArriveTime);
                }

                if (!notificationShouldTrigger)
                {
                    continue;
                }

                // MIUI eventId is stable across all updates of the same earthquake.
                if (!string.IsNullOrWhiteSpace(obj.EventId) && obj.EventId != _lastActionEventId)
                {
                    if (Settings.IsDrillMode)
                    {
                        // 不把演练事件记入去重状态，避免演练结束后对真实事件重复执行动作。
                        SetActionStatus("预警演练中，未执行预警动作");
                    }
                    else
                    {
                        _lastActionEventId = obj.EventId;
                        _ = ExecuteConfiguredActionsAsync();
                    }
                }

                if (_showing)
                {
                    continue;
                }

                // 同一地震只弹一次提醒，后续更新通过共享的 EarthquakeInfo 实时反映。
                var eventKey = string.IsNullOrWhiteSpace(obj.EventId) ? obj.Id : obj.EventId;
                if (eventKey == _lastShownEventId)
                {
                    continue;
                }

                _showing = true;
                _lastShownEventId = eventKey;

                // 地震预警优先级最高，先把其它正在显示的提醒让开（issue #13）
                if (Settings.IsPreemptEnabled)
                {
                    // CancelAllNotifications 直接操作提醒队列，必须在 UI 线程调用。
                    await Dispatcher.UIThread.InvokeAsync(NotificationPreemptor.CancelAllNotifications);
                }

                // 不阻塞监测循环：提醒显示期间仍需继续处理地震更新。
                _ = ShowNotificationSafeAsync(pWaveArriveTime, localIntensity);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // 插件停用，正常退出
                break;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("DataMonitor 错误: " + ex.Message);
            }
        }
    }

    private Task ExecuteConfiguredActionsAsync()
    {
        var errors = new List<string>();
        var executedActions = new List<string>();
        SetActionStatus("正在执行预警动作...");

        if (Settings.IsCommandEnabled)
        {
            try
            {
                EarthquakeActionExecutor.ExecuteCommand(Settings.Command);
                executedActions.Add("命令");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"执行地震预警命令失败: {ex}");
                errors.Add($"命令：{ex.Message}");
            }
        }

        if (errors.Count > 0)
        {
            SetActionStatus(string.Join("；", errors));
        }
        else if (executedActions.Count > 0)
        {
            SetActionStatus($"已执行：{string.Join("、", executedActions)}");
        }
        else
        {
            SetActionStatus("未启用命令");
        }

        return Task.CompletedTask;
    }

    private void StartCountdownSpeech(DateTime arriveTime)
    {
        // 先换上新令牌再取消旧的，避免并发时取消到刚启动的新倒计时
        var cts = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _countdownSpeechCts, cts);
        CancelCountdownSpeech(ref previous);
        CountdownAudio.Stop();
        _ = SpeakCountdownAsync(arriveTime, cts.Token);
    }

    private static async Task SpeakCountdownAsync(DateTime arriveTime, CancellationToken cancellationToken)
    {
        IDisposable? volumeBoost = null;
        var boostAttempted = false;
        var countdownStarted = false;
        var lastSpoken = int.MaxValue;

        try
        {
            ISpeechService? speechService = null;

            while (!cancellationToken.IsCancellationRequested)
            {
                var exactRemaining = (arriveTime - DateTime.Now).TotalSeconds;
                var remaining = (int)Math.Ceiling(exactRemaining);
                if (remaining <= 0)
                {
                    break;
                }

                // 远距离地震的预计到达时间可能长达数十分钟。在此期间既不播报也不提高音量：
                // 否则会满音量循环念上千个数字，真正的临震 10 秒反而被淹没。
                if (remaining > SpeechCountdownStartSeconds)
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds(Math.Clamp(exactRemaining - SpeechCountdownStartSeconds, 0.2, 5)),
                        cancellationToken);
                    continue;
                }

                // 进入最后 10 秒才提高系统音量，结束后恢复。
                if (!boostAttempted)
                {
                    boostAttempted = true;
                    volumeBoost = SystemVolumeBoost.Acquire();
                    if (volumeBoost is null && OperatingSystem.IsWindows())
                    {
                        Debug.WriteLine("音量增强失败，继续使用当前音量");
                    }
                }

                // 最后 10 秒逐秒播报
                if (remaining != lastSpoken)
                {
                    if (!countdownStarted)
                    {
                        countdownStarted = true;
                        // 播报期间让 ClassIsland 的语音队列让路，避免与倒计时重叠。
                        speechService = IAppHost.TryGetService<ISpeechService>();
                        speechService?.ClearSpeechQueue();
                    }

                    // 优先播放预渲染数字，三平台时序一致；音频不可用时退回 ClassIsland 语音服务。
                    if (!CountdownAudio.TryPlay(remaining))
                    {
                        var text = remaining.ToString(CultureInfo.InvariantCulture);
                        speechService ??= IAppHost.TryGetService<ISpeechService>();
                        speechService?.EnqueueSpeechQueue(text);
                    }

                    lastSpoken = remaining;
                }

                await Task.Delay(SpeechPollInterval, cancellationToken);
            }

            if (volumeBoost is not null)
            {
                // 留出最后一个数字的播放时间。
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"倒计时语音播报失败: {ex.Message}");
        }
        finally
        {
            volumeBoost?.Dispose();
        }
    }

    private void SetActionStatus(string status)
    {
        Dispatcher.UIThread.Post(() => Settings.ActionStatus = status);
    }

    private async Task ShowNotificationSafeAsync(DateTime arriveTime, double localIntensity)
    {
        try
        {
            var expectTime = (arriveTime - DateTime.Now).TotalSeconds;
            await Dispatcher.UIThread.InvokeAsync(async () => await ShowNotificationAsync(expectTime, localIntensity));
            _showFailures = 0;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"显示地震预警失败: {ex}");
            // 显示失败时不要占用去重标记，允许下一轮监测重试。
            // 但重试次数要有上限：每轮都会新建一个通知控件，
            // 宿主一直拒绝提醒时会无限重试并堆积控件。
            if (++_showFailures <= MaxShowRetries)
            {
                _lastShownEventId = null;
            }
            else
            {
                SetActionStatus($"地震预警弹窗失败：{ex.Message}");
            }
        }
        finally
        {
            _showing = false;
        }
    }

    private async Task ShowNotificationAsync(double expectTime, double localIntensity)
    {
        // 与监测循环使用同一数据源：演练时展示演练数据，平时展示真实数据
        var earthquakeInfo = Settings.IsDrillMode && Settings.DrillInfo is not null
            ? Settings.DrillInfo
            : Settings.EarthquakeInfo;
        if (earthquakeInfo is null)
        {
            return;
        }

        var mask = NotificationContent.CreateTwoIconsMask("地震预警", "\uEF5D", "\uED35");
        mask.Duration = TimeSpan.FromSeconds(3);
        mask.Color = new SolidColorBrush(IntensityToColorConverter.GetColor(localIntensity));
        var notice = new NotificationRequest
        {
            MaskContent = mask,
            OverlayContent = new NotificationContent()
            {
                Content = new EarthquakeNotificationProviderControl(earthquakeInfo, Settings.Latitude, Settings.Longitude)
                {
                    IsScrollEnabled = Settings.IsScrollEnabled,
                },
                // 至少保留 1 秒，避免临近到达时出现负时长；
                // 同时设上限：远距离地震的预计到达时间可能有几十分钟甚至更久
                // （未设置坐标时距离可达上万公里），提示长期挂在屏幕上会挡住界面。
                Duration = TimeSpan.FromSeconds(Math.Clamp(expectTime - 3.0, 1.0, 120.0)),
            }

        };
        await ShowNotificationAsync(notice);
    }

    public async Task EewMonitor(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["version"] = "2",
                    ["sign"] = MiuiEarthquakeSigning.MakeSignature(new Dictionary<string, string>
                    {
                        ["version"] = "2",
                    }),
                });
                using var response = await HttpClient.PostAsync(MiuiUri, content, cancellationToken);
                response.EnsureSuccessStatusCode();
                var json = await response.Content.ReadAsStringAsync(cancellationToken);
                var result = JsonSerializer.Deserialize<MiuiEarthquakeResponse>(json);
                if (result?.Code != 0)
                {
                    throw new InvalidOperationException($"MIUI API returned {result?.Code}: {result?.Description}");
                }

                // 取最近发生的地震（按发震时间排序），而不是最近更新的那条：
                // 老地震的余震更新不会因此抢占新地震的显示。
                // 同时跳过发震时间无效（为 0）的记录，避免显示 1970 年的时间。
                var record = result.Data?
                    .Where(item => item.EventId != 0 && item.StartAt > 0)
                    .OrderByDescending(item => item.StartAt)
                    .FirstOrDefault();
                var earthquakeInfo = Settings.EarthquakeInfo;
                if (record is not null && earthquakeInfo is not null)
                {
                    var miuiKey = $"{record.EventId}:{record.Update}";
                    if (miuiKey != _lastMiuiKey)
                    {
                        _lastMiuiKey = miuiKey;
                        var info = record.ToEarthquakeInfo();
                        Dispatcher.UIThread.Post(() => earthquakeInfo.UpdateFrom(info));
                    }
                }

                // 无论当前有没有地震事件，只要请求成功就刷新服务状态时间。
                var serverInfo = $"上一次数据更新：{EarthquakeTime.Format(DateTime.Now)}";
                Dispatcher.UIThread.Post(() => Settings.ServerInfo = serverInfo);

                await Task.Delay(PollIntervalMs, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // 插件停用，正常退出
                break;
            }
            catch (Exception e)
            {
                Debug.WriteLine($"获取地震预警数据失败: {e.Message}，将在 {ReconnectDelayMs / 1000} 秒后重试。");
                try
                {
                    await Task.Delay(ReconnectDelayMs, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
