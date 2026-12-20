namespace NextPVR.ArtworkPortal;

public sealed class HttpError : Exception
{
    public int Status { get; }

    public HttpError(int status, string message) : base(message)
    {
        Status = status;
    }
}
