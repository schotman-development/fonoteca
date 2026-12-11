namespace Fonoteca.Library.Writing;

/// <summary>A file that could not be written, or whose write did not read back as asked: it is as it was.</summary>
internal sealed class TagWriteRefusedException : Exception
{
    public TagWriteRefusedException(string message)
        : base(message)
    {
    }

    public TagWriteRefusedException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
