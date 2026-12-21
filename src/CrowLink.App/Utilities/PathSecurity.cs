namespace CrowLink.Utilities;

public static class PathSecurity
{
    public static string GetSafeDestination(string receiveRoot, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath) || relativePath.IndexOf('\0') >= 0)
        {
            throw new InvalidDataException("The target path is invalid.");
        }

        foreach (var component in relativePath.Replace('/', '\\').Split('\\'))
        {
            if (string.IsNullOrWhiteSpace(component) || component is "." or ".." ||
                component.EndsWith('.') || component.EndsWith(' ') ||
                component.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new InvalidDataException("The target path contains an invalid Windows file name.");
            }

            var stem = component.Split('.')[0];
            if (stem.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("CONIN$", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("CONOUT$", StringComparison.OrdinalIgnoreCase) ||
                (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                                      stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) &&
                 (stem[3] is >= '1' and <= '9' or '¹' or '²' or '³')))
            {
                throw new InvalidDataException("Windows device names are not allowed in received paths.");
            }
        }

        var normalizedRoot = Path.GetFullPath(receiveRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var destination = Path.GetFullPath(Path.Combine(normalizedRoot, relativePath));
        var rootPrefix = normalizedRoot + Path.DirectorySeparatorChar;

        if (!destination.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The target path escapes the receive folder.");
        }

        for (var parent = Path.GetDirectoryName(destination); parent is not null; parent = Path.GetDirectoryName(parent))
        {
            if ((Directory.Exists(parent) || File.Exists(parent)) &&
                (File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("Received paths must not pass through a junction or symbolic link.");
            }
        }

        return destination;
    }

    public static string GetAvailablePath(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return path;
        }

        var directory = Path.GetDirectoryName(path) ?? throw new InvalidDataException("The path has no parent directory.");
        var extension = Path.GetExtension(path);
        var baseName = Path.GetFileNameWithoutExtension(path);
        var isDirectory = Directory.Exists(path);

        for (var index = 1; index < 10_000; index++)
        {
            var name = isDirectory ? $"{Path.GetFileName(path)} ({index})" : $"{baseName} ({index}){extension}";
            var candidate = Path.Combine(directory, name);
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new IOException("Unable to create a non-conflicting file name.");
    }
}
