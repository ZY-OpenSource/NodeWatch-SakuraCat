static class Dashboard
{
    public static string DelayText(int? ms) =>
        !ms.HasValue ? "—" : ms < 0 ? "未知" : ms == 0 ? "超时" : ms + " ms";

    // These bands are display-only. Switching still depends on Policy.Target.
    public static string DelayColor(int? ms) =>
        !ms.HasValue || ms < 0 ? "Muted" : ms == 0 || ms > 300 ? "Bad" : ms > 150 ? "Slow" : "Good";
}
