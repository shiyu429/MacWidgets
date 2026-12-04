using System.Text.Json;
using MacWidgets.Core.Reminders;

namespace MacWidgets.Core.Tests;

public class ReminderQueryTests
{
    private static readonly DateTime Day = new(2026, 12, 4);

    private static ReminderSnapshot Item(
        string title,
        DateTime? due = null,
        bool hasTime = false,
        bool completed = false,
        DateTime? created = null,
        bool sample = false,
        string? id = null) =>
        new(id ?? Guid.NewGuid().ToString("N"), title, due, hasTime, completed, created ?? Day.AddHours(8), sample);

    [Fact]
    public void UndatedItemIsCreatedWithoutDateOrTime()
    {
        var r = Item("买菜");
        Assert.Null(r.Due);
        Assert.False(r.HasTime);
        Assert.False(ReminderQueries.HasDate(r));
        Assert.Equal("未设置日期", ReminderQueries.FormatDue(r.Due, r.HasTime, Day));
    }

    [Fact]
    public void UndatedItemStaysVisibleTheNextDay()
    {
        var r = Item("买菜", created: Day.AddHours(9));
        var today = ReminderQueries.Today([r], Day);
        var tomorrow = ReminderQueries.Today([r], Day.AddDays(1));
        var nextWeek = ReminderQueries.Today([r], Day.AddDays(7));
        Assert.Contains(today, x => x.Title == "买菜");
        Assert.Contains(tomorrow, x => x.Title == "买菜");
        Assert.Contains(nextWeek, x => x.Title == "买菜");

        var planToday = ReminderQueries.Scheduled([r], Day);
        var planTomorrow = ReminderQueries.Scheduled([r], Day.AddDays(1));
        Assert.Contains(planToday, x => x.Title == "买菜");
        Assert.Contains(planTomorrow, x => x.Title == "买菜");
    }

    [Fact]
    public void UndatedItemSurvivesJsonRoundTrip()
    {
        var file = new FileDto
        {
            Version = 1,
            Items =
            [
                new ItemDto { Id = "a", Title = "无日期待办", Due = null, HasTime = false, CreatedAt = Day },
                new ItemDto { Id = "b", Title = "有日期", Due = Day.AddDays(2), HasTime = false, CreatedAt = Day },
            ],
        };
        var json = JsonSerializer.Serialize(file);
        var loaded = JsonSerializer.Deserialize<FileDto>(json);
        Assert.NotNull(loaded);
        Assert.Equal(2, loaded!.Items.Count);
        var undated = Assert.Single(loaded.Items, x => x.Id == "a");
        Assert.Null(undated.Due);
        Assert.False(undated.HasTime);
        Assert.Equal("无日期待办", undated.Title);

        var snaps = loaded.Items.Select(ToSnap).ToList();
        Assert.Contains(ReminderQueries.Today(snaps, Day.AddDays(3)), x => x.Id == "a");
        Assert.Contains(ReminderQueries.Scheduled(snaps, Day.AddDays(3)), x => x.Id == "a");
        // 有日期的明天之后仍在计划中，过期日之后离开计划，但不被清空
        Assert.Contains(ReminderQueries.Scheduled(snaps, Day), x => x.Id == "b");
        Assert.DoesNotContain(ReminderQueries.Scheduled(snaps, Day.AddDays(3)), x => x.Id == "b");
        Assert.Equal(2, loaded.Items.Count);
    }

