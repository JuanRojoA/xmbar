namespace Xmbar.Common;

/// <summary>Where xmbar keeps its files.</summary>
public static class AppFolder
{
    public static string Path { get; } =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "xmbar");
}
