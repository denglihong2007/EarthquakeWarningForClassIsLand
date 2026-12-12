using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared;
using System.Diagnostics;
using System.Reflection;

namespace EarthquakeWarning.Services;

/// <summary>
/// 用于打断当前正在显示的其它提醒。
/// <para>
/// ClassIsland 的 <c>INotificationHostService.CancelAllNotifications()</c> 目前是 internal 成员，
/// 插件所在的程序集无法直接调用，因此这里通过反射调用；接口变动时自动跳过，不影响预警功能。
/// 对应 ClassIsland 主仓库的 #2048「希望加一个打断提醒功能」。
/// </para>
/// </summary>
internal static class NotificationPreemptor
{
    private static bool _unavailable;
    private static MethodInfo? _cancelMethod;

    /// <summary>
    /// 取消当前排队与正在显示的所有提醒，让地震预警独占提示栏。
    /// </summary>
    public static void CancelAllNotifications()
    {
        if (_unavailable)
        {
            return;
        }

        try
        {
            var hostService = IAppHost.TryGetService<INotificationHostService>();
            if (hostService is null)
            {
                return;
            }

            _cancelMethod ??= hostService.GetType().GetMethod(
                "CancelAllNotifications",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                Type.EmptyTypes);

            if (_cancelMethod is null)
            {
                // 当前 ClassIsland 版本没有该方法，跳过即可
                _unavailable = true;
                Debug.WriteLine("[地震预警] 未找到取消提醒的接口，跳过挤占其他提醒");
                return;
            }

            _cancelMethod.Invoke(hostService, null);
            Debug.WriteLine("[地震预警] 已取消其它正在显示的提醒");
        }
        catch (Exception ex)
        {
            // 反射调用失败不应影响预警本身
            Debug.WriteLine($"[地震预警] 取消其它提醒失败: {ex.Message}");
            _unavailable = true;
        }
    }
}
