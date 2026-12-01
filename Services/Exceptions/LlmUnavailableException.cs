namespace myFirstDotnetProject.Services.Exceptions;

public class LlmUnavailableException : Exception
{
    public LlmUnavailableException(string message)
        : base(message)
    {
    }

    public LlmUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
