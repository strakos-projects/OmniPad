using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Interop;
using OmniPad.Core.Ai;
using OmniPad.Core.Export;
using OmniPad.Core.Model;
using OmniPad.Core.Serialization;
using OmniPad.Editor;
using OmniPad.Interop;
using OmniPad.Services;
using OmniPad.Views;

namespace OmniPad.Tests;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class TestAttribute : Attribute;

internal static class Assert
{
    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{message ?? "Assert.Equal failed"}\n  Expected: {expected}\n  Actual:   {actual}");
    }

    public static void True(bool condition, string message = "Assert.True failed")
    {
        if (!condition) throw new Exception(message);
    }

    public static void False(bool condition, string message = "Assert.False failed")
    {
        if (condition) throw new Exception(message);
    }

    public static void Contains(string substring, string actual, string? message = null)
    {
        if (!actual.Contains(substring, StringComparison.Ordinal))
            throw new Exception($"{message ?? "Assert.Contains failed"}\n  Missing: {substring}\n  In:      {actual}");
    }
}

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        // Initialize WPF Application resources once for STA editor tests
        if (Application.Current is null)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/OmniPad;component/Themes/Dark.xaml", UriKind.Absolute)
            });
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/OmniPad;component/Themes/Controls.xaml", UriKind.Absolute)
            });
        }
        var testMethods = Assembly.GetExecutingAssembly()
            .GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<TestAttribute>() is not null)
            .ToList();

        int passed = 0;
        int failed = 0;

        foreach (var method in testMethods)
        {
            string name = $"{method.DeclaringType?.Name}.{method.Name}";
            try
            {
                method.Invoke(null, null);
                passed++;
                Console.WriteLine($"[PASS] {name}");
            }
            catch (TargetInvocationException ex)
            {
                failed++;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"[FAIL] {name}: {ex.InnerException?.Message}");
                Console.ResetColor();
            }
            catch (Exception ex)
            {
                failed++;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"[FAIL] {name}: {ex.Message}");
                Console.ResetColor();
            }
        }

        Console.WriteLine($"\nSummary: {passed} passed, {failed} failed ({testMethods.Count} total).");
        return failed == 0 ? 0 : 1;
    }
}

internal static class OpadRoundTripTests
{
    [Test]
    private static void CanonicalRoundTrip_AllBlocksAndMetadata_IsIdempotent()
    {
        string source = """
---
omnipad: 1
title: Produktový plán Q3
tags: [plán, ai, csharp]
author: Robert
---

# Hlavní nadpis

## Podnadpis s <mark data-color="green">zvýrazněním</mark>

Odstavec s **tučným**, *kurzívou*, <u>podtržením</u>, ~~přeškrtnutím~~, `inline kódem`, <mark>žlutou</mark>, <span data-color="red">červeným textem</span> a [odkazem](https://example.com).

- První odrážka
  - Vnořená odrážka
- Druhá odrážka

1. Krok jedna
2. Krok dva

- [ ] Nevyřízený úkol
- [x] Dokončený úkol s **tučným**

> [!TIP] Klávesová zkratka
> Callout text s `kódem`.

> Běžná citace bez štítku.

```csharp
Console.WriteLine("Ahoj OmniPad!");
```

---

| Funkce | Stav |
| :--- | ---: |
| Smart Paste | Hotovo |
| Export HTML | Připraveno |
""";

        var doc1 = OpadParser.Parse(source);
        Assert.Equal(1, doc1.Metadata.FormatVersion);
        Assert.Equal("Produktový plán Q3", doc1.Metadata.Title);
        Assert.Equal(3, doc1.Metadata.Tags.Count);
        Assert.Equal("Robert", doc1.Metadata.ExtraProperties["author"]);

        string serialized1 = OpadSerializer.Serialize(doc1);
        var doc2 = OpadParser.Parse(serialized1);
        string serialized2 = OpadSerializer.Serialize(doc2);

        Assert.Equal(serialized1, serialized2, "Serializer must be strictly idempotent on second round-trip.");
        Assert.Equal(doc1.Blocks.Count, doc2.Blocks.Count, "Block count must match across round-trip.");
    }

