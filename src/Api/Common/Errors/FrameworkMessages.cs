using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace CqrsApiExample.Api.Common.Errors;

/// <summary>
///     Os textos que o próprio ASP.NET Core escreveria em inglês numa resposta de erro, em
///     português: os títulos dos ProblemDetails, o título dos erros de validação e as mensagens
///     do model binding.
/// </summary>
/// <remarks>
///     O ASP.NET Core não traz traduções desses textos, então eles são trocados nos pontos em que
///     o framework os lê: <c>CqrsApiExampleProblemDetailsFactory</c> (respostas do MVC),
///     <c>CustomizeProblemDetails</c> (respostas fora do MVC, como as do <c>UseStatusCodePages</c>)
///     e o <c>ModelBindingMessageProvider</c> (configurado em <c>AddPresentation</c>).
/// </remarks>
public static class FrameworkMessages
{
    /// <summary>O título de todo <c>ValidationProblemDetails</c> (400).</summary>
    public const string ValidationTitle = "Ocorreram um ou mais erros de validação.";

    /// <summary>
    ///     A mensagem de uma entrada que o MVC não conseguiu ler e que não trouxe mensagem própria
    ///     (por exemplo, um JSON malformado: <c>AllowInputFormatterExceptionMessages</c> é <c>false</c>).
    /// </summary>
    public const string InvalidInput = "A entrada não é válida.";

    // Os títulos que o framework usa por padrão (a frase do status HTTP), em português.
    private static readonly Dictionary<int, string> TitlesByStatusCode = new()
    {
        [StatusCodes.Status400BadRequest] = "Requisição inválida",
        [StatusCodes.Status401Unauthorized] = "Não autenticado",
        [StatusCodes.Status403Forbidden] = "Acesso negado",
        [StatusCodes.Status404NotFound] = "Não encontrado",
        [StatusCodes.Status405MethodNotAllowed] = "Método não permitido",
        [StatusCodes.Status406NotAcceptable] = "Formato de resposta não aceito",
        [StatusCodes.Status408RequestTimeout] = "Tempo da requisição esgotado",
        [StatusCodes.Status409Conflict] = "Conflito",
        [StatusCodes.Status412PreconditionFailed] = "Pré-condição não atendida",
        [StatusCodes.Status413PayloadTooLarge] = "Conteúdo grande demais",
        [StatusCodes.Status415UnsupportedMediaType] = "Tipo de conteúdo não suportado",
        [StatusCodes.Status422UnprocessableEntity] = "Conteúdo não processável",
        [StatusCodes.Status426UpgradeRequired] = "Atualização de protocolo necessária",
        [StatusCodes.Status429TooManyRequests] = "Requisições demais",
        [StatusCodes.Status500InternalServerError] = "Ocorreu um erro ao processar a requisição.",
        [StatusCodes.Status502BadGateway] = "Gateway inválido",
        [StatusCodes.Status503ServiceUnavailable] = "Serviço indisponível",
        [StatusCodes.Status504GatewayTimeout] = "Tempo do gateway esgotado"
    };

    /// <summary>O título em português para o status, ou <c>null</c> para um status sem título conhecido.</summary>
    public static string? TitleFor(int statusCode)
    {
        bool found = TitlesByStatusCode.TryGetValue(statusCode, out string? title);

        return found ? title : null;
    }

    /// <summary>
    ///     Troca as mensagens do model binding (corpo vazio, valor que não converte para o tipo
    ///     do parâmetro, etc.) pelas versões em português. <c>{0}</c> e <c>{1}</c> são o valor
    ///     recebido e o nome do campo, como nas mensagens originais.
    /// </summary>
    public static void Apply(DefaultModelBindingMessageProvider messages)
    {
        messages.SetMissingBindRequiredValueAccessor(name => $"Não foi informado um valor para '{name}'.");
        messages.SetMissingKeyOrValueAccessor(() => "Um valor é obrigatório.");
        messages.SetMissingRequestBodyRequiredValueAccessor(() => "O corpo da requisição é obrigatório e não pode estar vazio.");
        messages.SetValueMustNotBeNullAccessor(value => $"O valor '{value}' é inválido.");
        messages.SetAttemptedValueIsInvalidAccessor((value, name) => $"O valor '{value}' não é válido para {name}.");
        messages.SetNonPropertyAttemptedValueIsInvalidAccessor(value => $"O valor '{value}' não é válido.");
        messages.SetUnknownValueIsInvalidAccessor(name => $"O valor informado é inválido para {name}.");
        messages.SetNonPropertyUnknownValueIsInvalidAccessor(() => "O valor informado é inválido.");
        messages.SetValueIsInvalidAccessor(value => $"O valor '{value}' é inválido.");
        messages.SetValueMustBeANumberAccessor(name => $"O campo {name} deve ser um número.");
        messages.SetNonPropertyValueMustBeANumberAccessor(() => "O campo deve ser um número.");
    }
}
