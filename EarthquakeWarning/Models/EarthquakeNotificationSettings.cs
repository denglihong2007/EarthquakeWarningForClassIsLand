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
    /// 预警触发时是否打断其它正在显示的提醒，让预警独占提示栏。
    /// 对应 ClassIsland 主仓库的 #2048「希望加一个打断提醒功能」。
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

    /// <summary>
    /// 预警演练使用的独立数据对象。
    /// <para>
    /// 演练数据必须与 <see cref="EarthquakeInfo"/> 完全隔离：若演练直接覆写共享对象，
    /// 演练期间到达的真实地震会被演练数据覆盖，而数据源的去重键已推进，
    /// 真实数据不会重发，导致真实预警被整条吞掉。
    /// </para>
    /// </summary>
    [ObservableProperty]
    [property: JsonIgnore]
    private EarthquakeInfo? _drillInfo;

    /// <summary>
    /// 是否已设置所在位置。默认值 (0,0) 位于几内亚湾，
    /// 未设置时本地烈度恒为 0，预警永远不会触发，必须明确提示用户。
    /// </summary>
    [JsonIgnore]
    public bool HasValidLocation => Math.Abs(Latitude) > 0.0001 || Math.Abs(Longitude) > 0.0001;
}
