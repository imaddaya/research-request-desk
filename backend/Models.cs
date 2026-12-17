namespace ResearchDesk;

public sealed record RequestInput(string? Title, string? Subject, string? Description, string? Priority, int? OwnerId, DateOnly? DueDate, long Version = 0);
public sealed record TransitionInput(long Version, string? Status);
public sealed record NoteInput(long Version, string? Body);
public sealed record Analyst(int Id, string Name, string Initials);
public sealed record RequestItem(long Id, string Title, string Subject, string Description, string Priority, string Status, int? OwnerId, string OwnerName, DateOnly DueDate, long Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public sealed record Activity(long Id, string Kind, string Message, DateTimeOffset CreatedAt);
public sealed record RequestDetail(RequestItem Request, IReadOnlyList<Activity> Activity);
public sealed record Summary(long Open, long InReview, long Completed, long Overdue);
public sealed record RequestList(IReadOnlyList<RequestItem> Items, Summary Summary);
public sealed class RequestError(int status, string message) : Exception(message) { public int Status { get; } = status; }

public static class Rules
{
    public static readonly string[] Priorities = ["High", "Medium", "Low"];
    public static readonly string[] Statuses = ["New", "In review", "Completed"];
    public static string Text(string? value, int min, int max, string label)
    {
        var text = value?.Trim() ?? "";
        if (text.Length < min || text.Length > max) throw new RequestError(400, $"{label} must contain {min}–{max} characters.");
        return text;
    }
    public static RequestInput Validate(RequestInput input)
    {
        var result = input with { Title = Text(input.Title, 5, 120, "Title"), Subject = Text(input.Subject, 2, 60, "Subject"), Description = Text(input.Description, 10, 2000, "Description") };
        if (!Priorities.Contains(input.Priority)) throw new RequestError(400, "Choose High, Medium or Low priority.");
        if (input.DueDate is null) throw new RequestError(400, "Choose a due date.");
        return result;
    }
    public static void Version(long version, RequestItem current)
    {
        if (version <= 0) throw new RequestError(400, "Include the current positive version.");
        if (version != current.Version) throw new RequestError(409, "This request changed in another session. Reload the latest version before saving.");
    }
    public static void Transition(RequestItem current, string? next)
    {
        var allowed = (current.Status, next) is ("New", "In review") or ("In review", "Completed") or ("Completed", "In review");
        if (!allowed) throw new RequestError(409, "That status change is not allowed. Start review, complete review, or reopen a completed request.");
        if (current.OwnerId is null) throw new RequestError(409, "Assign an analyst before starting or completing review.");
    }
}
