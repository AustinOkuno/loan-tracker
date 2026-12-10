namespace LoanTracker.Api.Endpoints;

/// <summary>Shared page/pageSize validation (1-based pages, pageSize 1..200).</summary>
internal static class Paging
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 200;

    public static bool TryValidate(int? page, int? pageSize, out int validPage, out int validPageSize, out Dictionary<string, string[]> errors)
    {
        validPage = page ?? 1;
        validPageSize = pageSize ?? DefaultPageSize;
        errors = [];

        if (validPage < 1)
        {
            errors["page"] = ["page must be 1 or greater."];
        }

        if (validPageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = [$"pageSize must be between 1 and {MaxPageSize}."];
        }

        return errors.Count == 0;
    }

    public static int Skip(int page, int pageSize) => (page - 1) * pageSize;
}
