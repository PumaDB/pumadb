namespace PumaDB.Tests.Native;

// Corruption fixtures inspect or patch a quiescent image while database owners
// remain open. Windows requires sharing compatible with those live handles.
internal static class LiveDatabaseImage
{
    internal static byte[] Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        byte[] image = new byte[checked((int)file.Length)];
        file.ReadExactly(image);
        return image;
    }

    internal static void Overwrite(string path, ReadOnlySpan<byte> image)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete);
        file.Write(image);
        file.SetLength(image.Length);
    }
}
