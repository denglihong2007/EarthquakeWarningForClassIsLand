using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Threading;
using EarthquakeWarning.Calculators;
using EarthquakeWarning.Models;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace EarthquakeWarning.Controls.NotificationProviders;
public partial class EarthquakeNotificationProviderControl : UserControl, INotifyPropertyChanged
{
    /// <summary>
    /// 滚动一帧的位移（像素）。与滚动计时器间隔配合，约 60 像素/秒。
    /// </summary>
    private const double ScrollStep = 2.0;

    /// <summary>
    /// 内容各项之间的间距，与 XAML 中 ContentRow 的 Spacing 保持一致。
    /// </summary>
    private const double ContentSpacing = 12;

    /// <summary>
    /// 滚动到尽头后停留的时间（毫秒），避免文字刚出现就立即开始滚动。
    /// </summary>
    private const int ScrollEdgePauseMs = 1200;

    private double Latitude { get; set; }
    private double Longitude { get; set; }
    public EarthquakeInfo EarthquakeInfo { get; set; }
    public string PlaceName { get; set; } = string.Empty;
    public int Distance { get; set; }
    public int Updates { get; set; }
    public double Magnitude { get; set; }

    /// <summary>
    /// 内容超出可用宽度时是否滚动显示。为 false 时改为等比缩小以完整显示。
    /// </summary>
    public bool IsScrollEnabled { get; set; } = true;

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

    private DispatcherTimer? _valueTimer;
    private DispatcherTimer? _scrollTimer;

    /// <summary>
    /// 内容缩放变换，用于把过高的内容等比缩小到容器高度内。
    /// </summary>
    private readonly ScaleTransform _fitScale = new() { ScaleX = 1, ScaleY = 1 };

    /// <summary>
    /// 内容平移变换，用于滚动显示超出容器的部分。
    /// </summary>
    private readonly TranslateTransform _scrollTransform = new() { X = 0, Y = 0 };

    /// <summary>
    /// 内容超出容器的宽度（像素），为 0 表示无需滚动。
    /// </summary>
    private double _overflowWidth;

    /// <summary>
    /// 当前滚动偏移量（像素），取值范围为 [-_overflowWidth, 0]。
    /// </summary>
    private double _scrollOffset;

    /// <summary>
    /// 滚动方向：1 向左滚动，-1 向右滚动。
    /// </summary>
    private int _scrollDirection = -1;

    /// <summary>
    /// 距离下一次改变滚动方向的剩余停顿时间（毫秒）。
    /// </summary>
    private int _scrollPauseRemaining;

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

        // 缩放与平移变换在代码中创建：XAML 里放在 RenderTransform 属性元素中的
        // 具名对象不会生成可访问的字段。
        ContentRow.RenderTransform = new TransformGroup
        {
            Children = { _fitScale, _scrollTransform },
        };

