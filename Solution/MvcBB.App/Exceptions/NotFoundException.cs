namespace MvcBB.App.Exceptions;

/// <summary>
/// A <see cref="ServiceException"/> for when the API answered 404: what was
/// asked for doesn't exist (or isn't visible to the caller). Callers that
/// only catch ServiceException keep working; those that want to show a proper
/// not-found page, and not log an error, catch this first.
/// </summary>
public class NotFoundException : ServiceException
{
    public NotFoundException(string message) : base(message) { }

    public NotFoundException(string message, Exception innerException) : base(message, innerException) { }
}
