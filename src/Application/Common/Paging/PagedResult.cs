namespace CqrsApiExample.Application.Common.Paging;

/// <summary>Uma página de uma lista, e o suficiente sobre a lista inteira para pedir a próxima.</summary>
/// <remarks>
///     As listas são sempre paginadas: um request nunca consegue puxar uma tabela inteira, por maior que ela fique.
///     <see cref="TotalCount"/> vem da mesma leitura, então um cliente pode mostrar "página 2 de 7".
/// </remarks>
/// <param name="Items">Os itens desta página, na ordem da lista; vazio depois da última página.</param>
/// <param name="Page">O número da página, a partir de 1.</param>
/// <param name="PageSize">O número máximo de itens por página.</param>
/// <param name="TotalCount">Quantos itens a lista inteira tem.</param>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    /// <summary>A primeira página, usada quando o cliente não pede uma.</summary>
    public const int FirstPage = 1;

    /// <summary>O tamanho de página usado quando o cliente não pede um.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>A maior página que um cliente pode pedir.</summary>
    public const int MaxPageSize = 100;

    /// <summary>Quantas páginas a lista tem (0 quando está vazia).</summary>
    public int TotalPages => (TotalCount + PageSize - 1) / PageSize;

    /// <summary>Quantos itens vêm antes de <paramref name="page"/>: o que o banco pula.</summary>
    public static int Offset(int page, int pageSize) => (page - 1) * pageSize;
}
