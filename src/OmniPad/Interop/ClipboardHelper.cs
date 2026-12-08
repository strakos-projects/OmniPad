using System.IO;
using System.Text;
using System.Windows;

namespace OmniPad.Interop;

/// <summary>
/// Reliable UTF-8 CF_HTML and custom OmniPad fragment clipboard helper.
/// Avoids WPF's default CF_HTML Latin-1/ANSI decoding bug on Czech diacritics.
/// </summary>
public static class ClipboardHelper
{
    public const string OpadFragmentFormat = "OmniPad.OpadFragment";

    public static string? TryGetOpadFragment()
    {
        try
        {
            if (Clipboard.ContainsData(OpadFragmentFormat))
                return Clipboard.GetData(OpadFragmentFormat) as string;
        }
        catch { /* Clipboard locked by another app */ }
        return null;
    }

    public static string? TryGetUnicodeText()
    {
        try
        {
            if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                return Clipboard.GetText(TextDataFormat.UnicodeText);
            if (Clipboard.ContainsText())
                return Clipboard.GetText();
        }
        catch { }
        return null;
    }

    public static string? TryGetHtmlUtf8()
    {
        try
        {
            var dataObj = Clipboard.GetDataObject();
            if (dataObj is null || !dataObj.GetDataPresent(DataFormats.Html))
                return null;

            object? raw = dataObj.GetData(DataFormats.Html);
            if (raw is MemoryStream ms)
            {
                return DecodeCfHtmlBytes(ms.ToArray());
            }
            if (raw is byte[] bytes)
            {
                return DecodeCfHtmlBytes(bytes);
            }
            if (raw is string str)
            {
                // WPF sometimes mangles UTF-8 bytes into Windows-1250/Latin-1 string; re-decode if needed
                if (LooksLikeMojibake(str))
                {
                    byte[] latin1 = Encoding.Latin1.GetBytes(str);
                    string candidate = Encoding.UTF8.GetString(latin1);
                    if (!candidate.Contains('\uFFFD'))
                        return candidate;
                }
                return str;
            }
        }
        catch { }
        return null;
    }

    public static void SetRichClipboard(string opadSource, string htmlFragment, string plainText)
    {
        try
        {
            var dataObj = new DataObject();
            dataObj.SetData(OpadFragmentFormat, opadSource);
            dataObj.SetData(DataFormats.UnicodeText, plainText);
            dataObj.SetData(DataFormats.Text, plainText);

            byte[] cfHtmlBytes = BuildCfHtmlBytes(htmlFragment);
            dataObj.SetData(DataFormats.Html, new MemoryStream(cfHtmlBytes));

            Clipboard.SetDataObject(dataObj, true);
        }
        catch
        {
            try { Clipboard.SetText(plainText); } catch { }
        }
    }

    public static void SetPlainText(string text)
    {
        try { Clipboard.SetText(text, TextDataFormat.UnicodeText); } catch { }
    }

    private static string DecodeCfHtmlBytes(byte[] bytes)
    {
        // Remove trailing null bytes if present
        int len = bytes.Length;
        while (len > 0 && bytes[len - 1] == 0) len--;
        string full = Encoding.UTF8.GetString(bytes, 0, len);

        if (TryParseHeaderOffset(full, "StartFragment:", out int startFrag) &&
            TryParseHeaderOffset(full, "EndFragment:", out int endFrag) &&
            startFrag >= 0 && endFrag > startFrag && endFrag <= len)
        {
            return Encoding.UTF8.GetString(bytes, startFrag, endFrag - startFrag);
        }

        return full;
    }

    private static bool TryParseHeaderOffset(string header, string key, out int value)
    {
        value = -1;
        int idx = header.IndexOf(key, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return false;
        int start = idx + key.Length;
        int end = header.IndexOfAny(['\r', '\n'], start);
        if (end < 0) end = header.Length;
        return int.TryParse(header[start..end].Trim(), out value);
    }

    private static byte[] BuildCfHtmlBytes(string htmlFragment)
    {
        const string headerTemplate =
            "Version:0.9\r\n" +
            "StartHTML:{0:D10}\r\n" +
            "EndHTML:{1:D10}\r\n" +
            "StartFragment:{2:D10}\r\n" +
            "EndFragment:{3:D10}\r\n";

        const string prefix = "<html><body><!--StartFragment-->";
        const string suffix = "<!--EndFragment--></body></html>";

        string dummyHeader = string.Format(headerTemplate, 0, 0, 0, 0);
        int headerBytes = Encoding.UTF8.GetByteCount(dummyHeader);
        int prefixBytes = Encoding.UTF8.GetByteCount(prefix);
        int fragBytes = Encoding.UTF8.GetByteCount(htmlFragment);
        int suffixBytes = Encoding.UTF8.GetByteCount(suffix);

        int startHtml = headerBytes;
        int startFragment = headerBytes + prefixBytes;
        int endFragment = startFragment + fragBytes;
        int endHtml = endFragment + suffixBytes;

        string finalHeader = string.Format(headerTemplate, startHtml, endHtml, startFragment, endFragment);
        return Encoding.UTF8.GetBytes(finalHeader + prefix + htmlFragment + suffix);
    }

    private static bool LooksLikeMojibake(string s) =>
        s.Contains("Ã¡", StringComparison.Ordinal) ||
        s.Contains("Ä›", StringComparison.Ordinal) ||
        s.Contains("Å¡", StringComparison.Ordinal) ||
        s.Contains("Ä", StringComparison.Ordinal) ||
        s.Contains("Å™", StringComparison.Ordinal) ||
        s.Contains("Å¾", StringComparison.Ordinal);
}
