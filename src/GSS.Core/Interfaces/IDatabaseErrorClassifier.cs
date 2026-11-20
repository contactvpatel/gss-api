using GSS.Core.Exceptions;

namespace GSS.Core.Interfaces;

/// <summary>
/// Classifies a database provider's exceptions, so the Api maps database failures without provider types.
/// </summary>
public interface IDatabaseErrorClassifier
{
    /// <summary>
    /// The failure kind of the first database exception in the chain (the exception or any inner exception), or null
    /// when the chain has no database exception or its error is not one of the kinds (a bug, e.g. invalid SQL: a 500).
    /// </summary>
    DatabaseFailure? Classify(Exception exception);
}
