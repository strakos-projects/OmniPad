namespace OmniPad.Core.Model;

public enum CalloutKind
{
    Note,
    Tip,
    Warning,
    Important,
    Caution
}

public static class CalloutKindHelper
{
    public static string ToAlertTag(this CalloutKind kind) => kind switch
    {
        CalloutKind.Note => "NOTE",
        CalloutKind.Tip => "TIP",
        CalloutKind.Warning => "WARNING",
        CalloutKind.Important => "IMPORTANT",
        CalloutKind.Caution => "CAUTION",
        _ => "NOTE"
    };

    public static string ToDefaultCzechTitle(this CalloutKind kind) => kind switch
    {
        CalloutKind.Note => "Informace",
        CalloutKind.Tip => "Tip",
        CalloutKind.Warning => "Pozor",
        CalloutKind.Important => "Důležité",
        CalloutKind.Caution => "Varování",
        _ => "Informace"
    };

    public static string ToIconGlyph(this CalloutKind kind) => kind switch
    {
        CalloutKind.Note => "ℹ",
        CalloutKind.Tip => "✦",
        CalloutKind.Warning => "⚠",
        CalloutKind.Important => "!",
        CalloutKind.Caution => "⛔",
        _ => "ℹ"
    };

    public static bool TryParseAlertTag(string tag, out CalloutKind kind)
    {
        switch (tag.Trim().ToUpperInvariant())
        {
            case "NOTE" or "INFO":
                kind = CalloutKind.Note;
                return true;
            case "TIP" or "SUCCESS" or "OK":
                kind = CalloutKind.Tip;
                return true;
            case "WARNING" or "WARN":
                kind = CalloutKind.Warning;
                return true;
            case "IMPORTANT":
                kind = CalloutKind.Important;
                return true;
            case "CAUTION" or "DANGER" or "ERROR":
                kind = CalloutKind.Caution;
                return true;
            default:
                kind = CalloutKind.Note;
                return false;
        }
    }
}

public enum TableAlignment
{
    None,
    Left,
    Center,
    Right
}

public abstract record OpadBlock;

public sealed record ParagraphBlock(List<OpadInline> Inlines) : OpadBlock;

public sealed record HeadingBlock(int Level, List<OpadInline> Inlines) : OpadBlock;

public sealed record ListItem(List<OpadInline> Inlines, List<OpadBlock>? Children = null);

public sealed record BulletListBlock(List<ListItem> Items) : OpadBlock;

public sealed record OrderedListBlock(List<ListItem> Items, int StartNumber = 1) : OpadBlock;

public sealed record TaskItem(bool IsChecked, List<OpadInline> Inlines);

public sealed record TaskListBlock(List<TaskItem> Items) : OpadBlock;

public sealed record CodeBlock(string Code, string Language = "") : OpadBlock;

public sealed record QuoteBlock(List<OpadBlock> Blocks) : OpadBlock;

public sealed record CalloutBlock(CalloutKind Kind, string? Title, List<OpadBlock> Blocks) : OpadBlock;

public sealed record DividerBlock : OpadBlock
{
    public static readonly DividerBlock Instance = new();
}

public sealed record TableBlock(
    List<List<List<OpadInline>>> Rows,
    List<TableAlignment> Alignments,
    bool HasHeader = true
) : OpadBlock;
