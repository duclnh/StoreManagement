namespace Organization.Application.Abstractions
{
    public interface IIdentitySessionValidator
    {
        Task<bool> ValidateAsync(string authorization, CancellationToken cancellationToken);
    }
}
