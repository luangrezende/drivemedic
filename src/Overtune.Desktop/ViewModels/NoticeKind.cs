namespace Overtune.Desktop.ViewModels;

/// <summary>What a notice reports, which sets its color and icon: info (neutral), success (green), attention (yellow)
/// or problem (red).</summary>
public enum NoticeKind
{
    Info,
    Success,
    Attention,
    Problem,
}

public static class Notice
{
    /// <summary>The kind for the end of a batch: everything worked, some of it, or none of it.</summary>
    public static NoticeKind ForBatch(int done, int total) =>
        done == total ? NoticeKind.Success : done == 0 ? NoticeKind.Problem : NoticeKind.Attention;
}
