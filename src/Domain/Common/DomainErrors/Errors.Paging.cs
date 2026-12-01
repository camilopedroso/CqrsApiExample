using CqrsApiExample.Domain.Common.Results;

namespace CqrsApiExample.Domain.Common.DomainErrors;

public static partial class Errors
{
    // Os limites de paginação são uma questão da API, não uma regra de domínio, mas todo código
    // de erro que a API devolve fica em Errors, para que os clientes encontrem todos num só lugar.
    public static class Paging
    {
        public static Error InvalidPage => Error.Validation(code: "Paging.InvalidPage",
                                                            description: "A página deve ser 1 ou maior.",
                                                            field: "Page");

        public static Error InvalidPageSize(int maxPageSize) => Error.Validation(code: "Paging.InvalidPageSize",
                                                                                 description: $"O tamanho da página deve estar entre 1 e {maxPageSize}.",
                                                                                 field: "PageSize");
    }
}
