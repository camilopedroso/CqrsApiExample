namespace CqrsApiExample.Api.Common.Security;

/// <summary>
///     Adiciona os headers de resposta que dizem aos navegadores para serem rígidos com as respostas desta API.
/// </summary>
/// <remarks>
///     <list type="bullet">
///         <item><c>X-Content-Type-Options: nosniff</c>: nunca adivinhar um tipo de conteúdo diferente do declarado.</item>
///         <item><c>X-Frame-Options: DENY</c> e a CSP <c>frame-ancestors 'none'</c>: nunca mostrar uma resposta dentro de um frame (clickjacking).</item>
///         <item><c>Referrer-Policy: no-referrer</c>: links seguidos a partir de uma resposta não revelam a URL dela.</item>
///         <item>
///             <c>Content-Security-Policy: default-src 'none'</c>: uma resposta JSON não carrega nada, então, se um dia
///             for aberta como página, nenhum script nela consegue rodar. Não vale para <c>/swagger</c>, cuja página precisa dos seus scripts.
///         </item>
///     </list>
///     Os headers são adicionados quando a resposta começa (<c>OnStarting</c>), e não quando a requisição
///     chega: o handler de exceções limpa os headers antes de escrever um 500, e estes precisam sobreviver.
///     O HSTS não está aqui: o <c>UseHsts</c> o adiciona fora de Development.
/// </remarks>
internal sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    private const string ApiContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(AddHeaders);

        return next(context);

        Task AddHeaders()
        {
            IHeaderDictionary headers = context.Response.Headers;

            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";

            bool isSwaggerUi = context.Request.Path.StartsWithSegments("/swagger");

            if (!isSwaggerUi)
            {
                headers.ContentSecurityPolicy = ApiContentSecurityPolicy;
            }

            return Task.CompletedTask;
        }
    }
}
