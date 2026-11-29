using System.Text.RegularExpressions;
namespace Gridsmith.Core.Util;

public static partial class Ids
{
    [GeneratedRegex("^[a-z0-9][a-z0-9_.-]*$")]
    private static partial Regex IdRegex();
    public static bool IsValid(string? id) => id != null && IdRegex().IsMatch(id);
    public static string Require(string? id, string field)
    {
        if (!IsValid(id)) throw new CommandException($"{field}: '{id}' is not a valid id. Use lower_snake_case: letters a-z, digits, '_', '.', '-', starting with a letter or digit.");
        return id!;
    }
}

public sealed class CommandException(string message) : Exception(message);
