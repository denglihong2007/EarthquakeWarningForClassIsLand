using System.Text.Json.Serialization;

namespace EarthquakeWarning.Models;

public class EarthquakeInfo
{
    private int _version;

    public string Id { get; set; } = string.Empty;
    public string EventId { get; set; } = string.Empty;
    public int Updates { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double? Depth { get; set; }
    public string PlaceName { get; set; } = string.Empty;
    public string ShockTime { get; set; } = string.Empty;
    public string UpdateTime { get; set; } = string.Empty;
    public double Magnitude { get; set; }
    public string Province { get; set; } = string.Empty;
    public double EpiIntensity { get; set; }

    /// <summary>
    /// 写入序号：奇数表示正在写入，偶数表示写入完成。
    /// 用于让后台线程通过 <see cref="Snapshot"/> 读取到一致的数据。
    /// </summary>
    [JsonIgnore]
    public int Version => Volatile.Read(ref _version);

    public void UpdateFrom(EarthquakeInfo info)
    {
        // 标记开始写入（奇数），读取方看到奇数会重试。
        Interlocked.Increment(ref _version);
        try
        {
            Id = info.Id;
            EventId = info.EventId;
            Updates = info.Updates;
            Latitude = info.Latitude;
            Longitude = info.Longitude;
            Depth = info.Depth;
            PlaceName = info.PlaceName;
            ShockTime = info.ShockTime;
            UpdateTime = info.UpdateTime;
            Magnitude = info.Magnitude;
            Province = info.Province;
            EpiIntensity = info.EpiIntensity;
        }
        finally
        {
            // 标记写入完成（偶数）。
            Interlocked.Increment(ref _version);
        }
    }

    /// <summary>
    /// 创建当前数据的线程安全快照。写入过程中会重试，保证不会读到字段混合的数据。
    /// </summary>
    public EarthquakeInfo Snapshot()
    {
        while (true)
        {
            var version = Volatile.Read(ref _version);
            if ((version & 1) != 0)
            {
                // 正在写入，稍后重试。
                Thread.Sleep(0);
                continue;
            }

            var snapshot = new EarthquakeInfo
            {
                Id = Id,
                EventId = EventId,
                Updates = Updates,
                Latitude = Latitude,
                Longitude = Longitude,
                Depth = Depth,
                PlaceName = PlaceName,
                ShockTime = ShockTime,
                UpdateTime = UpdateTime,
                Magnitude = Magnitude,
                Province = Province,
                EpiIntensity = EpiIntensity,
            };

            if (version == Volatile.Read(ref _version))
            {
                return snapshot;
            }
        }
    }
}
