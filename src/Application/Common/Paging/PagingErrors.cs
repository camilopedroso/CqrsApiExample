using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Application.Common.Paging;

/// <summary>
///     Os erros de uma página fora dos limites de <see cref="PagedResult{T}"/>.
/// </summary>
/// <remarks>
///     Por quê aqui e não no domínio: paginação é uma regra de leitura da
///     Application, não uma invariante de algum agregado.
///     Onde é usado: no <c>GetAllUsersQueryValidator</c>.
/// </remarks>
public static class PagingErrors
{
    public static Error InvalidPage => Error.Validation(
        code: "Paging.InvalidPage",
        description: "A página deve ser 1 ou maior.",
        field: "Page");

    public static Error InvalidPageSize(int maxPageSize)
    {
        var description =
            $"O tamanho da página deve estar entre 1 e {maxPageSize}.";
        var error = Error.Validation(
            code: "Paging.InvalidPageSize",
            description: description,
            field: "PageSize");
        return error;
    }
}
