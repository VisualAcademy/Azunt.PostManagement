namespace Azunt.Web.Components.Pages.Posts.Services;

internal static class PostFileName
{
    public static string Validate(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name is "." or ".."
            || name.EndsWith('.') || name.EndsWith(' ') || name.Any(char.IsControl)
            || name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0)
            throw new ArgumentException("Invalid attachment name.", nameof(name));
        return name;
    }

    public static string WithSuffix(string name, int suffix)
    {
        if (suffix == 0) return Validate(name);
        return Validate($"{Path.GetFileNameWithoutExtension(name)}({suffix}){Path.GetExtension(name)}");
    }
}
