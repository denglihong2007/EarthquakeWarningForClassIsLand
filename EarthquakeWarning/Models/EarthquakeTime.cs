using System.Globalization;

namespace EarthquakeWarning.Models;

public static class EarthquakeTime
{
    private const string StandardFormat = "yyyy-MM-dd HH:mm:ss";
    private static readonly string[] SupportedFormats =
    {
        StandardFormat,
        "yyyy-MM-dd HH:mm:ss.fff",
        "yyyy-MM-dd HH'时'mm'时'ss",
        "yyyy-MM-dd HH'时'mm'分'ss'秒'",
    };

    public static string Format(DateTime value)
    {
        return value.ToString(StandardFormat, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 尝试解析地震预警时间。来自预警源的字符串可能为空或格式异常，
    /// 调用方（尤其是绑定到 UI 的属性）应使用本方法而不是 <see cref="Parse"/>。
    /// </summary>
    public static bool TryParse(string? value, out DateTime result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return DateTime.TryParseExact(
            value,
            SupportedFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal,
            out result);
    }

    public static DateTime Parse(string value)
    {
        if (TryParse(value, out var result))
        {
            return result;
        }

        throw new FormatException($"无法识别地震预警时间：{value}");
    }
}
