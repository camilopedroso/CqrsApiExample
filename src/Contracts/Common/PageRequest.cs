namespace CqrsApiExample.Contracts.Common;

/// <summary>Qual página de uma lista devolver, lida da query string (<c>?page=2&amp;pageSize=50</c>).</summary>
/// <remarks>
///     Os dois valores são opcionais. A API os valida (página 1 ou maior, tamanho da página entre 1 e
///     100); um valor que nem é número é respondido com <c>Request.Invalid</c>.
/// </remarks>
public record PageRequest
{
    /// <summary>O número da página, a partir de 1.</summary>
    public int Page { get; init; } = 1;

    /// <summary>Quantos itens por página (de 1 a 100).</summary>
    public int PageSize { get; init; } = 20;
}
