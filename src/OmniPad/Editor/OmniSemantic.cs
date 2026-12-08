using System.Windows;
using OmniPad.Core.Model;

namespace OmniPad.Editor;

public enum OmniBlockKind
{
    Normal,
    H1,
    H2,
    H3,
    H4,
    CodeBlock,
    Callout,
    Quote,
    TaskItem,
    Divider
}

public static class OmniSemantic
{
    public static readonly DependencyProperty BlockKindProperty =
        DependencyProperty.RegisterAttached(
            "BlockKind",
            typeof(OmniBlockKind),
            typeof(OmniSemantic),
            new FrameworkPropertyMetadata(OmniBlockKind.Normal));

    public static OmniBlockKind GetBlockKind(DependencyObject obj) => (OmniBlockKind)obj.GetValue(BlockKindProperty);
    public static void SetBlockKind(DependencyObject obj, OmniBlockKind value) => obj.SetValue(BlockKindProperty, value);

    public static readonly DependencyProperty CodeLanguageProperty =
        DependencyProperty.RegisterAttached(
            "CodeLanguage",
            typeof(string),
            typeof(OmniSemantic),
            new FrameworkPropertyMetadata(""));

    public static string GetCodeLanguage(DependencyObject obj) => (string)obj.GetValue(CodeLanguageProperty);
    public static void SetCodeLanguage(DependencyObject obj, string value) => obj.SetValue(CodeLanguageProperty, value);

    public static readonly DependencyProperty CalloutKindProperty =
        DependencyProperty.RegisterAttached(
            "CalloutKind",
            typeof(CalloutKind),
            typeof(OmniSemantic),
            new FrameworkPropertyMetadata(CalloutKind.Note));

    public static CalloutKind GetCalloutKind(DependencyObject obj) => (CalloutKind)obj.GetValue(CalloutKindProperty);
    public static void SetCalloutKind(DependencyObject obj, CalloutKind value) => obj.SetValue(CalloutKindProperty, value);

    public static readonly DependencyProperty CalloutTitleProperty =
        DependencyProperty.RegisterAttached(
            "CalloutTitle",
            typeof(string),
            typeof(OmniSemantic),
            new FrameworkPropertyMetadata(null));

    public static string? GetCalloutTitle(DependencyObject obj) => (string?)obj.GetValue(CalloutTitleProperty);
    public static void SetCalloutTitle(DependencyObject obj, string? value) => obj.SetValue(CalloutTitleProperty, value);

    public static readonly DependencyProperty IsCalloutHeaderProperty =
        DependencyProperty.RegisterAttached(
            "IsCalloutHeader",
            typeof(bool),
            typeof(OmniSemantic),
            new FrameworkPropertyMetadata(false));

    public static bool GetIsCalloutHeader(DependencyObject obj) => (bool)obj.GetValue(IsCalloutHeaderProperty);
    public static void SetIsCalloutHeader(DependencyObject obj, bool value) => obj.SetValue(IsCalloutHeaderProperty, value);

    public static readonly DependencyProperty TaskCheckedProperty =
        DependencyProperty.RegisterAttached(
            "TaskChecked",
            typeof(bool),
            typeof(OmniSemantic),
            new FrameworkPropertyMetadata(false));

    public static bool GetTaskChecked(DependencyObject obj) => (bool)obj.GetValue(TaskCheckedProperty);
    public static void SetTaskChecked(DependencyObject obj, bool value) => obj.SetValue(TaskCheckedProperty, value);

    public static readonly DependencyProperty HighlightColorProperty =
        DependencyProperty.RegisterAttached(
            "HighlightColor",
            typeof(SemanticColor?),
            typeof(OmniSemantic),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    public static SemanticColor? GetHighlightColor(DependencyObject obj) => (SemanticColor?)obj.GetValue(HighlightColorProperty);
    public static void SetHighlightColor(DependencyObject obj, SemanticColor? value) => obj.SetValue(HighlightColorProperty, value);

    public static readonly DependencyProperty TextColorProperty =
        DependencyProperty.RegisterAttached(
            "TextColor",
            typeof(SemanticColor?),
            typeof(OmniSemantic),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    public static SemanticColor? GetTextColor(DependencyObject obj) => (SemanticColor?)obj.GetValue(TextColorProperty);
    public static void SetTextColor(DependencyObject obj, SemanticColor? value) => obj.SetValue(TextColorProperty, value);

    public static readonly DependencyProperty IsInlineCodeProperty =
        DependencyProperty.RegisterAttached(
            "IsInlineCode",
            typeof(bool),
            typeof(OmniSemantic),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetIsInlineCode(DependencyObject obj) => (bool)obj.GetValue(IsInlineCodeProperty);
    public static void SetIsInlineCode(DependencyObject obj, bool value) => obj.SetValue(IsInlineCodeProperty, value);

    public static readonly DependencyProperty HasTableHeaderProperty =
        DependencyProperty.RegisterAttached(
            "HasTableHeader",
            typeof(bool),
            typeof(OmniSemantic),
            new FrameworkPropertyMetadata(true));

    public static bool GetHasTableHeader(DependencyObject obj) => (bool)obj.GetValue(HasTableHeaderProperty);
    public static void SetHasTableHeader(DependencyObject obj, bool value) => obj.SetValue(HasTableHeaderProperty, value);
}
