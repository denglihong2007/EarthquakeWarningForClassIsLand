using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using EarthquakeWarning.Calculators;
using EarthquakeWarning.Models;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace EarthquakeWarning.Controls.NotificationProviders;
public partial class EarthquakeNotificationProviderControl : UserControl, INotifyPropertyChanged
{
    private double Latitude { get; set; }
    private double Longitude { get; set; }
    public EarthquakeInfo EarthquakeInfo { get; set; }
    public string PlaceName { get; set; } = string.Empty;
    public int Distance { get; set; }
    public int Updates { get; set; }
    public double Magnitude { get; set; }

    public string LocalIntensity 
    {
        get
        {
            double distance = HuaniaEarthQuakeCalculator.GetDistance(Latitude, Longitude, EarthquakeInfo.Latitude, EarthquakeInfo.Longitude);
            var intensity = HuaniaEarthQuakeCalculator
                .GetIntensity(EarthquakeInfo.Magnitude, distance, EarthquakeInfo.Depth, EarthquakeInfo.Longitude);
            return double.IsFinite(intensity) ? intensity.ToString("F1") : "0.0";
        }
    }


    public TimeSpan Time 
    {
        get 
        {
            // 控制控件可能比 EarthquakeInfo 数据存活更久（例如演练结束后恢复旧数据），
            // 时间无效时必须安全退化为 0，不能抛异常导致绑定中断。
            if (!EarthquakeTime.TryParse(EarthquakeInfo.ShockTime, out var shockTime))
            {
                return TimeSpan.Zero;
            }

            double distance = HuaniaEarthQuakeCalculator.GetDistance(Latitude, Longitude, EarthquakeInfo.Latitude, EarthquakeInfo.Longitude);
            double depth = EarthquakeInfo.Depth is > 0 ? EarthquakeInfo.Depth.Value : 10.0;
            double expectTime = HuaniaEarthQuakeCalculator.GetCountDownSeconds(depth, distance);
            var timeDifference = shockTime.AddSeconds(expectTime) - DateTime.Now;
            // 已到达或数据异常时显示 0，避免出现负数秒。
            return timeDifference < TimeSpan.Zero ? TimeSpan.Zero : timeDifference;
        }
        set { }
    }

    /// <summary>
    /// 供 XAML 运行时加载器使用的无参构造函数（设计器预览等场景）。
    /// 实际预警弹窗由 <see cref="EarthquakeNotificationProvider"/> 传入实时数据构造。
    /// </summary>
    public EarthquakeNotificationProviderControl() : this(new EarthquakeInfo(), 0, 0)
    {
    }

    public EarthquakeNotificationProviderControl(EarthquakeInfo earthquakeInfo, double latitude,double longitude)
    {
        this.Latitude = latitude;
        this.Longitude = longitude;
        EarthquakeInfo = earthquakeInfo;
        DataContext = this;
        InitializeComponent();
        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(0.5)
        };
        timer.Tick += (s, e) =>
        {
            PlaceName = earthquakeInfo.PlaceName;
            Updates = earthquakeInfo.Updates;
            Distance = (int)Math.Round(HuaniaEarthQuakeCalculator.GetDistance(Latitude, Longitude, earthquakeInfo.Latitude, earthquakeInfo.Longitude));
            Magnitude = earthquakeInfo.Magnitude;

            OnPropertyChanged(nameof(PlaceName));
            OnPropertyChanged(nameof(Updates));
            OnPropertyChanged(nameof(Distance));
            OnPropertyChanged(nameof(Magnitude));
            OnPropertyChanged(nameof(Time));
            OnPropertyChanged(nameof(LocalIntensity));
        };
        timer.Start();
        // 提醒关闭后控件会离开可视化树，必须停止计时器，否则会一直持有控件造成泄漏。
        DetachedFromVisualTree += (_, _) => timer.Stop();
    }

    public new event PropertyChangedEventHandler? PropertyChanged;
    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

}

