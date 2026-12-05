using System.Text;

namespace DollBlueprintAtelier.Services;

/// <summary>
/// Writes a file so that it is either the old one or the whole new one, never half of each: the new content goes to a
/// temporary file next to it first and then takes its place. A crash or a full disk in the middle of saving then
/// leaves the previous design (or autosave) as it was.
/// </summary>
public static class AtomicFile
{
    /// <summary>Writes <paramref name="text"/> as UTF-8 without a BOM, like <see cref="File.WriteAllText(string, string)"/>.</summary>
    /// <param name="flushToDisk">
    /// Wait until the content is on the disk before it takes the old file's place, so even a power cut leaves one of
    /// the two whole. Worth its moment for a file the user saves; the autosave, written after every drag, skips it.
    /// </param>
    public static void WriteAllText(string path, string text, bool flushToDisk = true) => Write(path, stream =>
    {
        using var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true);
        writer.Write(text);
    }, flushToDisk);

    /// <summary>Lets <paramref name="write"/> fill the file; when it throws, the file at <paramref name="path"/> is left untouched.</summary>
    public static void Write(string path, Action<Stream> write, bool flushToDisk = true)
    {
        string temp = path + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                write(stream);
                stream.Flush(flushToDisk);
            }
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the first error is the one to report */ }
            throw;
        }
    }
}