    [Test]
    private static void WelcomeDemoDocument_ParsesAndRoundTripsCleanly()
    {
        var doc = OpadParser.Parse(AiPromptTemplates.WelcomeDemoDocument);
        Assert.True(doc.GetHeadings().Count >= 4, "Demo doc should contain multiple headings for outline.");
        Assert.True(doc.GetWordCount() > 100, "Demo doc should have realistic word count.");

        string s1 = OpadSerializer.Serialize(doc);
        string s2 = OpadSerializer.Serialize(OpadParser.Parse(s1));
        Assert.Equal(s1, s2, "Welcome demo document must round-trip cleanly.");
    }

    [Test]
    private static void CodeBlockContainingTripleBackticks_UsesSafeFourTickFence()
    {
        var doc = new OpadDocument
        {
            Blocks = [new CodeBlock("Ukázka:\n```csharp\nint x = 1;\n```", "markdown")]
        };

        string serialized = OpadSerializer.Serialize(doc);
        Assert.Contains("````markdown", serialized);

        var reparsed = OpadParser.Parse(serialized);
        Assert.Equal(1, reparsed.Blocks.Count);
        var cb = (CodeBlock)reparsed.Blocks[0];
        Assert.Equal("markdown", cb.Language);
        Assert.Contains("```csharp", cb.Code);
    }

    [Test]
    private static void InlineCoalescing_MergesFragmentedRunsAndPreservesSnakeCase()
    {
        var runs = InlineNormalizer.Coalesce([
            new TextRun("ah", InlineMarks.Bold),
            new TextRun("oj", InlineMarks.Bold),
            new TextRun(" ", InlineMarks.None),
            new TextRun("my_variable_name", InlineMarks.None)
        ]);

        Assert.Equal(2, runs.Count);
        Assert.Equal("ahoj", ((TextRun)runs[0]).Text);
        Assert.Equal(" my_variable_name", ((TextRun)runs[1]).Text);

        var parsed = OpadParser.Parse("Proměnná `snake_case` a také normal_snake_case_var bez kurzívy.");
        var p = (ParagraphBlock)parsed.Blocks[0];
        Assert.False(p.Inlines.OfType<TextRun>().Any(r => r.Marks.HasFlag(InlineMarks.Italic)),
            "Underscores inside identifiers must not trigger italic.");
    }

    [Test]
    private static void AiTolerance_HandlesCssStylesUnclosedTagsBomAndEmoji()
    {
        string noisyAi = "\uFEFF" +
            "# Shrnutí 🚀\r\n\r\n" +
            "Text s <mark style=\"background-color: #fef08a\">žlutou</mark>, " +
            "<span style=\"color: #dc2626\">červenou</span>, ==rychlou žlutou==, " +
            "<u>neukončený tag a **tučné**.\r\n\r\n" +
            "* [X] Velké X v tasku\r\n" +
            "* [ ] Otevřený úkol\r\n";

        var doc = OpadParser.Parse(noisyAi);
        Assert.Equal(3, doc.Blocks.Count);

        var h = (HeadingBlock)doc.Blocks[0];
        Assert.Contains("🚀", InlineNormalizer.ExtractPlainText(h.Inlines));

        var p = (ParagraphBlock)doc.Blocks[1];
        Assert.True(p.Inlines.OfType<TextRun>().Any(r => r.HighlightColor == SemanticColor.Yellow), "Expected yellow mark.");
        Assert.True(p.Inlines.OfType<TextRun>().Any(r => r.TextColor == SemanticColor.Red), "Expected red span.");
        Assert.True(p.Inlines.OfType<TextRun>().Any(r => r.Marks.HasFlag(InlineMarks.Bold)), "Expected bold text even after unclosed tag.");

        var tasks = (TaskListBlock)doc.Blocks[2];
        Assert.Equal(2, tasks.Items.Count);
        Assert.True(tasks.Items[0].IsChecked);
        Assert.False(tasks.Items[1].IsChecked);
    }

