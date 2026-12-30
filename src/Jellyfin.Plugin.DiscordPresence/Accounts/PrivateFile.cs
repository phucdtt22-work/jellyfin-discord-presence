namespace Jellyfin.Plugin.DiscordPresence.Accounts;

/// <summary>Writes files that, on Linux and macOS, only the server's own user can read.</summary>
internal static class PrivateFile
{
    /// <summary>Replaces a file in one step, so an interrupted write never leaves half a file.</summary>
    /// <param name="path">File path.</param>
    /// <param name="write">Writes the content.</param>
    public static void Write(string path, Action<Stream> write)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.Delete(temp);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var stream = new FileStream(temp, options))
        {
            write(stream);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, path, overwrite: true);
    }
}
