namespace GSS.Core.Exceptions;

/// <summary>
/// A database failure Infrastructure already classified, for one the provider reports without a type the classifier
/// can read (e.g. SqlClient's pool-exhausted open is a plain <see cref="InvalidOperationException"/>). The original
/// exception stays as <see cref="Exception.InnerException"/>. Mapped by the Api through
/// <see cref="Interfaces.IDatabaseErrorClassifier"/>.
/// </summary>
public sealed class DatabaseException(DatabaseFailure failure, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    /// <summary>The failure kind.</summary>
    public DatabaseFailure Failure { get; } = failure;
}
