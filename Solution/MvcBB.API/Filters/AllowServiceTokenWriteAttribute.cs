namespace MvcBB.API.Filters
{
    /// <summary>
    /// Marks an endpoint the App may call with its shared service token even
    /// though it changes data, which <see cref="ServiceTokenReadOnlyFilter"/>
    /// otherwise refuses. Only for background housekeeping with no user
    /// behind it, such as reporting redirect hits; pair it with an
    /// [Authorize(Roles = "ApiClient")] so nothing else can call it.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class AllowServiceTokenWriteAttribute : Attribute
    {
    }
}