        // 计时器只在控件挂载到可视化树期间运行。构造函数里启动的话，
        // 控件若从未被挂载（通知创建失败、宿主丢弃）就会永久泄漏；
        // 而只靠 DetachedFromVisualTree 停止又会让重新挂载的控件不再刷新。
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        if (_valueTimer is null)
        {
            _valueTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(0.5)
            };
            _valueTimer.Tick += (_, _) => RefreshValues();
        }

        if (_scrollTimer is null)
        {
            _scrollTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(33)
            };
            _scrollTimer.Tick += (_, _) => AdvanceScroll();
        }

        RefreshValues();
        _valueTimer.Start();
        _scrollTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StopTimers();
        base.OnDetachedFromVisualTree(e);
    }

    private void RefreshValues()
    {
        var info = EarthquakeInfo;
        if (info is null)
        {
            return;
        }

        PlaceName = info.PlaceName;
        Updates = info.Updates;
        Distance = (int)Math.Round(HuaniaEarthQuakeCalculator.GetDistance(Latitude, Longitude, info.Latitude, info.Longitude));
        Magnitude = info.Magnitude;

        OnPropertyChanged(nameof(PlaceName));
        OnPropertyChanged(nameof(Updates));
        OnPropertyChanged(nameof(Distance));
        OnPropertyChanged(nameof(Magnitude));
        OnPropertyChanged(nameof(Time));
        OnPropertyChanged(nameof(LocalIntensity));

        // 字号与位置可能随时变化，每次刷新后重新计算布局
        UpdateLayoutMetrics();
    }

    private void StopTimers()
    {
        _valueTimer?.Stop();
        _scrollTimer?.Stop();
    }

    /// <summary>
    /// 根据容器与内容的实际尺寸决定显示方式：
    /// 内容比容器高时按比例缩小；比容器宽时按设置滚动或继续缩小。
    /// </summary>
    private void UpdateLayoutMetrics()
    {
        if (ContentRow is null || ScrollHost is null)
        {
            return;
        }

        var hostWidth = ScrollHost.Bounds.Width;
        var hostHeight = ScrollHost.Bounds.Height;

        // 不能直接用 ContentRow.DesiredSize 判断是否溢出：StackPanel 的 DesiredSize
        // 会被可用宽度截断，内容实际超宽时它仍然报告「刚好放得下」，
        // 导致溢出检测失效。这里按子元素实际宽度累加。
        var contentWidth = 0.0;
        var contentHeight = 0.0;
        var childCount = 0;
        if (ContentRow is Panel panel)
        {
            foreach (var child in panel.Children.OfType<Control>())
            {
                contentWidth += child.DesiredSize.Width;
                contentHeight = Math.Max(contentHeight, child.DesiredSize.Height);
                childCount++;
            }
        }

        if (childCount > 1)
        {
            contentWidth += ContentSpacing * (childCount - 1);
        }

        if (hostWidth <= 0 || hostHeight <= 0 || contentWidth <= 0 || contentHeight <= 0)
        {
            return;
        }

        // 高度超出时按比例缩小，保证文字完整可见
        var scale = contentHeight > hostHeight ? hostHeight / contentHeight : 1.0;
        var scaledWidth = contentWidth * scale;

        if (scaledWidth > hostWidth)
        {
            // 内容比容器宽时改为左对齐：居中会让内容两端同时溢出被裁掉，
            // 左对齐配合以左上角为原点的缩放/平移才能完整展示。
            ContentRow.HorizontalAlignment = HorizontalAlignment.Left;

            if (IsScrollEnabled)
            {
                // 滚动显示：保持字号，超出部分通过平移展示
                _overflowWidth = scaledWidth - hostWidth;
            }
            else
            {
                // 不滚动则缩小到刚好放得下
                scale *= hostWidth / scaledWidth;
                scaledWidth = hostWidth;
                _overflowWidth = 0;
            }
        }
        else
        {
            _overflowWidth = 0;
            ContentRow.HorizontalAlignment = HorizontalAlignment.Center;
        }

        _fitScale.ScaleX = scale;
        _fitScale.ScaleY = scale;

        // 缩放后宽度变化时把滚动位置拉回有效范围
        if (_scrollOffset < -_overflowWidth)
        {
            _scrollOffset = -_overflowWidth;
        }

        _scrollTransform.X = _scrollOffset;

        // 需要滚动时确保定时器在跑（上次因无需滚动而停表）
        if (_overflowWidth > 0 && _scrollTimer is { IsEnabled: false })
        {
            _scrollTimer.Start();
        }
    }

    /// <summary>
    /// 推进一帧滚动动画。到两端各停留一下再折返，让文字有可读的时间。
    /// </summary>
    private void AdvanceScroll()
    {
        if (_overflowWidth <= 0)
        {
            // 不需要滚动时停表，避免 30Hz 定时器空转占用 UI 线程
            _scrollTimer?.Stop();
            return;
        }

        if (_scrollPauseRemaining > 0)
        {
            _scrollPauseRemaining -= 33;
            return;
        }

        _scrollOffset += _scrollDirection * ScrollStep;
        if (_scrollOffset >= 0)
        {
            _scrollOffset = 0;
            _scrollDirection = -1;
            _scrollPauseRemaining = ScrollEdgePauseMs;
        }
        else if (_scrollOffset <= -_overflowWidth)
        {
            _scrollOffset = -_overflowWidth;
            _scrollDirection = 1;
            _scrollPauseRemaining = ScrollEdgePauseMs;
        }

        _scrollTransform.X = _scrollOffset;
    }

    public new event PropertyChangedEventHandler? PropertyChanged;
    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

}
