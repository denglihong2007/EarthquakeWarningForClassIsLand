using Avalonia.Controls;
using Avalonia.Interactivity;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Platforms.Abstraction;
using EarthquakeWarning.Models;
using System.Diagnostics;
using System.Text.Json;

namespace EarthquakeWarning.Controls.NotificationProviders;

public partial class EarthquakeNotificationProviderSettingsControl : NotificationProviderControlBase<EarthquakeNotificationSettings>
{
    public EarthquakeNotificationProviderSettingsControl()
    {
        InitializeComponent();
    }

    private async void btnExample_Click(object sender, RoutedEventArgs e)
    {
        EarthquakeInfo? buffer = null;
        // 每次演练使用独立事件 ID，确保能重新触发语音和音量增强。
        var drillEventId = $"example-event-{Guid.NewGuid():N}";
        btnExample.IsEnabled = false;
        try
        {
            buffer = JsonSerializer.Deserialize<EarthquakeInfo>(JsonSerializer.Serialize(Settings.EarthquakeInfo));
            // 演练期间屏蔽真实预警动作，避免误执行关机等命令。
            Settings.IsDrillMode = true;

            DateTime startTime = DateTime.Now;
            for (int i = 0; i < 6; i++)
            {
                Settings.EarthquakeInfo.UpdateFrom(new EarthquakeInfo
                {
                    Id = $"example-{i}",
                    EventId = drillEventId,
                    Updates = i + 1,
                    Latitude = 31.0,
                    Longitude = 103.4,
                    Depth = 14,
                    PlaceName = "四川省阿坝藏族羌族自治州汶川县",
                    ShockTime = EarthquakeTime.Format(startTime),
                    UpdateTime = EarthquakeTime.Format(DateTime.Now),
                    Magnitude = 4.0 + (i + 1.0) * 0.8,
                    EpiIntensity = 12
                });
                await Task.Delay(10000);
            }
            await Task.Delay(20000);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"预警演练失败: {ex}");
        }
        finally
        {
            // 只有当前仍是本次演练数据时才恢复；如果演练期间收到了真实预警，
            // 恢复旧快照会覆盖掉真实数据，因此必须跳过。
            var current = Settings.EarthquakeInfo;
            if (buffer is not null && current is not null && current.EventId == drillEventId)
            {
                current.UpdateFrom(buffer);
            }
            Settings.IsDrillMode = false;
            btnExample.IsEnabled = true;
        }
    }

    private async void btnLocate_Click(object? sender, RoutedEventArgs e)
    {
        btnLocate.IsEnabled = false;
        locationErrorInfoBar.IsOpen = false;

        try
        {
            // 当前平台不支持定位时，位置服务是桩实现，会直接返回 (0,0) 而不报错。
            // 若照单写入，用户坐标会变成几内亚湾，烈度恒为 0 导致预警永远不触发。
            if (!PlatformServices.IsLocationSupported)
            {
                locationErrorInfoBar.IsOpen = true;
                return;
            }

            var location = await PlatformServices.LocationService.GetLocationAsync();
            if (location is null)
            {
                locationErrorInfoBar.IsOpen = true;
                return;
            }

            // (0,0) 表示定位失败，写入后烈度恒为 0，等同于把预警功能关掉
            if (location.Latitude == 0 && location.Longitude == 0)
            {
                locationErrorInfoBar.IsOpen = true;
                return;
            }

            Settings.Longitude = location.Longitude;
            Settings.Latitude = location.Latitude;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"自动定位失败: {ex}");
            locationErrorInfoBar.IsOpen = true;
        }
        finally
        {
            btnLocate.IsEnabled = true;
        }
    }
}
