using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace OmniPad.Services;

public sealed class AutosaveService
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly string _draftsDir;

    public AutosaveService(string draftsDirectory)
    {
        _draftsDir = draftsDirectory;
        Directory.CreateDirectory(_draftsDir);
    }

    public string GetDraftPath(string sessionId) => Path.Combine(_draftsDir, $"{sessionId}.opad");

    public void SaveDraft(string sessionId, string opadContent)
    {
        try
        {
            WriteAtomicUtf8(GetDraftPath(sessionId), opadContent);
        }
        catch { }
    }

    public string? TryLoadDraft(string sessionId)
    {
        try
        {
            string path = GetDraftPath(sessionId);
            if (File.Exists(path))
                return File.ReadAllText(path, Encoding.UTF8);
        }
        catch { }
        return null;
    }

    public void DeleteDraft(string sessionId)
    {
        try
        {
            string path = GetDraftPath(sessionId);
            if (File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }

    public static void WriteAtomicUtf8(string filePath, string content)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string tempPath = filePath + ".omnipad.tmp";
        File.WriteAllText(tempPath, content, Utf8NoBom);
        File.Move(tempPath, filePath, overwrite: true);
    }

    public static string ReadUtf8WithRetry(string filePath)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                return sr.ReadToEnd();
            }
            catch (IOException) when (attempt < 3)
            {
                Thread.Sleep(60);
            }
        }
        return File.ReadAllText(filePath, Encoding.UTF8);
    }

    public static string ComputeHash(string content)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(content.Replace("\r\n", "\n"));
        return Convert.ToHexString(SHA256.HashData(bytes));
    }
}
