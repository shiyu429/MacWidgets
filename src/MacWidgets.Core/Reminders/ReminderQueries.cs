namespace MacWidgets.Core.Reminders;

/// <summary>提醒列表的纯查询逻辑，便于单测；「今天」与「计划」共用。</summary>
public readonly record struct ReminderSnapshot(
    string Id,
    string Title,
    DateTime? Due,
    bool HasTime,
    bool Completed,
    DateTime CreatedAt,
    bool IsSample);

public static class ReminderQueries
{
    public static bool HasDate(in ReminderSnapshot r) => r.Due != null;

    /// <summary>未完成，且（有日期且不晚于 today，或未设置日期）。未设日期的待办会一直保留。</summary>
    public static IReadOnlyList<ReminderSnapshot> Today(IEnumerable<ReminderSnapshot> items, DateTime today)
    {
        var day = today.Date;
        return items
            .Where(r => !r.Completed && (r.Due is { } d && d.Date <= day || r.Due == null))
            .OrderBy(r => r.Due ?? DateTime.MaxValue)
            .ThenBy(r => r.CreatedAt)
            .ToList();
    }

    /// <summary>未完成、非预置示例，且（有日期且不早于 today，或未设置日期）。未设日期的待办会一直保留。</summary>
    public static IReadOnlyList<ReminderSnapshot> Scheduled(
        IEnumerable<ReminderSnapshot> items, DateTime today, Func<ReminderSnapshot, bool>? isSeedSample = null)
    {
        var day = today.Date;
        isSeedSample ??= static r => r.IsSample;
        return items
            .Where(r => !r.Completed && !isSeedSample(r) && (r.Due is { } d && d.Date >= day || r.Due == null))
            .OrderBy(r => r.Due == null ? 0 : 1)
            .ThenBy(r => r.Due?.Date ?? DateTime.MaxValue)
            .ThenBy(r => r.HasTime && r.Due != null ? r.Due.Value.TimeOfDay : TimeSpan.MaxValue)
            .ThenBy(r => r.CreatedAt)
            .ToList();
    }

    public static IReadOnlyList<ReminderSnapshot> AllOpen(IEnumerable<ReminderSnapshot> items) =>
        items.Where(r => !r.Completed).OrderBy(r => r.Due ?? DateTime.MaxValue).ThenBy(r => r.CreatedAt).ToList();

    /// <summary>未设日期时显示「未设置日期」，不会写成今天或 23:00。</summary>
    public static string FormatDue(DateTime? due, bool hasTime, DateTime today, bool hideTime = false)
    {
        if (due is not { } d) return "未设置日期";
        var day = today.Date;
        string label = d.Date == day ? "" : d.Date == day.AddDays(1) ? "明天" : d.Date < day ? "已过期" : $"{d.Month}月{d.Day}日";
        if (!hasTime || hideTime) return label == "" ? "今天" : label;
        return label == "" ? d.ToString("HH:mm") : $"{label} {d:HH:mm}";
    }
}