    [Test]
    private static void SmartPaste_HtmlFragmentParser_CleansAiChatOutput()
    {
        string cfHtml = """
Version:0.9
StartHTML:00000097
EndHTML:00000800
StartFragment:00000131
EndFragment:00000760
<html><body>
<!--StartFragment-->
<h2>Plán pohovoru</h2>
<p>Příliš <strong>žluťoučký</strong> kůň <mark style="background-color: #dcfce7">zeleně</mark>.</p>
<ul>
  <li><input type="checkbox" checked /> Připravit otázky</li>
  <li><input type="checkbox" /> Zkontrolovat mzdu</li>
</ul>
<pre><button>Copy code</button><code class="language-csharp">var x = 42; // čeština</code></pre>
<!--EndFragment-->
</body></html>
""";

        var blocks = HtmlFragmentParser.ParseFragment(cfHtml);
        Assert.Equal(4, blocks.Count);
        Assert.True(blocks[0] is HeadingBlock { Level: 2 });
        var p = (ParagraphBlock)blocks[1];
        Assert.True(p.Inlines.OfType<TextRun>().Any(r => r.Text.Contains("žluťoučký") && r.Marks.HasFlag(InlineMarks.Bold)));
        Assert.True(p.Inlines.OfType<TextRun>().Any(r => r.Text.Contains("zeleně") && r.HighlightColor == SemanticColor.Green));

        var tasks = (TaskListBlock)blocks[2];
        Assert.Equal(2, tasks.Items.Count);
        Assert.True(tasks.Items[0].IsChecked);
        Assert.False(tasks.Items[1].IsChecked);

        var cb = (CodeBlock)blocks[3];
        Assert.Equal("csharp", cb.Language);
        Assert.Equal("var x = 42; // čeština", cb.Code);
        Assert.False(cb.Code.Contains("Copy code"), "Browser 'Copy code' buttons must be stripped.");
    }

    [Test]
    private static void MarkdownHeuristics_DistinguishesPlainEmailFromAiMarkdown()
    {
        string plainEmail = "Ahoj, zítra v 10:00 si zavoláme - díky moc, Robert.";
        Assert.False(MarkdownHeuristics.LooksLikeMarkdown(plainEmail), "Normal Czech sentence should not trigger Markdown paste.");

        string aiResponse = "# Přehled\n\n- **Výkon:** Rychlý start\n- **Velikost:** Pod 1 MB\n\n```csharp\nConsole.WriteLine();\n```";
        Assert.True(MarkdownHeuristics.LooksLikeMarkdown(aiResponse), "Structured AI response must trigger Markdown Smart Paste.");
    }

    [Test]
    private static void StandaloneHtmlExporter_EscapesCodeBlocksSafely()
    {
        var doc = new OpadDocument
        {
            Blocks = [new CodeBlock("<script>alert('xss')</script>", "html")]
        };

        string html = StandaloneHtmlExporter.ExportDocument(doc);
        Assert.Contains("&lt;script&gt;alert(&#39;xss&#39;)&lt;/script&gt;", html);
        Assert.False(html.Contains("<script>alert('xss')</script>"), "Raw script tag must never appear unescaped.");
    }

    [Test]
    private static void SingleNewlinesInParagraph_PreserveLineBreaks()
    {
        string txt = "Řádek 1\nŘádek 2\nŘádek 3";
        var doc = OpadParser.Parse(txt);
        Assert.Equal(1, doc.Blocks.Count);
        var p = (ParagraphBlock)doc.Blocks[0];
        Assert.Equal(2, p.Inlines.OfType<LineBreakInline>().Count(), "Single newlines should become explicit line breaks.");

        string s1 = OpadSerializer.Serialize(doc);
        string s2 = OpadSerializer.Serialize(OpadParser.Parse(s1));
        Assert.Equal(s1, s2, "Line breaks must round-trip idempotently.");
    }
}

internal static class WpfFormattingTests
{
    private static (OmniRichTextBox Editor, FormattingController Controller) CreateEditor(string opadText)
    {
        var editor = new OmniRichTextBox();
        var doc = OpadParser.Parse(opadText);
        editor.Document = FlowDocumentMapper.ToFlowDocument(doc, 15.5);
        var ctrl = new FormattingController(editor, () => 15.5, () => { }, _ => { });
        editor.Formatting = ctrl;
        return (editor, ctrl);
    }

    [Test]
    private static void ToggleInlineCode_TwiceOnEmptyAndSelectedText_DoesNotCrashAndTogglesCleanly()
    {
        var (editor, ctrl) = CreateEditor("Ukázkový text pro štítek a kód.");

        // 1. Empty selection (exact user repro: click </> twice)
        editor.CaretPosition = editor.Document.ContentStart;
        ctrl.ToggleInlineCode();
        Assert.True(ctrl.GetSelectionState().IsInlineCode, "1st click on </> should enable inline code.");
        ctrl.ToggleInlineCode();
        Assert.False(ctrl.GetSelectionState().IsInlineCode, "2nd click on </> should disable inline code without crashing.");

        // 2. Non-empty selection
        var p = (Paragraph)editor.Document.Blocks.FirstBlock;
        editor.Selection.Select(p.ContentStart.GetPositionAtOffset(2)!, p.ContentStart.GetPositionAtOffset(12)!);
        ctrl.ToggleInlineCode();
        Assert.True(ctrl.GetSelectionState().IsInlineCode, "Selected range should become inline code.");
        ctrl.ToggleInlineCode();
        Assert.False(ctrl.GetSelectionState().IsInlineCode, "2nd click on selected range should remove inline code.");
    }