    [Fact]
    public void OldDatedFileStillLoads()
    {
        const string json = """
        {"Version":1,"Items":[
          {"Id":"old","Title":"开会","Due":"2026-12-04T15:30:00","HasTime":true,"Completed":false,"CreatedAt":"2026-12-01T09:00:00"},
          {"Id":"hello","Title":"你好","Due":"2026-12-04T00:00:00","HasTime":false,"Completed":false,"CreatedAt":"2026-12-04T08:00:00","IsSample":true}
        ]}
        """;
        var loaded = JsonSerializer.Deserialize<FileDto>(json);
        Assert.NotNull(loaded);
        var meeting = Assert.Single(loaded!.Items, x => x.Id == "old");
        Assert.Equal(new DateTime(2026, 12, 4, 15, 30, 0), meeting.Due);
        Assert.True(meeting.HasTime);
        Assert.Equal("15:30", ReminderQueries.FormatDue(meeting.Due, meeting.HasTime, Day));

        var hello = Assert.Single(loaded.Items, x => x.Id == "hello");
        Assert.False(hello.HasTime);
        var snaps = loaded.Items.Select(ToSnap).ToList();
        Assert.Contains(ReminderQueries.Today(snaps, Day), x => x.Id == "hello");
        Assert.DoesNotContain(ReminderQueries.Scheduled(snaps, Day, s => s.IsSample), x => x.Id == "hello");
    }

    [Fact]
    public void TimeIsOptionalAndDateOnlyStillWorks()
    {
        var dateOnly = Item("交报告", due: Day.AddDays(1), hasTime: false);
        var datedTime = Item("开会", due: Day.AddHours(15.5), hasTime: true);
        Assert.Equal("明天", ReminderQueries.FormatDue(dateOnly.Due, dateOnly.HasTime, Day));
        Assert.Equal("15:30", ReminderQueries.FormatDue(datedTime.Due, datedTime.HasTime, Day));

        var list = ReminderQueries.Scheduled([dateOnly, datedTime], Day);
        Assert.Equal(new[] { "开会", "交报告" }, list.Select(x => x.Title).ToArray());
    }

    [Fact]
    public void DatedItemsKeepExistingBehaviour()
    {
        var overdue = Item("过期", due: Day.AddDays(-1));
        var today = Item("今天", due: Day);
        var later = Item("后天", due: Day.AddDays(2));
        var done = Item("已完成", due: Day, completed: true);

        var todayList = ReminderQueries.Today([overdue, today, later, done], Day);
        Assert.Equal(new[] { "过期", "今天" }, todayList.Select(x => x.Title).ToArray());
        Assert.DoesNotContain(todayList, x => x.Title == "后天" || x.Title == "已完成");

        var plan = ReminderQueries.Scheduled([overdue, today, later, done], Day);
        Assert.Equal(new[] { "今天", "后天" }, plan.Select(x => x.Title).ToArray());
        Assert.DoesNotContain(plan, x => x.Title == "过期" || x.Title == "已完成");

        Assert.Equal("已过期", ReminderQueries.FormatDue(overdue.Due, false, Day));
        Assert.Equal("今天", ReminderQueries.FormatDue(today.Due, false, Day));
    }

    [Fact]
    public void SeedSampleStaysOutOfPlanAndUndatedIsNotCleared()
    {
        var seed = Item("你好", due: Day, sample: true);
        var undated = Item("长期待办");
        var items = new[] { seed, undated };
        Assert.DoesNotContain(ReminderQueries.Scheduled(items, Day, s => s.IsSample), x => x.IsSample);
        Assert.Contains(ReminderQueries.Scheduled(items, Day, s => s.IsSample), x => x.Title == "长期待办");
        Assert.Contains(ReminderQueries.Today(items, Day.AddDays(2)), x => x.Title == "长期待办");
        Assert.Equal(2, items.Length);
    }

    [Fact]
    public void FormatDueNeverInventTimeForUndated()
    {
        Assert.Equal("未设置日期", ReminderQueries.FormatDue(null, false, Day));
        Assert.Equal("未设置日期", ReminderQueries.FormatDue(null, true, Day));
        Assert.Equal("今天", ReminderQueries.FormatDue(Day.AddHours(23), true, Day, hideTime: true));
    }

    private static ReminderSnapshot ToSnap(ItemDto d) =>
        new(d.Id, d.Title, d.Due, d.HasTime, d.Completed, d.CreatedAt, d.IsSample);

    private sealed class FileDto
    {
        public int Version { get; set; }
        public List<ItemDto> Items { get; set; } = [];
    }

    private sealed class ItemDto
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public DateTime? Due { get; set; }
        public bool HasTime { get; set; }
        public bool Completed { get; set; }
        public DateTime? CompletedAt { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool IsSample { get; set; }
    }
}
