using System.Text;

namespace Jellyfin.Plugin.DiscordPresence.Presence;

/// <summary>
/// Renders templates such as <c>{title}[ ({year})]</c>. A part in square brackets disappears when any
/// placeholder in it is empty.
/// </summary>
internal static class Template
{
    /// <summary>Renders a template.</summary>
    /// <param name="template">Template text.</param>
    /// <param name="values">Looks up a lower-case placeholder.</param>
    /// <returns>The rendered text.</returns>
    public static string Render(string template, Func<string, string?> values)
    {
        var output = new StringBuilder();
        var group = new StringBuilder();
        var inGroup = false;
        var groupIsComplete = true;

        for (var i = 0; i < template.Length; i++)
        {
            var target = inGroup ? group : output;
            var c = template[i];
            if (c == '{' && template.IndexOf('}', i) is var end and > 0)
            {
                var value = values(template[(i + 1)..end].Trim().ToLowerInvariant());
                groupIsComplete &= !string.IsNullOrWhiteSpace(value);
                target.Append(value);
                i = end;
            }
            else if (c == '[' && !inGroup && template.IndexOf(']', i) > 0)
            {
                inGroup = true;
                groupIsComplete = true;
                group.Clear();
            }
            else if (c == ']' && inGroup)
            {
                inGroup = false;
                if (groupIsComplete)
                {
                    output.Append(group);
                }
            }
            else
            {
                target.Append(c);
            }
        }

        return output.ToString().Trim();
    }
}