    [Test]
    private static void Highlight_TextColor_And_BlockStyles_ApplyAndClearWithoutException()
    {
        var (editor, ctrl) = CreateEditor("Nadpis nebo běžný text pro zvýraznění.");
        var p = (Paragraph)editor.Document.Blocks.FirstBlock;
        editor.Selection.Select(p.ContentStart, p.ContentEnd);

        // Highlight apply + toggle off + explicit null clear
        ctrl.ApplyHighlight(SemanticColor.Yellow);
        Assert.Equal(SemanticColor.Yellow, ctrl.GetSelectionState().HighlightColor);
        ctrl.ApplyHighlight(null);
        Assert.Equal(null, ctrl.GetSelectionState().HighlightColor);

        // Text color apply + clear
        ctrl.ApplyTextColor(SemanticColor.Red);
        Assert.Equal(SemanticColor.Red, ctrl.GetSelectionState().TextColor);
        ctrl.ApplyTextColor(null);
        Assert.Equal(null, ctrl.GetSelectionState().TextColor);

        // Block styles H1 -> H2 -> H3 -> Normal
        ctrl.SetBlockStyle(OmniBlockKind.H1);
        Assert.Equal(OmniBlockKind.H1, ctrl.GetSelectionState().BlockKind);
        ctrl.SetBlockStyle(OmniBlockKind.H2);
        Assert.Equal(OmniBlockKind.H2, ctrl.GetSelectionState().BlockKind);
        ctrl.SetBlockStyle(OmniBlockKind.Normal);
        Assert.Equal(OmniBlockKind.Normal, ctrl.GetSelectionState().BlockKind);

        // Emphasis + ClearFormatting
        ctrl.ToggleBold();
        ctrl.ToggleItalic();
        ctrl.ToggleUnderline();
        ctrl.ToggleStrikethrough();
        ctrl.ClearFormatting();
        var after = ctrl.GetSelectionState();
        Assert.False(after.IsBold);
        Assert.False(after.IsItalic);
        Assert.False(after.IsUnderline);
        Assert.False(after.IsStrikethrough);
    }

    [Test]
    private static void MainWindow_TabPinUnpin_And_AlwaysOnTop_WorkEndToEnd()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "OmniPad_Test_" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsSvc = new SettingsService(tempDir);
            settingsSvc.Load();

            var win = new MainWindow(settingsSvc, [], null);
            // Create real Win32 HWND without showing a flashing window on screen
            new WindowInteropHelper(win).EnsureHandle();

            // 1. Default welcome tab starts pinned; unpinning and re-pinning must update state and persist
            Assert.True(win.OpenSessions.Count >= 1, "Expected initial tab.");
            var firstTab = win.OpenSessions[0];
            Assert.True(firstTab.IsPinned, "Welcome tab should start pinned.");

            win.TogglePinSession(firstTab);
            Assert.False(firstTab.IsPinned, "TogglePinSession should unpin tab.");

            win.TogglePinSession(firstTab);
            Assert.True(firstTab.IsPinned, "Second TogglePinSession should re-pin tab.");

            // Reload settings from disk to verify pin state persisted
            var verifySvc = new SettingsService(tempDir);
            var reloaded = verifySvc.Load();
            Assert.True(reloaded.OpenTabs.Count >= 1 && reloaded.OpenTabs[0].IsPinned, "Pinned tab state must persist to settings.json.");

            // 2. Always-on-Top toggles both WPF Topmost and real Win32 WS_EX_TOPMOST flag
            Assert.False(win.Topmost, "Window should not start Topmost.");
            win.ToggleTopMost();
            Assert.True(win.Topmost, "Topmost must be true after first toggle.");
            Assert.True(WindowNative.IsWindowTopMost(win), "Win32 WS_EX_TOPMOST must be set on HWND.");

            win.ToggleTopMost();
            Assert.False(win.Topmost, "Topmost must be false after second toggle.");
            Assert.False(WindowNative.IsWindowTopMost(win), "Win32 WS_EX_TOPMOST must be cleared on HWND.");

            win.Close();
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}
