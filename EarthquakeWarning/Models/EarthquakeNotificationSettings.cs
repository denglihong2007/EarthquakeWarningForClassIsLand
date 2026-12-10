using CommunityToolkit.Mvvm.ComponentModel;
using System.Text.Json.Serialization;

namespace EarthquakeWarning.Models;

public partial class EarthquakeNotificationSettings : ObservableRecipient
{
    [ObservableProperty]
    private double _latitude = 0;
    [ObservableProperty]
    private double _longitude = 0;
    [ObservableProperty]
    private double _threshold = 2.0;
    [ObservableProperty]
    private bool _isSpeechEnabled = true;
    [ObservableProperty]
    private double _speechThreshold = 2.0;
    [ObservableProperty]
    private bool _isSoundEnabled = true;
    /// <summary>
    /// 预警提示内容超出可用宽度时是否滚动显示。
    /// 关闭后改为等比缩小，始终完整显示但不滚动。
    /// </summary>
    [ObservableProperty]
    private bool _isScrollEnabled = true;
    /// <summary>
    /// 预警触发时是否取消其它正在显示的提醒，让预警独占提示栏。
    /// </summary>
    [ObservableProperty]
    private bool _isPreemptEnabled = true;
    [ObservableProperty]
    private string _info = "";
    [ObservableProperty]
    private EarthquakeInfo earthquakeInfo = new();
    [ObservableProperty]
    private string _serverInfo = "";
    [ObservableProperty]
    private bool _isCommandEnabled;
    [ObservableProperty]
    private string _command = "";
    [ObservableProperty]
    private string _actionStatus = "尚未执行预警动作";
    /// <summary>
    /// 预警演练期间为 true，用于阻止真实预警动作（如关机命令）被执行。
    /// </summary>
    [ObservableProperty]
    [property: JsonIgnore]
    private bool _isDrillMode;
}
