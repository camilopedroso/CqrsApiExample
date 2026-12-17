namespace CqrsApiExample.Application.Common.Features;

/// <summary>
///     Os nomes das feature flags que a aplicação consulta.
/// </summary>
/// <remarks>
///     <para>
///         Para que serve: ligar ou desligar um comportamento sem deploy.
///         Localmente o valor vem do <c>appsettings.json</c> (seção
///         <c>FeatureManagement</c>); no Azure, do App Configuration, que a
///         API relê a cada 30 s.
///     </para>
///     <para>
///         O que acontece se a flag não existir em lugar nenhum: o
///         Microsoft.FeatureManagement a considera desligada.
///     </para>
/// </remarks>
public static class FeatureFlags
{
    /// <summary>
    ///     Envia o email de boas-vindas quando um usuário se cadastra
    ///     (<c>SendWelcomeEmailWhenUserCreated</c>).
    /// </summary>
    public const string WelcomeEmail = "WelcomeEmail";
}
