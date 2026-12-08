using System.Text;
using OmniPad.Core.Model;

namespace OmniPad.Core.Serialization;

public static class FrontmatterParser
{
    public static (DocumentMetadata Metadata, int BodyStartLineIndex) Parse(string[] lines)
    {
        var metadata = new DocumentMetadata();
        if (lines.Length < 3 || lines[0].Trim() != "---")
            return (metadata, 0);

        int closingIndex = -1;
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Trim() == "---")
            {
                closingIndex = i;
                break;
            }
            // Guard: a frontmatter line should look like key: value, comment, or list item
            var trimmed = lines[i].Trim();
            if (trimmed.Length > 0 && !trimmed.StartsWith('#') && !trimmed.StartsWith('-') && !trimmed.Contains(':'))
            {
                return (metadata, 0);
            }
        }

        if (closingIndex < 0)
            return (metadata, 0);

        for (int i = 1; i < closingIndex; i++)
        {
            var line = lines[i].Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
                continue;

            int colon = line.IndexOf(':');
            if (colon <= 0)
                continue;

            string key = line[..colon].Trim();
            string rawValue = line[(colon + 1)..].Trim();
            string value = Unquote(rawValue);

            switch (key.ToLowerInvariant())
            {
                case "omnipad":
                    if (int.TryParse(value, out int ver))
                        metadata.FormatVersion = ver;
                    break;
                case "title":
                    if (!string.IsNullOrWhiteSpace(value))
                        metadata.Title = value;
                    break;
                case "tags":
                    metadata.Tags = ParseTagList(rawValue);
                    break;
                default:
                    metadata.ExtraProperties[key] = value;
                    break;
            }
        }

        int bodyStart = closingIndex + 1;
        while (bodyStart < lines.Length && string.IsNullOrWhiteSpace(lines[bodyStart]))
            bodyStart++;

        return (metadata, bodyStart);
    }

    public static void Serialize(DocumentMetadata metadata, StringBuilder sb)
    {
        if (!metadata.HasAnyData)
            return;

        sb.AppendLine("---");
        if (metadata.FormatVersion.HasValue)
            sb.Append("omnipad: ").Append(metadata.FormatVersion.Value).AppendLine();

        if (!string.IsNullOrWhiteSpace(metadata.Title))
            sb.Append("title: ").Append(QuoteIfNeeded(metadata.Title)).AppendLine();

        if (metadata.Tags.Count > 0)
        {
            sb.Append("tags: [");
            for (int i = 0; i < metadata.Tags.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(QuoteIfNeeded(metadata.Tags[i]));
            }
            sb.AppendLine("]");
        }

        foreach (var kv in metadata.ExtraProperties)
        {
            sb.Append(kv.Key).Append(": ").Append(QuoteIfNeeded(kv.Value)).AppendLine();
        }

        sb.AppendLine("---");
        sb.AppendLine();
    }

    private static List<string> ParseTagList(string raw)
    {
        var list = new List<string>();
        var trimmed = raw.Trim();
        if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            trimmed = trimmed[1..^1];

        foreach (var part in trimmed.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tag = Unquote(part);
            if (!string.IsNullOrWhiteSpace(tag))
                list.Add(tag);
        }
        return list;
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2)
        {
            if ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\''))
                return value[1..^1].Replace("\\\"", "\"");
        }
        return value;
    }

    private static string QuoteIfNeeded(string value)
    {
        if (value.IndexOfAny([':', '#', '[', ']', ',', '\n', '\r', '"']) >= 0)
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        return value;
    }
}
