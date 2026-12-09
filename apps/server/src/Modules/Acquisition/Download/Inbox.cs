namespace Fonoteca.Acquisition.Download;

/// <summary>The folder downloads are fetched into, one subfolder to a download.</summary>
internal sealed class Inbox(AcquisitionOptions options)
{
    public string Of(Guid downloadId) => Path.Combine(Path.GetFullPath(options.InboxPath), downloadId.ToString("N"));

    public void Remove(Guid downloadId)
    {
        var folder = Of(downloadId);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
