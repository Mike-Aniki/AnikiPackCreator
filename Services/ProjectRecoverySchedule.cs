namespace AnikiVisualPackCreator.Services;

internal sealed class ProjectRecoverySchedule
{
    private const long QuietDelayMs = 30_000;
    private const long MaximumDelayMs = 120_000;
    private const long RetryDelayMs = 60_000;
    private readonly Dictionary<string, PendingDraft> drafts = new();

    internal bool HasPendingDrafts => drafts.Count > 0;

    internal void MarkChanged(string extension, Action<string> writeProject, long now)
    {
        if (drafts.TryGetValue(extension, out var draft))
            draft.LastChange = now;
        else
            drafts.Add(extension, new PendingDraft(writeProject, now));
    }

    internal void Clear(string extension) => drafts.Remove(extension);

    internal void SaveDue(long now, Func<string, Action<string>, bool> save)
    {
        foreach (var (extension, draft) in drafts.ToArray())
        {
            if (now < draft.RetryAfter ||
                (now - draft.LastChange < QuietDelayMs && now - draft.FirstChange < MaximumDelayMs))
                continue;

            if (save(extension, draft.WriteProject))
                drafts.Remove(extension);
            else
                draft.RetryAfter = now + RetryDelayMs;
        }
    }

    private sealed class PendingDraft(Action<string> writeProject, long firstChange)
    {
        internal Action<string> WriteProject { get; } = writeProject;
        internal long FirstChange { get; } = firstChange;
        internal long LastChange { get; set; } = firstChange;
        internal long RetryAfter { get; set; } = firstChange;
    }
}
