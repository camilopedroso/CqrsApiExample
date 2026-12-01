namespace CqrsApiExample.Application.Common.Exceptions;

/// <summary>
///     Lançada pela camada de persistência quando salvar violaria uma restrição
///     de unicidade. Permite que a aplicação reaja a isso sem depender de
///     um provider de banco específico.
/// </summary>
public sealed class UniqueConstraintViolationException(
    string message,
    Exception innerException) : Exception(message, innerException);
